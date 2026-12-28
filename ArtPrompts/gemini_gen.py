"""
Generates Tapzy art with Gemini in the browser (no API charges), the same way as Block Haven.

  py -3 ArtPrompts/gemini_gen.py chrome              open the Gemini Chrome window (sign in once, leave it open)
  py -3 ArtPrompts/gemini_gen.py list                show every prompt and whether it is kept
  py -3 ArtPrompts/gemini_gen.py gen <name|phase|todo> [-n 2] [--pause 10] [--keep-going]
  py -3 ArtPrompts/gemini_gen.py fix <name> "<change>"   redo the kept image with a change
  py -3 ArtPrompts/gemini_gen.py keep <name> <n>     copy out/<name>_<n>.png to the kept folder

Prompts live in ArtPrompts/prompts.json. Candidates go to ArtPrompts/out/, kept references to
ArtPrompts/refs/ (phases "ref" and "kit") and kept assets to ArtPrompts/assets/. A prompt's
"refs" are names of kept images that are uploaded with it as style references.

How it drives the page: Playwright connects over CDP to a separate Chrome profile on port 9333,
opens a fresh chat per image (old chats leak details into new images), attaches the references,
asks for the image, waits for it, then downloads the full-size PNG.
"""

import argparse
import json
import re
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent
PROMPTS = ROOT / "prompts.json"
OUT = ROOT / "out"
REFS = ROOT / "refs"
ASSETS = ROOT / "assets"

PORT = 9333
# Reuses the profile from Block Haven, which is already signed in to Gemini.
PROFILE = Path(os.environ["LOCALAPPDATA"]) / "Blockhaven" / "gemini-chrome"
CHROME_PATHS = [
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
    os.path.expandvars(r"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe"),
]
GEMINI = "https://gemini.google.com/app"


def load_prompts():
    data = json.loads(PROMPTS.read_text(encoding="utf-8"))
    style = data["style"]
    items = []
    for p in data["prompts"]:
        p = dict(p)
        block = style.get(p.get("style", "default"), "")
        p["full"] = (block + "\n\n" + p["prompt"]).strip()
        items.append(p)
    return items


def kept_path(p):
    folder = REFS if p["phase"] in ("ref", "kit") else ASSETS
    return folder / (p["name"] + ".png")


def find_kept(name):
    for folder in (REFS, ASSETS):
        f = folder / (name + ".png")
        if f.exists():
            return f
    return None


# ---------------------------------------------------------------- chrome

def cmd_chrome(_args):
    exe = next((c for c in CHROME_PATHS if os.path.exists(c)), None)
    if not exe:
        sys.exit("Chrome not found.")
    PROFILE.mkdir(parents=True, exist_ok=True)
    flags = [
        exe,
        f"--remote-debugging-port={PORT}",
        f"--user-data-dir={PROFILE}",
        "--no-first-run",
        "--no-default-browser-check",
        # keep a background window working at full speed during a batch
        "--disable-background-timer-throttling",
        "--disable-backgrounding-occluded-windows",
        "--disable-renderer-backgrounding",
        GEMINI,
    ]
    # detached, so the window survives the shell that started it
    flags_kw = {}
    if os.name == "nt":
        flags_kw["creationflags"] = 0x00000008 | 0x00000200 | 0x01000000  # DETACHED_PROCESS | CREATE_NEW_PROCESS_GROUP | CREATE_BREAKAWAY_FROM_JOB (outlive the shell)
    subprocess.Popen(flags, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, close_fds=True, **flags_kw)
    print(f"Chrome started with the Gemini profile on port {PORT}. Sign in to Gemini there if asked, then leave it open.")


# ---------------------------------------------------------------- page driving

def connect(pw):
    try:
        browser = pw.chromium.connect_over_cdp(f"http://127.0.0.1:{PORT}")
    except Exception as e:
        sys.exit(f"Can't reach the Gemini Chrome window ({e}). Run: py -3 ArtPrompts/gemini_gen.py chrome")
    return browser, browser.contexts[0]


