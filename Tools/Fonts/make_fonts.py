"""
Makes Tapzy's fixed-weight fonts from the variable Google Fonts files (Unity's text cannot pick a weight itself).

  python Tools/Fonts/make_fonts.py <folder with Baloo2[wght].ttf and Nunito[wght].ttf>

Sources (SIL Open Font License 1.1): github.com/google/fonts, ofl/baloo2 and ofl/nunito.
The line metrics are rewritten so a line's middle is the middle of its capitals: text centred in a
button then looks centred. Output: Assets/Tapzy/Resources/Art/font.ttf (titles, buttons, numbers),
font_body.ttf (text) and font_strong.ttf (names and figures in text).
"""
import sys
from pathlib import Path

from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

OUT = Path(__file__).resolve().parents[2] / "Assets" / "Tapzy" / "Resources" / "Art"
JOBS = [  # source, weight, file, family name, ascent, descent (ascent - descent = capital height)
    ("Baloo2[wght].ttf", 800, "font.ttf", "Tapzy Title", 890, 288),
    ("Nunito[wght].ttf", 700, "font_body.ttf", "Tapzy Body", 960, 255),
    ("Nunito[wght].ttf", 900, "font_strong.ttf", "Tapzy Strong", 960, 255),
]

src = Path(sys.argv[1])
for name, weight, out, family, up, down in JOBS:
    f = instantiateVariableFont(TTFont(src / name), {"wght": weight})
    h, o = f["hhea"], f["OS/2"]
    h.ascent, h.descent, h.lineGap = up, -down, 0
    o.sTypoAscender, o.sTypoDescender, o.sTypoLineGap = up, -down, 0
    o.usWinAscent, o.usWinDescent = up, down
    o.usWeightClass = 400
    o.fsSelection = (o.fsSelection & ~0x21) | 0x40  # plain "Regular", so Unity never fakes a bold on top
    f["head"].macStyle = 0
    for i, text in ((1, family), (2, "Regular"), (3, family + " 1"), (4, family), (6, family.replace(" ", ""))):
        f["name"].setName(text, i, 3, 1, 0x409)
        f["name"].setName(text, i, 1, 0, 0)
    for i in (16, 17, 25):
        f["name"].removeNames(nameID=i)
    f.save(OUT / out)
    print(out, (OUT / out).stat().st_size // 1024, "KB")
