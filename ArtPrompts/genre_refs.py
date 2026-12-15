"""
Downloads Google Play screenshots of the top 3 games for each Tapzy launch genre, as style
references (look and layout only, never copied into Tapzy).

  py -3 ArtPrompts/genre_refs.py            all genres
  py -3 ArtPrompts/genre_refs.py carrom     one genre

Saves to ArtPrompts/genre_refs/<genre>/<rank>_<app>_<n>.png and a contact sheet per genre.
"""

import re
import sys
import urllib.parse
import urllib.request
from io import BytesIO
from pathlib import Path

from PIL import Image
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent / "genre_refs"
PER_APP = 4

GENRES = {
    "carrom": "carrom board game",
    "pool": "8 ball pool game",
    "four_in_a_row": "connect 4 game",
    "dots_boxes": "dots and boxes game",
    "block_fit": "block puzzle game",
    "gem_rush": "match 3 puzzle game",
    "bubble_burst": "bubble shooter game",
    "quiz_duel": "quiz game",
    "juice_slash": "fruit slice game",
}


def top_apps(page, query, n=3):
    url = "https://play.google.com/store/search?c=apps&hl=en_IN&gl=IN&q=" + urllib.parse.quote(query)
    page.goto(url, wait_until="domcontentloaded")
    page.wait_for_timeout(3000)
    ids = []
    for href in page.eval_on_selector_all("a[href*='/store/apps/details?id=']", "els => els.map(e => e.getAttribute('href'))"):
        m = re.search(r"id=([\w.]+)", href)
        if m and m.group(1) not in ids:
            pub = ".".join(m.group(1).lower().split(".")[:2])  # one game per publisher
            if any(".".join(i.lower().split(".")[:2]) == pub for i in ids):
                continue
            ids.append(m.group(1))
        if len(ids) == n:
            break
    return ids


def screenshots(page, app_id):
    page.goto(f"https://play.google.com/store/apps/details?id={app_id}&hl=en_IN&gl=IN", wait_until="domcontentloaded")
    page.wait_for_timeout(2500)
    title = page.locator("h1").first.inner_text().strip() if page.locator("h1").count() else app_id
    srcs = page.eval_on_selector_all(
        "img[alt*='Screenshot' i]",
        "els => els.map(e => e.getAttribute('srcset') || e.getAttribute('src'))")
    urls = []
    for s in srcs:
        if not s:
            continue
        best = s.split(",")[-1].strip().split(" ")[0]  # largest entry of a srcset
        base = best.split("=")[0]
        u = base + "=h1600"
        if u not in urls:
            urls.append(u)
    return title, urls[:PER_APP]


def safe(name):
    return re.sub(r"[^A-Za-z0-9]+", "_", name).strip("_")[:32]


def contact_sheet(folder, files):
    thumbs = []
    for f in files:
        im = Image.open(f).convert("RGB")
        im.thumbnail((360, 640))
        thumbs.append(im)
    if not thumbs:
        return
    cols = PER_APP
    rows = (len(thumbs) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * 370 + 10, rows * 650 + 10), (30, 30, 40))
    for i, im in enumerate(thumbs):
        sheet.paste(im, (10 + (i % cols) * 370, 10 + (i // cols) * 650))
    sheet.save(folder / "_sheet.png")


def main():
    sys.stdout.reconfigure(line_buffering=True)
    want = sys.argv[1:] or list(GENRES)
    with sync_playwright() as pw:
        browser = pw.chromium.launch(channel="chrome", headless=True)
        page = browser.new_page(locale="en-IN", viewport={"width": 1400, "height": 1000})
        for genre in want:
            folder = ROOT / genre
            folder.mkdir(parents=True, exist_ok=True)
            saved = []
            for rank, app_id in enumerate(top_apps(page, GENRES[genre]), 1):
                title, urls = screenshots(page, app_id)
                print(f"{genre}: #{rank} {title} ({app_id}) - {len(urls)} screenshots")
                for k, u in enumerate(urls, 1):
                    dest = folder / f"{rank}_{safe(title)}_{k}.png"
                    try:
                        req = urllib.request.Request(u, headers={"User-Agent": "Mozilla/5.0"})
                        data = urllib.request.urlopen(req, timeout=30).read()
                        Image.open(BytesIO(data)).convert("RGB").save(dest)
                        saved.append(dest)
                    except Exception as e:
                        print("   skip", u, e)
            contact_sheet(folder, saved)
        browser.close()


if __name__ == "__main__":
    main()