def first_visible(page, selectors, timeout=4000):
    """Returns the first selector that becomes visible, or None."""
    deadline = time.time() + timeout / 1000
    while time.time() < deadline:
        for s in selectors:
            loc = page.locator(s).first
            try:
                if loc.count() and loc.is_visible():
                    return loc
            except Exception:
                pass
        page.wait_for_timeout(200)
    return None


def work_tab(context):
    """The one tab everything happens in: an open Gemini tab if there is one, else a new tab."""
    for page in context.pages:
        if not page.is_closed() and "gemini.google.com" in page.url:
            return page
    return context.new_page()


def new_chat(context, page):
    """Starts a fresh chat in the same tab (old chats leak details into new images)."""
    if page is None or page.is_closed():
        page = work_tab(context)
    # never brought to the front: that would steal the keyboard from whoever is using the computer
    page.goto(GEMINI, wait_until="domcontentloaded")
    box = first_visible(page, ["rich-textarea div[contenteditable='true']", "div[contenteditable='true'][role='textbox']"], 30000)
    if box is None:
        raise RuntimeError("Gemini's message box did not appear. Is the window signed in?")
    return page


def attach(page, files):
    if not files:
        return
    plus = first_visible(page, [
        "button[aria-label*='upload' i]",
        "button[aria-label*='Upload & tools' i]",
        "button[aria-label*='Add files' i]",
        "button[aria-label*='Open upload file menu' i]",
    ], 8000)
    if plus is None:
        raise RuntimeError("Upload button not found.")
    plus.click()
    page.wait_for_timeout(500)
    item = first_visible(page, [
        "[role='menuitem']:has-text('Upload files')",
        "button:has-text('Upload files')",
        "[role='menuitem']:has-text('Files')",
        "button:has-text('Files')",
    ], 5000)
    if item is not None:
        with page.expect_file_chooser(timeout=10000) as fc:
            item.click()
        fc.value.set_files([str(f) for f in files])
    else:
        # the hidden file input only exists while the menu is open
        page.locator("input[type='file']").first.set_input_files([str(f) for f in files])
    # wait for the thumbnails to finish uploading
    page.wait_for_timeout(2500 + 1500 * len(files))


def send(page, text):
    """Fills the message box and sends it, but only when the box holds exactly this text and nothing typed by someone else."""
    box = page.locator("rich-textarea div[contenteditable='true'], div[contenteditable='true'][role='textbox']").first
    want = "".join(text.split())
    for _ in range(3):
        box.fill(text)
        page.wait_for_timeout(400)
        btn = first_visible(page, ["button[aria-label*='Send message' i]", "button[aria-label*='Send' i]"], 15000)
        if btn is None:
            raise RuntimeError("Send button not found.")
        if "".join(box.inner_text().split()) == want:
            btn.click()
            return
    raise RuntimeError("The message box kept changing (is someone typing in the Gemini window?). Nothing was sent.")


def wait_for_image(page, timeout_s=180):
    deadline = time.time() + timeout_s
    text_since = None
    sel = "model-response generated-image img, model-response single-image img, model-response img[src*='googleusercontent']"
    while time.time() < deadline:
        imgs = page.locator(sel)
        n = imgs.count()
        if n:
            img = imgs.nth(n - 1)
            try:
                if img.is_visible() and img.evaluate("e => e.complete && e.naturalWidth > 0"):
                    return img
            except Exception:
                pass
        # Gemini sometimes answers in text instead (a refusal or a question): once the reply is finished
        # (its Redo button shows) and no picture follows, stop waiting
        if page.locator("model-response button[aria-label='Redo'], model-response button[aria-label='Good response']").count():
            if text_since is None:
                text_since = time.time()
            elif time.time() - text_since > 20:
                break
        page.wait_for_timeout(1000)
    last = page.locator("model-response").last
    said = last.inner_text()[:300] if last.count() else ""
    raise RuntimeError("No image. Gemini said: %s" % said.replace("\n", " "))


def is_picture(path):
    """True when the file really holds a whole picture (a download sometimes arrives empty)."""
    from PIL import Image
    try:
        with Image.open(path) as im:
            im.load()
            return min(im.size) >= 256
    except Exception:
        return False


def download(page, img, dest):
    """Saves the picture and checks that it opens; an empty or broken download is tried again."""
    for attempt in range(3):
        download_once(page, img, dest)
        if is_picture(dest):
            return
        dest.unlink(missing_ok=True)
        print("   the download arrived empty; trying again")
        page.wait_for_timeout(4000)
    raise RuntimeError("The picture was made but could not be downloaded. It is still in the Gemini chat: " + page.url)


def download_once(page, img, dest):
    # a full-screen image viewer (lightbox) sometimes opens over the chat and blocks the buttons
    for _ in range(3):
        if page.locator(".cdk-overlay-container img, .cdk-overlay-pane").count() == 0:
            break
        page.keyboard.press("Escape")
        page.wait_for_timeout(500)
    btn = None
    try:
        img.hover(timeout=8000)
        page.wait_for_timeout(500)
        btn = first_visible(page, ["button[aria-label*='Download full size' i]", "button[aria-label*='Download' i]"], 1500)
        if btn is None:
            # since Dec 2026 the download sits in the picture's "..." menu
            more = first_visible(page, ["model-response button[aria-label='More options']"], 4000)
            if more is not None:
                more.click()
                btn = first_visible(page, [".cdk-overlay-container [role='menuitem']:has-text('Download')",
                                           ".cdk-overlay-container button:has-text('Download')"], 4000)
    except Exception as e:
        print("   couldn't reach the download button:", str(e).splitlines()[0])
    if btn is not None:
        try:
            with page.expect_download(timeout=60000) as dl:
                btn.click()
            dl.value.save_as(str(dest))
            return
        except Exception as e:
            print("   full-size download failed, saving the preview instead:", e)
    # fallback: the preview shown in the chat
    data = img.evaluate("""async e => {
        const r = await fetch(e.src); const b = await r.blob();
        return await new Promise(res => { const f = new FileReader(); f.onload = () => res(f.result); f.readAsDataURL(b); });
    }""")
    import base64
    dest.write_bytes(base64.b64decode(data.split(",", 1)[1]))


def generate(context, page, p, extra="", attempt_files=None):
    """Runs one prompt in a new chat in the work tab. Returns (page, image)."""
    files = attempt_files if attempt_files is not None else []
    if attempt_files is None:
        for r in p.get("refs", []):
            f = find_kept(r)
            if f is None:
                raise RuntimeError(f"reference {r} is not kept yet")
            files.append(f)
    # "layout": screenshots of other games in the genre, used only as a layout guide
    layout = [ROOT / l for l in p.get("layout", [])] if attempt_files is None else []
    for f in layout:
        if not f.exists():
            raise RuntimeError(f"layout reference {f} not found")
    style_count = len(files)
    files = files + layout
    page = new_chat(context, page)
    attach(page, files)
    ask = "Create an image. " + p["full"]
    if p.get("aspect"):
        ask += f"\n\nAspect ratio {p['aspect']}."
    if layout:
        ask += (f"\n\nThe first {style_count} attached image(s) are the STYLE reference: match their art style, colours and outline weight exactly. "
                "The last attached image is a screenshot of another game in the same genre, given ONLY as a guide to the typical screen layout "
                "(where the board and panels sit). Do not copy its art, colours, logos, characters or text; redraw everything in the Tapzy style.")
    elif files:
        ask += "\n\nThe attached image(s) are style references only: match their style, colours and outline weight, but draw new content."
    if extra:
        ask += "\n\n" + extra
    send(page, ask)
    try:
        return page, wait_for_image(page)
    except RuntimeError as e:
        # now and then Gemini says its image tool ran out of calls for this turn and to ask again, or a picture
        # hangs at "Creating your image" (they take about 75 s): ask once more in a new chat
        said = str(e).split("Gemini said:")[-1].strip()
        if said and not re.search(r"again|new turn|Creating|error", said):
            raise
        print("   no picture yet; asking once more")
        page = new_chat(context, page)
        attach(page, files)
        send(page, ask)
        return page, wait_for_image(page)


def next_index(name):
    n = 1
    while (OUT / f"{name}_{n}.png").exists():
        n += 1
    return n


def select(items, key):
    if key == "todo":
        return [p for p in items if not kept_path(p).exists()]
    hit = [p for p in items if p["name"] == key or p["phase"] == key or p.get("group") == key]
    if not hit:
        sys.exit(f"No prompt, phase or group called {key}.")
    return hit


def cmd_gen(args):
    from playwright.sync_api import sync_playwright
    OUT.mkdir(exist_ok=True)
    todo = select(load_prompts(), args.key)
    with sync_playwright() as pw:
        _, context = connect(pw)
        page = work_tab(context)
        for i, p in enumerate(todo):
            for k in range(args.n):
                dest = OUT / f"{p['name']}_{next_index(p['name'])}.png"
                t = time.time()
                try:
                    page, img = generate(context, page, p)
                    download(page, img, dest)
                    print(f"ok   {dest.name}  ({time.time() - t:.0f}s)")
                except Exception as e:
                    print(f"FAIL {p['name']}: {str(e).splitlines()[0]}")
                    if "has been closed" in str(e) or "ECONNREFUSED" in str(e):
                        # the Gemini window went away: reopen it and carry on with the next image
                        print("     Chrome window closed; reopening it")
                        try:
                            context.browser.close()
                        except Exception:
                            pass
                        cmd_chrome(None)
                        time.sleep(10)
                        _, context = connect(pw)
                        page = work_tab(context)
                    if not args.keep_going:
                        sys.exit(1)
                if args.pause and not (i == len(todo) - 1 and k == args.n - 1):
                    time.sleep(args.pause)


def cmd_fix(args):
    from playwright.sync_api import sync_playwright
    items = {p["name"]: p for p in load_prompts()}
    p = items.get(args.name) or sys.exit("unknown prompt")
    base = kept_path(p)
    if not base.exists():
        sys.exit("keep a candidate first")
    with sync_playwright() as pw:
        _, context = connect(pw)
        dest = OUT / f"{p['name']}_{next_index(p['name'])}.png"
        page, img = generate(context, work_tab(context), p, extra="Redraw the attached image with one change: " + args.change, attempt_files=[base])
        download(page, img, dest)
        print("ok  ", dest.name)


def cmd_keep(args):
    items = {p["name"]: p for p in load_prompts()}
    p = items.get(args.name) or sys.exit("unknown prompt")
    src = OUT / f"{args.name}_{args.n}.png"
    if not src.exists():
        sys.exit(f"{src.name} not found")
    dest = kept_path(p)
    dest.parent.mkdir(exist_ok=True)
    shutil.copyfile(src, dest)
    print("kept", dest.relative_to(ROOT))


def cmd_list(_args):
    for p in load_prompts():
        mark = "kept" if kept_path(p).exists() else "    "
        cands = len(list(OUT.glob(p["name"] + "_*.png"))) if OUT.exists() else 0
        refs = ", ".join(p.get("refs", []))
        print(f"{mark}  {p['phase']:5} {p['name']:28} {cands} candidates   refs: {refs}")


def main():
    sys.stdout.reconfigure(line_buffering=True)  # progress shows up in logs as it happens
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("chrome")
    sub.add_parser("list")
    g = sub.add_parser("gen")
    g.add_argument("key")
    g.add_argument("-n", type=int, default=1)
    g.add_argument("--pause", type=float, default=10)
    g.add_argument("--keep-going", action="store_true")
    f = sub.add_parser("fix")
    f.add_argument("name")
    f.add_argument("change")
    k = sub.add_parser("keep")
    k.add_argument("name")
    k.add_argument("n", type=int)
    args = ap.parse_args()
    {"chrome": cmd_chrome, "list": cmd_list, "gen": cmd_gen, "fix": cmd_fix, "keep": cmd_keep}[args.cmd](args)


if __name__ == "__main__":
    main()
