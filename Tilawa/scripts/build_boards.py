"""Builds the Windows (WinUI 3) and GNOME (libadwaita) Tilawa design boards.

Usage, from the repository root: python3 Tilawa/scripts/build_boards.py
Writes every .dc.html board except the hand-made UI-Kit, and canvas.json, into design/windows and design/linux.
Edit this script, not the generated boards. Tokens come from generate_tokens.py.
"""
import json
import sys
from pathlib import Path

DESIGN = Path(__file__).resolve().parents[2] / "design"

FONTS = (
    '<link rel="preconnect" href="https://fonts.googleapis.com">\n'
    '<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin="">\n'
    '<link href="https://fonts.googleapis.com/css2?family=Amiri+Quran&amp;family=Scheherazade+New:wght@400;500&amp;'
    'family=Noto+Naskh+Arabic:wght@400;500&amp;display=swap" rel="stylesheet">'
)

HEART = '<path d="M7 12.1 2.3 7.6a2.9 2.9 0 0 1 4.1-4.1L7 4.1l.6-.6a2.9 2.9 0 1 1 4.1 4.1L7 12.1Z"></path>'
ICONS = {
    "home": ("0 0 16 16", "s", '<path d="M2.6 7.4 8 3l5.4 4.4"></path><path d="M4.2 6.2v7h7.6v-7"></path>'),
    "person": ("0 0 16 16", "s", '<circle cx="8" cy="5.4" r="2.8"></circle><path d="M2.8 13.8c0-2.6 2.3-4.2 5.2-4.2s5.2 1.6 5.2 4.2"></path>'),
    "clock": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="6"></circle><path d="M8 4.4V8l2.4 1.6"></path>'),
    "list": ("0 0 16 16", "s", '<path d="M2.4 4.6h11.2M2.4 8h11.2M2.4 11.4h11.2"></path>'),
    "gear": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="2.2"></circle><path d="M8 2v1.6M8 12.4V14M2 8h1.6M12.4 8H14M3.8 3.8l1.1 1.1M11.1 11.1l1.1 1.1M3.8 12.2l1.1-1.1M11.1 4.9l1.1-1.1"></path>'),
    "search": ("0 0 14 14", "s", '<circle cx="6.2" cy="6.2" r="4.2"></circle><path d="m9.4 9.4 2.8 2.8"></path>'),
    "queue": ("0 0 16 16", "s", '<rect x="1.8" y="3" width="12.4" height="10" rx="1.5"></rect><path d="M10.2 3v10"></path>'),
    "arrow_back": ("0 0 12 12", "s", '<path d="M9.5 6H2.5M5.5 2.8 2.3 6l3.2 3.2"></path>'),
    "chev_left": ("0 0 16 16", "s", '<path d="M10 3 5 8l5 5"></path>'),
    "chev_right": ("0 0 16 16", "s", '<path d="M6 3.5 10.5 8 6 12.5"></path>'),
    "chev_down": ("0 0 16 16", "s", '<path d="M4 6l4 4 4-4"></path>'),
    "shuffle": ("0 0 14 14", "s", '<path d="M1.8 4.2h2c2.8 0 3.6 5.6 6.4 5.6h2M1.8 9.8h2c1 0 1.8-.8 2.4-1.8M8.4 5.9c.6-1 1.4-1.7 2-1.7h2"></path>'),
    "sync": ("0 0 12 12", "s", '<path d="M1 6h1M3.5 3v6M6 1.2v9.6M8.5 3.4v5.2M11 6h-1"></path>'),
    "close": ("0 0 12 12", "s", '<path d="M3 3l6 6M9 3l-6 6"></path>'),
    "plus": ("0 0 12 12", "s", '<path d="M6 2.2v7.6M2.2 6h7.6"></path>'),
    "heart": ("0 0 14 14", "s", HEART),
    "heart_fill": ("0 0 14 14", "f", HEART),
    "star_fill": ("0 0 16 16", "f", '<path d="M8 2.4 9.8 6l4 .6-2.9 2.8.7 3.9L8 11.5l-3.6 1.8.7-3.9L2.2 6.6l4-.6Z"></path>'),
    "play": ("0 0 12 12", "f", '<path d="M3.4 1.8v8.4L10.4 6 3.4 1.8Z"></path>'),
    "pause": ("0 0 12 12", "f", '<rect x="2.6" y="2" width="2.4" height="8" rx="0.5"></rect><rect x="7" y="2" width="2.4" height="8" rx="0.5"></rect>'),
    "play_big": ("0 0 16 16", "f", '<path d="M4.6 2.6v10.8L13.2 8 4.6 2.6Z"></path>'),
    "pause_big": ("0 0 16 16", "f", '<rect x="3.4" y="2.6" width="3.2" height="10.8" rx="0.8"></rect><rect x="9.4" y="2.6" width="3.2" height="10.8" rx="0.8"></rect>'),
    "prev": ("0 0 16 16", "f", '<rect x="2.6" y="3.2" width="1.9" height="9.6" rx="0.6"></rect><path d="M13.4 3.6v8.8L6.2 8l7.2-4.4Z"></path>'),
    "next": ("0 0 16 16", "f", '<rect x="11.5" y="3.2" width="1.9" height="9.6" rx="0.6"></rect><path d="M2.6 3.6v8.8L9.8 8 2.6 3.6Z"></path>'),
    "volume": ("0 0 16 16", "f", '<path d="M8 2.2 4.6 5.1H2.2v5.8h2.4L8 13.8V2.2Z"></path><path d="M10.4 5.6a3.4 3.4 0 0 1 0 4.8" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"></path>'),
    "grip": ("0 0 12 12", "f", "".join(f'<circle cx="{x}" cy="{y}" r="1"></circle>' for y in (3, 6, 9) for x in (4.2, 7.8))),
    "warn": ("0 0 16 16", "s", '<path d="M8 2.4 14 13.2H2L8 2.4Z"></path><path d="M8 6.6v3M8 11.4v.2"></path>'),
    "offline": ("0 0 16 16", "s", '<path d="M2 6.2a9 9 0 0 1 3.4-1.9M14 6.2a9 9 0 0 0-5.2-2.3M4.3 8.7a5.6 5.6 0 0 1 1.9-1.2M11.7 8.7a5.6 5.6 0 0 0-1.6-1M6.6 11.1a2 2 0 0 1 2.8 0M2.6 2.6l10.8 10.8"></path>'),
    "music": ("0 0 16 16", "s", '<path d="M6 12V3.6l7-1.4v8.2"></path><circle cx="4.2" cy="12" r="1.8"></circle><circle cx="11.2" cy="10.4" r="1.8"></circle>'),
    "check": ("0 0 12 12", "s", '<path d="M2.4 6.2 4.9 8.6 9.6 3.6"></path>'),
    "more_h": ("0 0 16 16", "f", '<circle cx="3.5" cy="8" r="1.3"></circle><circle cx="8" cy="8" r="1.3"></circle><circle cx="12.5" cy="8" r="1.3"></circle>'),
    "more_v": ("0 0 16 16", "f", '<circle cx="8" cy="3.5" r="1.3"></circle><circle cx="8" cy="8" r="1.3"></circle><circle cx="8" cy="12.5" r="1.3"></circle>'),
    "menu": ("0 0 16 16", "s", '<path d="M2.5 4h11M2.5 8h11M2.5 12h11"></path>'),
    "theme": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="5.6"></circle><path d="M8 2.4a5.6 5.6 0 0 1 0 11.2Z" fill="currentColor"></path>'),
    "palette": ("0 0 16 16", "s", '<path d="M8 2.2a5.8 5.8 0 0 0 0 11.6c.9 0 1.4-.6 1.4-1.3 0-.8-.6-1.1-.6-1.8 0-.7.6-1.2 1.3-1.2h1.5a2.6 2.6 0 0 0 2.6-2.6c0-2.6-2.8-4.7-6.2-4.7Z"></path><circle cx="5.2" cy="7" r=".8"></circle><circle cx="7.6" cy="4.9" r=".8"></circle><circle cx="10.4" cy="5.6" r=".8"></circle>'),
}


def svg(name, size, color="currentColor", sw=1.35):
    vb, kind, body = ICONS[name]
    paint = 'fill="currentColor"' if kind == "f" else f'fill="none" stroke="currentColor" stroke-width="{sw}" stroke-linecap="round" stroke-linejoin="round"'
    return f'<svg width="{size}" height="{size}" viewBox="{vb}" {paint} aria-hidden="true" style="flex-shrink:0; color:{color};">{body}</svg>'


# Amiri Quran's tall ascent draws tile glyphs low. These em offsets move each glyph's ink centre onto the box centre,
# measured in Chrome with canvas measureText: (fontAscent - fontDescent - inkAscent + inkDescent) / 2.
# shortcut: measured for Amiri Quran only; the readerFont=Scheherazade New preview keeps them, re-measure if it becomes the default.
GLYPH_OFF = {"م": 0.685, "ع": 0.595, "س": 0.525, "ي": 0.61, "ﷲ": 0.115, "١": 0.36, "٢": 0.37, "٣": 0.365, "٤": 0.37, "٥": 0.375,
             "٦": 0.37, "٧": 0.36, "٨": 0.38, "٩": 0.35, "١٠": 0.36, "٦٧": 0.37}


def ink(text):
    return f'<span style="display:block; transform:translateY(-{GLYPH_OFF[text]}em);">{text}</span>'


# ---------------------------------------------------------------- sample data (matches design/macOS, PRODUCT.md wins)

class Reciter:
    def __init__(self, en, ar, letter, tile, styles, sync, fav=False):
        self.en, self.ar, self.letter, self.tile, self.styles, self.sync, self.fav = en, ar, letter, tile, styles, sync, fav


# Editions 74 (Al-Huthaify) and 102 (Al Muaiqly) are Full Audio in PRODUCT.md, so they carry no Sync badge.
RECITERS = [
    Reciter("Mishary Rashid Alafasy", "مشاري راشد العفاسي", "م", 0, "Murattal", True),
    Reciter("Abdur-Rahman As-Sudais", "عبد الرحمن السديس", "ع", 1, "Murattal", True),
    Reciter("Saud Ash-Shuraym", "سعود الشريم", "س", 2, "Murattal", True),
    Reciter("Mahmoud Khalil Al-Husary", "محمود خليل الحصري", "م", 3, "Murattal · Mujawwad", True),
    Reciter("Mohamed Siddiq Al-Minshawi", "محمد صديق المنشاوي", "م", 4, "Murattal · Mujawwad · Muʿallim", True, fav=True),
    Reciter("Abdul Basit Abdul Samad", "عبد الباسط عبد الصمد", "ع", 5, "Murattal · Mujawwad", True, fav=True),
    Reciter("Saad Al-Ghamdi", "سعد الغامدي", "س", 0, "Murattal", True),
    Reciter("Ali Al-Huthaify", "علي الحذيفي", "ع", 1, "Murattal", False),
    Reciter("Maher Al Muaiqly", "ماهر المعيقلي", "م", 2, "Murattal", False),
    Reciter("Yasser Al-Dosari", "ياسر الدوسري", "ي", 3, "Murattal", True),
]

EDITION = [
    ("١", "Al-Fatihah", "الفاتحة", 7, "0:51"),
    ("٢", "Al-Baqarah", "البقرة", 286, "2:05:57"),
    ("٣", "Ali 'Imran", "آل عمران", 200, "1:17:30"),
    ("٤", "An-Nisa", "النساء", 176, "1:19:45"),
    ("٥", "Al-Ma'idah", "المائدة", 120, "1:02:47"),
    ("٦", "Al-An'am", "الأنعام", 165, "1:12:15"),
    ("٧", "Al-A'raf", "الأعراف", 206, "1:22:52"),
    ("٨", "Al-Anfal", "الأنفال", 75, "30:23"),
    ("٩", "At-Tawbah", "التوبة", 129, "1:00:24"),
    ("١٠", "Yunus", "يونس", 109, "44:50"),
]

COLLECTIONS = [("Night recitation", 8), ("Ramaḍān tarāwīḥ", 14), ("For the kids", 5)]

# Al-Fatihah at 0:22 of 0:51 sits between the 3rd and 4th boundaries, so the player reads Āyah 4 of 7.
TICKS = [12, 24, 37, 52, 66, 80]
ALAFASY = "Mishary Rashid Alafasy · Murattal"

HISTORY = [
    ("Today", [
        ("Al-Mulk", "الملك", "Maher Al Muaiqly · Murattal", "Ḥafṣ", "100%", "9:12 AM"),
        ("Al-Kahf", "الكهف", "Mahmoud Khalil Al-Husary · Murattal", "Ḥafṣ", "62%", "8:40 AM"),
    ]),
    ("Yesterday", [
        ("Ar-Rahman", "الرحمن", "Abdur-Rahman As-Sudais · Murattal", "Ḥafṣ", "100%", "11:05 PM"),
        ("Ya-Sin", "يس", "Abdul Basit Abdul Samad · Mujawwad", "Ḥafṣ", "46%", "10:22 PM"),
        ("Al-Baqarah", "البقرة", "Yasser Al-Dosari · Murattal", "Ḥafṣ", "18%", "7:15 PM"),
    ]),
    ("Earlier this week", [
        ("Al-Insan", "الإنسان", "Mohamed Siddiq Al-Minshawi · Muʿallim", "Ḥafṣ", "100%", "Sat"),
        ("Yusuf", "يوسف", "Saud Ash-Shuraym · Murattal", "Warsh", "74%", "Fri"),
        ("As-Sajdah", "السجدة", "Mishary Rashid Alafasy · Murattal", "Ḥafṣ", "100%", "Thu"),
    ]),
]

FAVORITES = [
    ("Ar-Rahman", "الرحمن", "Abdur-Rahman As-Sudais · Murattal", "Today", "8:32"),
    ("Ya-Sin", "يس", "Abdul Basit Abdul Samad · Mujawwad", "Yesterday", "35:09"),
    ("Al-Mulk", "الملك", "Maher Al Muaiqly · Murattal", "3 days ago", "5:26"),
    ("Al-Kahf", "الكهف", "Mahmoud Khalil Al-Husary · Murattal", "Last week", "47:49"),
    ("Ad-Duhaa", "الضحى", "Mohamed Siddiq Al-Minshawi · Muʿallim", "Last week", "2:10"),
    ("Al-Fatihah", "الفاتحة", ALAFASY, "12 Sep", "0:51"),
    ("Al-Baqarah", "البقرة", ALAFASY, "12 Sep", "2:05:57"),
]

NIGHT = [
    ("Al-Mulk", "الملك", "Maher Al Muaiqly · Murattal", "5:26"),
    ("Ya-Sin", "يس", "Abdul Basit Abdul Samad · Mujawwad", "35:09"),
    ("Ar-Rahman", "الرحمن", "Abdur-Rahman As-Sudais · Murattal", "8:32"),
    ("Al-Kahf", "الكهف", "Mahmoud Khalil Al-Husary · Murattal", "47:49"),
    ("Al-Insan", "الإنسان", "Mohamed Siddiq Al-Minshawi · Muʿallim", "13:28"),
    ("As-Sajdah", "السجدة", "Mishary Rashid Alafasy · Murattal", "8:44"),
    ("Al-Muzzammil", "المزمل", "Maher Al Muaiqly · Murattal", "3:35"),
    ("An-Naba", "النبأ", "Yasser Al-Dosari · Murattal", None),  # recording left the catalog
]

SURAH_MENU = [("Play", "Enter"), ("Play Next", ""), ("Add to Queue", ""), None, ("Go to Reciter", ""), ("Go to Recording", ""), None,
              ("Add to Favorites", ""), ("Add to Collection", "▸"), None, ("Remove from Collection", ""), ("Remove from History", "Del")]
QUEUE_MENU = [("Play", "Enter"), None, ("Go to Reciter", ""), ("Go to Recording", ""), None, ("Add to Favorites", ""), ("Add to Collection", "▸"), None,
              ("Move Up", "Alt+Up"), ("Move Down", "Alt+Down"), None, ("Remove from Queue", "Del")]
SUBMENU = [("New Collection…", ""), None] + [(name, "") for name, _ in COLLECTIONS]
COLLECTION_MENU = [("Rename…", "F2"), ("Delete…", "")]

TILES_JS = """const TILES = [
  { bg: "#DEE9E2", ink: "#2F6B52", dbg: "#1E2B25", dink: "#6FBF9B" },
  { bg: "#EFE7D4", ink: "#8A6B23", dbg: "#2C271B", dink: "#C8A65C" },
  { bg: "#E0E3EE", ink: "#414C7A", dbg: "#1F2333", dink: "#8A97C8" },
  { bg: "#EDE1DA", ink: "#7E4F3C", dbg: "#2C221D", dink: "#C08B72" },
  { bg: "#DAE7E9", ink: "#2E6470", dbg: "#1B2729", dink: "#6FA8B2" },
  { bg: "#E8DFE7", ink: "#6A4566", dbg: "#271F26", dink: "#B189A8" },
];"""
RGBA_JS = """const RGBA = (hex, a) => {
  const h = hex.replace("#", "");
  const n = parseInt(h, 16);
  return `rgba(${(n >> 16) & 255},${(n >> 8) & 255},${n & 255},${a})`;
};"""


def js_vars(d, indent="      "):
    out = []
    for k, v in d.items():
        val = f'mica ? "{v[0]}" : "{v[1]}"' if isinstance(v, tuple) else f'"{v}"'
        out.append(f'{indent}"{k}": {val},')
    return "\n".join(out)


# ---------------------------------------------------------------- platform base

class Platform:
    is_win = False

    # -- page
    def page(self, title, inner, w, h):
        root = "\n".join(f"    {k}: {v[0] if isinstance(v, tuple) else v};" for k, v in {**self.LIGHT, **self.ROOT_ACCENT}.items())
        props = dict(self.PROPS)
        props["$preview"] = {"width": w, "height": h}
        return f"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title}</title>
<script src="./_runtime/react.js"></script>
<script src="./_runtime/react-dom.js"></script>
<script src="./_runtime/support.js"></script>
</head>
<body>
<x-dc>
<helmet>
{FONTS}
<style>
  :root {{
{root}
    --quran: 'Amiri Quran', 'Scheherazade New', serif;
  }}
  body {{ margin: 0; background: {self.BODY_BG}; font-family: {self.FONT}; -webkit-font-smoothing: antialiased; }}
</style>
</helmet>
<div style="{{{{ theme }}}}">
{inner}
</div>
</x-dc>
<script type="text/x-dc" data-dc-script data-props='{json.dumps(props, ensure_ascii=False, separators=(",", ":"))}'>
{self.script()}
</script>
</body>
</html>
"""

    def sheet(self, label, w, h, inner, pad="28px 32px"):
        return (f'<div data-screen-label="{label}" style="position:relative; width:{w}px; height:{h}px; overflow:hidden; box-sizing:border-box; '
                f'padding:{pad}; border-radius:{self.WIN_R}px; background:{self.SHEET_BG}; color:var(--label);">{inner}</div>')

    # -- small parts
    def acc(self):
        return "var(--accent)" if self.is_win else "var(--accent-fg)"

    def arabic(self, text, size=14, color="var(--label2)"):
        return f'<span style="font-family:var(--quran); font-size:{size}px; line-height:1.5; color:{color}; white-space:nowrap;">{text}</span>'

    def letter_tile(self, letter, t, size, fs=None, radius=None):
        r = self.CARD_R if radius is None else radius
        return (f'<div style="width:{size}px; height:{size}px; border-radius:{r}px; flex-shrink:0; background:var(--t{t}-bg); color:var(--t{t}-ink); '
                f'display:flex; align-items:center; justify-content:center; font-family:var(--quran); font-size:{fs or round(size * 0.42)}px;">{ink(letter)}</div>')

    def number_tile(self, num, size):
        r = 8 if size >= 40 else 6
        return (f'<div style="width:{size}px; height:{size}px; border-radius:{r}px; flex-shrink:0; background:var(--mushaf); border:1px solid var(--hairline); '
                f'box-sizing:border-box; display:flex; align-items:center; justify-content:center; font-family:var(--quran); font-size:{round(size * 0.42)}px; color:var(--orn-b);">{ink(num)}</div>')

    def ornament_tile(self, glyph, size=148, fs=56):
        rule = ('<div style="position:absolute; left:14px; right:14px; bottom:12px; display:flex; align-items:center; gap:4px;">'
                '<div style="flex:1; height:1px; background:var(--orn-b); opacity:0.4;"></div>'
                '<div style="width:4px; height:4px; border-radius:50%; background:var(--orn-b); opacity:0.5;"></div>'
                '<div style="flex:1; height:1px; background:var(--orn-b); opacity:0.4;"></div></div>')
        return (f'<div style="width:{size}px; height:{size}px; border-radius:{self.CARD_R}px; flex-shrink:0; position:relative; background:var(--orn-s); '
                f'border:1px solid var(--hairline); box-sizing:border-box; display:flex; align-items:center; justify-content:center;">'
                f'<div style="font-family:var(--quran); font-size:{fs}px; color:var(--orn-b);">{ink(glyph)}</div>{rule}</div>')

    def kicker(self, text):
        return f'<div style="font-size:11px; font-weight:{self.FW}; letter-spacing:0.05em; text-transform:uppercase; color:var(--label2);">{text}</div>'

    def tag(self, text, kind="sync"):
        if kind == "sync":
            style = f"background:var(--accent-soft); color:{self.acc()};"
        elif kind == "featured":
            style = "background:var(--orn-s); color:var(--orn-t); border:1px solid var(--hairline);"
        else:
            style = "background:var(--seg); color:var(--label2);"
        return f'<div style="padding:1px 6px; border-radius:4px; {style} font-size:10px; font-weight:600; white-space:nowrap; flex-shrink:0;">{text}</div>'

    def badge(self, kind):
        """Exclusive capability badge on a style row."""
        if kind == "sync":
            return (f'<div style="display:flex; align-items:center; gap:5px; padding:3px 8px; border-radius:4px; background:var(--accent-soft); color:{self.acc()}; '
                    f'font-size:11px; font-weight:600; flex-shrink:0;">{svg("sync", 10, sw=1.2)}Verse Sync</div>')
        return ('<div style="padding:3px 8px; border-radius:4px; background:var(--seg); color:var(--label2); font-size:11px; font-weight:600; flex-shrink:0;">'
                'Full Audio</div>')

    def heading(self, title, count=None, trailing=""):
        cnt = f'<div style="font-size:12px; color:var(--label2);">{count}</div>' if count else ""
        return (f'<div style="display:flex; align-items:center; gap:10px; flex-shrink:0;"><div style="display:flex; align-items:baseline; gap:10px;">'
                f'<div style="font-size:{self.H1}px; font-weight:{self.FW_TITLE}; letter-spacing:-0.015em;">{title}</div>{cnt}</div>'
                f'<div style="flex:1;"></div>{trailing}</div>')

    def section(self, title, count=None, trailing=""):
        cnt = f'<div style="font-size:12px; color:var(--label2);">{count}</div>' if count else ""
        return (f'<div style="display:flex; align-items:center; gap:8px; flex-shrink:0;"><div style="font-size:14px; font-weight:{self.FW_TITLE};">{title}</div>'
                f'{cnt}<div style="flex:1;"></div>{trailing}</div>')

    def group_label(self, text):
        return f'<div style="font-size:12px; font-weight:{self.FW}; color:var(--label2); padding:2px 2px 0; flex-shrink:0;">{text}</div>'

    def spinner(self, size, color="var(--accent)", track="transparent"):
        return (f'<div style="width:{size}px; height:{size}px; border-radius:50%; box-sizing:border-box; border:2px solid {track}; '
                f'border-top-color:{color}; border-right-color:{color}; flex-shrink:0;"></div>')

    def eq(self):
        a = self.acc()
        return ('<div style="display:flex; align-items:flex-end; gap:2px; height:12px; flex-shrink:0;">'
                f'<div style="width:2px; height:6px; background:{a};"></div><div style="width:2px; height:11px; background:{a};"></div>'
                f'<div style="width:2px; height:8px; background:{a};"></div></div>')

    def card(self, inner, extra=""):
        return f'<div style="border-radius:{self.CARD_R}px; background:var(--card); border:1px solid var(--hairline); flex-shrink:0; {extra}">{inner}</div>'

    def list_card(self, rows, header=""):
        return self.card(header + "".join(rows), "overflow:hidden; display:flex; flex-direction:column;")

    # -- list rows
    def row(self, cells, active=False, last=False, two=False):
        h = (52 if two else 44) if self.is_win else (58 if two else 50)
        pad = "0 14px" if self.is_win else "0 16px"
        bg = " background:var(--accent-wash);" if active else ""
        bar = ('<div style="position:absolute; left:0; top:50%; margin-top:-10px; width:3px; height:20px; border-radius:2px; background:var(--accent);"></div>'
               if active and self.is_win else "")
        border = "" if last else " border-bottom:1px solid var(--hairline);"
        hov = "" if active else ' style-hover="background:var(--subtle);"'
        return (f'<div style="position:relative; display:flex; align-items:center; gap:12px; height:{h}px; padding:{pad}; box-sizing:border-box; '
                f'flex-shrink:0;{border}{bg}"{hov}>{bar}{cells}</div>')

    def title_cell(self, en, ar, sub=None, active=False, dim=False, width=None):
        w = f"width:{width}px; flex-shrink:0;" if width else "flex:1;"
        fw = self.FW_TITLE if active else self.FW_ROW
        color = self.acc() if active else ("var(--label2)" if dim else "inherit")
        line2 = (f'<div style="font-size:11.5px; color:var(--label2); white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{sub}</div>'
                 if sub else "")
        return (f'<div style="{w} min-width:0; display:flex; flex-direction:column; line-height:1.3;">'
                f'<div style="display:flex; align-items:baseline; gap:8px; min-width:0;"><span style="font-size:13px; font-weight:{fw}; color:{color}; '
                f'white-space:nowrap;">{en}</span>{self.arabic(ar)}</div>{line2}</div>')

    def col(self, text, w, color="var(--label2)", align="right"):
        return (f'<div style="width:{w}px; flex-shrink:0; text-align:{align}; font-size:12px; font-variant-numeric:tabular-nums; color:{color}; '
                f'white-space:nowrap;">{text}</div>')

    def heart_cell(self, on):
        return svg("heart_fill", 12, self.acc()) if on else svg("heart", 12, "var(--label3)", 1.2)

    def grip_cell(self):
        return f'<div title="Drag to reorder" style="display:flex; flex-shrink:0;">{svg("grip", 12, "var(--label3)")}</div>'

    def more_cell(self, title="More actions"):
        icon = "more_h" if self.is_win else "more_v"
        return (f'<div title="{title}" style="width:28px; height:28px; border-radius:{self.CTRL_R}px; display:flex; align-items:center; justify-content:center; '
                f'color:var(--label2); flex-shrink:0;" style-hover="background:var(--subtle);">{svg(icon, 14)}</div>')

    def remove_cell(self, title):
        return (f'<div title="{title}" style="width:28px; height:28px; border-radius:{self.CTRL_R}px; display:flex; align-items:center; justify-content:center; '
                f'color:var(--label2); flex-shrink:0;" style-hover="background:var(--subtle);">{svg("close", 11, sw=1.4)}</div>')

    # -- player bar
    def player(self, state="playing"):
        s = dict(num="١", title="Al-Fatihah", sub=ALAFASY, el="0:22", dur="0:51", frac=43, ticks=TICKS, main="pause_big", right="pill", off=False)
        if state == "paused":
            s.update(main="play_big")
        elif state == "untimed":
            s.update(num="٦٧", title="Al-Mulk", sub="Maher Al Muaiqly · Murattal", el="1:41", dur="5:26", frac=31, ticks=None, right=None)
        elif state == "buffering":
            s.update(main="spinner", right="buffering")
        elif state == "failed":
            s.update(main="play_big", right="failed")
        elif state == "idle":
            s.update(num=None, title="Nothing playing", sub="Choose a surah to start listening", el="0:00", dur="0:00", frac=0, ticks=None,
                     main="play_big", right=None, off=True)
        tile = (self.number_tile(s["num"], 52) if s["num"] else
                f'<div style="width:52px; height:52px; border-radius:8px; border:1px dashed var(--stroke); box-sizing:border-box; display:flex; '
                f'align-items:center; justify-content:center; flex-shrink:0;">{svg("music", 18, "var(--label3)")}</div>')
        tcolor = "var(--label2)" if s["off"] else "inherit"
        left = (f'<div style="width:290px; display:flex; align-items:center; gap:12px; flex-shrink:0;">{tile}<div style="min-width:0;">'
                f'<div style="font-size:13.5px; font-weight:{self.FW_TITLE}; color:{tcolor};">{s["title"]}</div>'
                f'<div style="font-size:11.5px; color:var(--label2); white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{s["sub"]}</div></div></div>')
        r = 4 if self.is_win else 999
        small = (lambda icon, title: f'<div title="{title}" style="width:32px; height:32px; border-radius:{r}px; display:flex; align-items:center; '
                 f'justify-content:center;" style-hover="background:var(--subtle);">{svg(icon, 14)}</div>')
        inner = self.spinner(16, "var(--on-accent)") if s["main"] == "spinner" else svg(s["main"], 15)
        main_title = {"pause_big": "Pause (Space)", "play_big": "Play (Space)", "spinner": "Buffering"}[s["main"]]
        main = (f'<div title="{main_title}" style="width:38px; height:38px; border-radius:999px; background:var(--accent); color:var(--on-accent); display:flex; '
                f'align-items:center; justify-content:center;">{inner}</div>')
        dim = " opacity:0.4;" if s["off"] else ""
        center = (f'<div style="flex:1; display:flex; flex-direction:column; align-items:center; gap:6px;{dim}">'
                  f'<div style="display:flex; align-items:center; gap:8px;">{small("prev", "Previous")}{main}{small("next", "Next")}</div>'
                  f'{self.slider(s["el"], s["dur"], s["frac"], s["ticks"], not s["off"])}</div>')
        right = ""
        if s["right"] == "pill":
            right = self.ayah_pill("Āyah 4 of 7")
        elif s["right"] == "buffering":
            right = f'<div style="display:flex; align-items:center; gap:8px; font-size:12px; color:var(--label2);">{self.spinner(14, "var(--label2)")}Buffering…</div>'
        elif s["right"] == "failed":
            right = (f'<div style="display:flex; align-items:center; gap:8px; font-size:12px; color:var(--danger); white-space:nowrap;">{svg("warn", 14)}'
                     f'Couldn&#39;t play this surah</div>{self.btn("Retry", size="sm")}')
        vol = (f'<div title="Volume" style="display:flex; align-items:center; gap:7px;">{svg("volume", 12, "var(--label2)")}'
               '<div style="position:relative; width:72px; height:4px; border-radius:2px; background:var(--seg);">'
               '<div style="position:absolute; left:0; width:78%; height:4px; border-radius:2px; background:var(--label2);"></div></div></div>')
        right = f'<div style="width:290px; display:flex; align-items:center; justify-content:flex-end; gap:12px; flex-shrink:0;">{right}{vol}</div>'
        return (f'<div style="height:84px; flex-shrink:0; box-sizing:border-box; {self.PLAYER_SURFACE} border-top:1px solid var(--hairline); padding:0 18px; '
                f'display:flex; align-items:center; gap:16px;">{left}{center}{right}</div>')

    def slider(self, el, dur, frac, ticks, thumb):
        time = lambda t, align: f'<div style="width:34px; text-align:{align}; font-size:10.5px; font-variant-numeric:tabular-nums; color:var(--label2);">{t}</div>'
        marks = "".join(self.tick(t) for t in ticks or [])
        fill = f'<div style="position:absolute; left:0; width:{frac}%; height:4px; border-radius:2px; background:var(--accent);"></div>' if frac else ""
        label = "Seek, timed: one mark per āyah boundary" if ticks else "Seek"
        return (f'<div title="{label}" style="display:flex; align-items:center; gap:10px; width:100%; max-width:460px;">{time(el, "right")}'
                f'<div style="position:relative; flex:1; height:16px; display:flex; align-items:center;">'
                f'<div style="position:absolute; left:0; right:0; height:4px; border-radius:2px; background:var(--seg);"></div>{fill}{marks}'
                f'{self.thumb(frac) if thumb else ""}</div>{time(dur, "left")}</div>')

    # -- reciter card
    def reciter_card(self, r, heart=None, hover=False):
        heart_html = ""
        if heart:
            on = heart == "fav"
            heart_html = (f'<div title="{"Remove from Favorites" if on else "Add to Favorites"}" style="position:absolute; top:8px; right:8px; width:28px; '
                          f'height:28px; border-radius:{self.HEART_R}px; background:var(--card-hi); border:1px solid var(--hairline); box-sizing:border-box; '
                          f'display:flex; align-items:center; justify-content:center;">'
                          f'{svg("heart_fill", 13, self.acc()) if on else svg("heart", 13, "var(--label)", 1.3)}</div>')
        sync = self.tag("Sync") if r.sync else ""
        lift = " background:var(--card-hi); box-shadow:0 4px 14px rgba(0,0,0,0.10);" if hover else ""
        return (f'<div style="border-radius:{self.CARD_R}px; overflow:hidden; background:var(--card); border:1px solid var(--hairline); display:flex; '
                f'flex-direction:column;{lift}" style-hover="background:var(--card-hi);">'
                f'<div style="position:relative; aspect-ratio:4/3; background:var(--t{r.tile}-bg); display:flex; align-items:center; justify-content:center; '
                f'font-family:var(--quran); font-size:58px; color:var(--t{r.tile}-ink); border-bottom:1px solid var(--hairline);">{ink(r.letter)}{heart_html}</div>'
                f'<div style="padding:11px 12px; display:flex; flex-direction:column; gap:3px; min-width:0;">'
                f'<div style="font-size:13.5px; font-weight:{self.FW_TITLE}; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{r.en}</div>'
                f'<div style="font-family:var(--quran); font-size:14px; line-height:1.5; color:var(--label2);">{r.ar}</div>'
                f'<div style="display:flex; align-items:center; gap:6px; padding-top:2px; min-width:0;"><div style="font-size:11px; color:var(--label2); '
                f'white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{r.styles}</div>{sync}</div></div></div>')

    def grid(self, cards, cols=4):
        return f'<div style="display:grid; grid-template-columns:repeat({cols}, minmax(0,1fr)); gap:16px; flex-shrink:0;">{"".join(cards)}</div>'

    # -- menus
    def menu(self, items, width, hot=None):
        out = []
        for it in items:
            if it is None:
                out.append(self.MENU_SEP)
                continue
            label, accel = it
            sub = accel == "▸"
            trail = svg("chev_right", 12, "var(--label2)") if sub else (
                f'<div style="font-size:11.5px; color:var(--label2);">{accel}</div>' if accel and self.is_win else "")
            bg = " background:var(--subtle-sel);" if label == hot else ""
            out.append(f'<div style="display:flex; align-items:center; gap:12px; height:{self.MENU_ITEM_H}px; padding:0 12px; border-radius:{self.CTRL_R}px; '
                       f'font-size:13px;{bg}" style-hover="background:var(--subtle);"><div style="flex:1; white-space:nowrap;">{label}</div>{trail}</div>')
        return f'<div style="width:{width}px; flex-shrink:0; {self.MENU_SURFACE}">{"".join(out)}</div>'

    # -- status / empty states
    def status(self, icon, title, desc, action=None):
        act = f'<div style="margin-top:8px;">{self.btn(action, kind="primary", size="sm")}</div>' if action else ""
        return (f'<div style="height:100%; display:flex; flex-direction:column; align-items:center; justify-content:center; text-align:center; gap:6px; padding:0 24px;">'
                f'{svg(icon, self.STATUS_ICON, "var(--label3)", 1.2)}<div style="font-size:{self.STATUS_TITLE}px; font-weight:{self.FW_TITLE}; margin-top:6px;">{title}</div>'
                f'<div style="font-size:12px; color:var(--label2); max-width:300px; line-height:1.45;">{desc}</div>{act}</div>')


# ---------------------------------------------------------------- Windows (WinUI 3 / Fluent 2)

class Win(Platform):
    is_win = True
    key, folder, short, suffix = "windows", "windows", "Windows", "WinUI 3"
    FONT = '"Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, sans-serif'
    BODY_BG = "#DDE1E8"
    SHEET_BG = "var(--mica-wall)"
    WIN_R, CARD_R, CTRL_R, HEART_R = 8, 8, 4, 4
    FW, FW_TITLE, FW_ROW = 600, 600, 400
    H1 = 24
    STATUS_ICON, STATUS_TITLE = 32, 15
    MENU_ITEM_H = 30
    MENU_SURFACE = ("padding:4px; border-radius:8px; background:var(--flyout); border:1px solid var(--hairline); box-sizing:border-box; "
                    "box-shadow:0 8px 16px rgba(0,0,0,0.14);")
    MENU_SEP = '<div style="height:1px; margin:4px -4px; background:var(--hairline);"></div>'
    PLAYER_SURFACE = "background:var(--player); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur);"
    PROPS = {
        "appearance": {"editor": "enum", "options": ["Light", "Dark"], "default": "Light", "tsType": "string", "section": "Appearance"},
        "accent": {"editor": "enum", "options": ["System", "Green", "Gold"], "default": "Green", "tsType": "string", "section": "Appearance"},
        "mica": {"editor": "boolean", "default": True, "tsType": "boolean", "section": "Appearance"},
        "readerFont": {"editor": "enum", "options": ["Amiri Quran", "Scheherazade New"], "default": "Amiri Quran", "tsType": "string", "section": "Typography"},
    }
    LIGHT = {
        "--mica-wall": ("linear-gradient(160deg, #F4F2EE 0%, #EFF1F5 55%, #EAECEF 100%)", "#F3F3F3"),
        "--layer": ("rgba(255,255,255,0.72)", "#F9F9F9"),
        "--card": ("rgba(255,255,255,0.75)", "#FFFFFF"),
        "--card-hi": "rgba(255,255,255,0.92)",
        "--player": ("rgba(249,249,249,0.86)", "#F3F3F3"),
        "--flyout": ("rgba(252,252,252,0.96)", "#F9F9F9"),
        "--ctrl": "rgba(255,255,255,0.70)",
        "--subtle": "rgba(0,0,0,0.038)",
        "--subtle-sel": "rgba(0,0,0,0.055)",
        "--label": "#1A1A1A",
        "--label2": "#5C5C5C",
        "--label3": "rgba(0,0,0,0.44)",
        "--hairline": "rgba(0,0,0,0.08)",
        "--stroke": "rgba(0,0,0,0.16)",
        "--seg": "rgba(0,0,0,0.07)",
        "--blur": "saturate(140%) blur(20px)",
        "--mushaf": "#FDFBF7",
        "--orn-s": "#FBF6EC",
        "--orn-b": "#B08A3E",
        "--orn-t": "#6B5220",
        "--danger": "#C42B1C",
        "--caution-bg": "#FFF4CE",
        "--caution-fg": "#9D5D00",
        "--dialog": "#FFFFFF",
        "--dialog-foot": "#F3F3F3",
        "--smoke": "rgba(0,0,0,0.30)",
    }
    DARK = {
        "--mica-wall": ("linear-gradient(160deg, #22201D 0%, #1D1F24 55%, #181A1E 100%)", "#202020"),
        "--layer": ("rgba(44,44,48,0.55)", "#272727"),
        "--card": ("rgba(255,255,255,0.055)", "#2D2D30"),
        "--card-hi": "rgba(255,255,255,0.085)",
        "--player": ("rgba(39,39,43,0.88)", "#2B2B2E"),
        "--flyout": ("rgba(44,44,44,0.96)", "#2C2C2C"),
        "--ctrl": "rgba(255,255,255,0.06)",
        "--subtle": "rgba(255,255,255,0.06)",
        "--subtle-sel": "rgba(255,255,255,0.08)",
        "--label": "#FFFFFF",
        "--label2": "#C5C5C5",
        "--label3": "rgba(255,255,255,0.54)",
        "--hairline": "rgba(255,255,255,0.08)",
        "--stroke": "rgba(255,255,255,0.12)",
        "--seg": "rgba(255,255,255,0.10)",
        "--blur": "saturate(140%) blur(20px)",
        "--mushaf": "#17140F",
        "--orn-s": "#211B12",
        "--orn-b": "#C9A45C",
        "--orn-t": "#E2C88E",
        "--danger": "#FF99A4",
        "--caution-bg": "#433519",
        "--caution-fg": "#FCE100",
        "--dialog": "#2B2B2B",
        "--dialog-foot": "#202020",
        "--smoke": "rgba(0,0,0,0.40)",
    }
    ROOT_ACCENT = {"--accent": "#1B7A5A", "--on-accent": "#FFFFFF", "--accent-soft": "rgba(27,122,90,0.12)",
                   "--accent-wash": "rgba(27,122,90,0.08)", "--accent-border": "rgba(27,122,90,0.35)"}

    def script(self):
        return ("""const ACCENTS = {
  System: { light: "#0067C0", dark: "#60CDFF", onLight: "#FFFFFF", onDark: "#000000" },
  Green:  { light: "#1B7A5A", dark: "#3FBF8F", onLight: "#FFFFFF", onDark: "#062117" },
  Gold:   { light: "#97762B", dark: "#D8B463", onLight: "#FFFFFF", onDark: "#211705" },
};
""" + RGBA_JS + "\n" + TILES_JS + """
class Component extends DCLogic {
  themeVars() {
    const dark = (this.props.appearance ?? "Light") === "Dark";
    const mica = this.props.mica ?? true;
    const font = this.props.readerFont ?? "Amiri Quran";
    const vars = dark ? {
""" + js_vars(self.DARK) + """
    } : {
""" + js_vars(self.LIGHT) + """
    };
    const pick = ACCENTS[this.props.accent ?? "Green"] ?? ACCENTS.System;
    const acc = dark ? pick.dark : pick.light;
    vars["--accent"] = acc;
    vars["--on-accent"] = dark ? pick.onDark : pick.onLight;
    vars["--accent-soft"] = RGBA(acc, dark ? 0.18 : 0.12);
    vars["--accent-wash"] = RGBA(acc, dark ? 0.12 : 0.08);
    vars["--accent-border"] = RGBA(acc, dark ? 0.42 : 0.35);
    vars["--quran"] = `'${font}', 'Amiri Quran', serif`;
    TILES.forEach((t, i) => {
      vars[`--t${i}-bg`] = dark ? t.dbg : t.bg;
      vars[`--t${i}-ink`] = dark ? t.dink : t.ink;
    });
    return vars;
  }
  renderVals() { return { theme: this.themeVars() }; }
}""")

    # -- controls
    def btn(self, label, icon=None, kind="std", size="md", disabled=False):
        h = 32 if size == "md" else 28
        fs = 13 if size == "md" else 12
        ic = svg(icon, 12) if icon else ""
        op = " opacity:0.4;" if disabled else ""
        if kind == "primary":
            style = "background:var(--accent); color:var(--on-accent); font-weight:600;"
        elif kind == "flat":
            style = "color:var(--accent); font-weight:600;"
        else:
            style = "background:var(--ctrl); border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke);"
        return (f'<div style="height:{h}px; padding:0 {14 if size == "md" else 12}px; border-radius:4px; box-sizing:border-box; {style} font-size:{fs}px; '
                f'display:flex; align-items:center; justify-content:center; gap:7px; white-space:nowrap; flex-shrink:0;{op}">{ic}{label}</div>')

    def icon_btn(self, icon, title, on=False, std=False, color=None):
        style = ("background:var(--ctrl); border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke);" if std else "")
        return (f'<div title="{title}" style="width:32px; height:32px; border-radius:4px; box-sizing:border-box; {style} display:flex; align-items:center; '
                f'justify-content:center; flex-shrink:0;" style-hover="background:var(--subtle);">{svg(icon, 14, color or "currentColor")}</div>')

    def chip(self, label, on=False, icon=None):
        ic = svg(icon, 10, sw=1.2) if icon else ""
        style = ("background:var(--accent); color:var(--on-accent); font-weight:600;" if on else
                 "background:var(--ctrl); border:1px solid var(--hairline);")
        return (f'<div style="height:28px; padding:0 12px; border-radius:4px; box-sizing:border-box; {style} font-size:12px; display:flex; align-items:center; '
                f'gap:6px;" style-hover="background:var(--card-hi);">{ic}{label}</div>')

    def ayah_pill(self, text):
        return (f'<div title="Current āyah" style="padding:4px 10px; border-radius:999px; background:var(--accent-soft); color:var(--accent); '
                f'border:1px solid var(--accent-border); font-size:10.5px; font-weight:600; white-space:nowrap;">{text}</div>')

    def tick(self, t):
        return f'<div style="position:absolute; left:{t}%; width:1.5px; height:7px; background:var(--label3);"></div>'

    def thumb(self, frac):
        return (f'<div style="position:absolute; left:{frac}%; margin-left:-8px; width:16px; height:16px; border-radius:50%; background:var(--card-hi); '
                'border:1px solid var(--stroke); box-sizing:border-box; display:flex; align-items:center; justify-content:center;">'
                '<div style="width:8px; height:8px; border-radius:50%; background:var(--accent);"></div></div>')

    def col_header(self, cells):
        inner = "".join(f'<div style="{style}">{text}</div>' for text, style in cells)
        return (f'<div style="display:flex; align-items:center; gap:12px; height:34px; padding:0 14px; border-bottom:1px solid var(--hairline); '
                f'font-size:11px; font-weight:600; color:var(--label2); flex-shrink:0;">{inner}</div>')

    def play_cell(self, state="play"):
        color = {"pause": "var(--accent)", "off": "var(--label3)"}.get(state, "var(--label2)")
        title = {"pause": "Pause", "off": "Unavailable"}.get(state, "Play")
        return (f'<div title="{title}" style="width:26px; display:flex; justify-content:center; color:{color}; '
                f'flex-shrink:0;">{svg("play" if state == "off" else state, 10)}</div>')

    # -- shell
    def titlebar(self, back, crumb, search, queue):
        hov = ' style-hover="background:var(--subtle);"' if back else ""
        op = "" if back else " opacity:0.35;"
        crumb_html = f'<div style="font-size:12px; color:var(--label2); margin-left:10px;">{crumb}</div>' if crumb else ""
        q_on = " background:var(--subtle-sel); color:var(--accent);" if queue else ""
        caps = "".join(f'<div style="width:46px; display:flex; align-items:center; justify-content:center; font-size:11px;">{c}</div>' for c in "—□✕")
        return (f'<div style="height:36px; flex-shrink:0; display:flex; align-items:center; padding:0 0 0 12px;">'
                f'<div title="{f"Back to {back} (Alt+Left)" if back else "Back"}" style="width:28px; height:28px; border-radius:4px; display:flex; '
                f'align-items:center; justify-content:center;{op}"{hov}>{svg("arrow_back", 12, sw=1.4)}</div>'
                '<div style="width:16px; height:16px; border-radius:4px; background:var(--accent); color:var(--on-accent); display:flex; align-items:center; '
                'justify-content:center; font-size:10px; font-weight:700; margin-left:6px;">ت</div>'
                f'<div style="font-size:12px; font-weight:600; margin-left:8px;">Tilawa</div>{crumb_html}<div style="flex:1;"></div>'
                '<div style="display:flex; align-items:center; gap:8px; width:280px; height:26px; padding:0 10px; border-radius:4px; background:var(--ctrl); '
                'border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke); box-sizing:border-box;">'
                f'<div style="font-size:12px; color:var(--label2); flex:1;">{search} (Ctrl+F)</div>{svg("search", 12, "var(--label2)", 1.4)}</div>'
                f'<div style="flex:1;"></div><div title="{"Hide Queue" if queue else "Show Queue"}" style="width:32px; height:26px; border-radius:4px; '
                f'display:flex; align-items:center; justify-content:center; margin-right:6px;{q_on}" style-hover="background:var(--subtle);">'
                f'{svg("queue", 14, sw=1.25)}</div><div style="display:flex; height:36px;">{caps}</div></div>')

    def nav_item(self, icon, label, sel, count=None, h=36, icon_color=None):
        bar = '<div style="position:absolute; left:0; width:3px; height:16px; border-radius:2px; background:var(--accent);"></div>' if sel else ""
        bg = " background:var(--subtle-sel);" if sel else ""
        hov = "" if sel else ' style-hover="background:var(--subtle);"'
        cnt = (f'<div style="flex:1;"></div><div style="font-size:11px; color:var(--label2); font-variant-numeric:tabular-nums;">{count}</div>'
               if count is not None else "")
        color = icon_color or ("var(--accent)" if sel else "var(--label2)")
        return (f'<div style="position:relative; display:flex; align-items:center; gap:10px; height:{h}px; padding:0 12px; border-radius:4px; '
                f'flex-shrink:0;{bg}"{hov}>{bar}{svg(icon, 14, color)}<div style="font-size:13px;{" font-weight:600;" if sel else ""}">{label}</div>{cnt}</div>')

    def nav(self, sel):
        items = [self.nav_item(i, l, sel == l) for i, l in (("home", "Home"), ("person", "Reciters"), ("clock", "History"))]
        items.append('<div style="display:flex; align-items:center; padding:14px 12px 6px;"><div style="font-size:11px; font-weight:600; color:var(--label2);">'
                     'Library</div><div style="flex:1;"></div><div title="New Collection" style="width:20px; height:20px; border-radius:4px; display:flex; '
                     f'align-items:center; justify-content:center; color:var(--accent);" style-hover="background:var(--subtle);">{svg("plus", 11, sw=1.5)}</div></div>')
        items.append(self.nav_item("star_fill", "Favorites", sel == "Favorites", 14, icon_color="var(--accent)"))
        items.append('<div style="height:1px; margin:6px 10px; background:var(--hairline);"></div>')
        items += [self.nav_item("list", n, sel == n, c, h=34) for n, c in COLLECTIONS]
        items.append('<div style="flex:1;"></div>')
        items.append(self.nav_item("gear", "Settings", sel == "Settings"))
        return (f'<div style="width:240px; flex-shrink:0; padding:6px 8px 12px; display:flex; flex-direction:column; gap:2px; box-sizing:border-box;">'
                f'{"".join(items)}</div>')

    def frame(self, label, body, nav, title=None, back=None, crumb=None, search="Search reciters", queue=None, player="playing", extra="",
              search_bar=False):
        content = (f'<div style="flex:1; min-width:0; border-top-left-radius:8px; background:var(--layer); border-top:1px solid var(--hairline); '
                   f'border-left:1px solid var(--hairline); overflow:hidden; padding:24px 32px; display:flex; flex-direction:column; gap:18px;">{body}</div>')
        pane = (f'<div style="width:340px; flex-shrink:0; background:var(--layer); border-top:1px solid var(--hairline); border-left:1px solid var(--hairline); '
                f'overflow:hidden; display:flex; flex-direction:column;">{queue}</div>') if queue else ""
        return (f'<div data-screen-label="{label} — {self.suffix}" style="position:relative; width:1280px; height:800px; overflow:hidden; border-radius:8px; '
                f'background:var(--mica-wall); color:var(--label); display:flex; flex-direction:column;">'
                f'{self.titlebar(back, crumb, search, bool(queue))}<div style="flex:1; min-height:0; display:flex;">{self.nav(nav)}{content}{pane}</div>'
                f'{self.player(player)}</div>')

    def dialog(self, title, field_label, value, placeholder, primary, primary_on):
        field = (f'<div style="font-size:13px; color:{"inherit" if value else "var(--label2)"};">{value or placeholder}</div>'
                 + ('<div style="width:1px; height:15px; background:var(--label); margin-left:1px;"></div>' if value else ""))
        return (f'<div style="width:400px; border-radius:8px; overflow:hidden; background:var(--dialog); border:1px solid var(--hairline); flex-shrink:0; '
                f'box-shadow:0 32px 64px rgba(0,0,0,0.20), 0 2px 21px rgba(0,0,0,0.14);">'
                f'<div style="padding:24px; display:flex; flex-direction:column; gap:12px;"><div style="font-size:20px; font-weight:600;">{title}</div>'
                f'<div style="display:flex; flex-direction:column; gap:6px;"><div style="font-size:12px;">{field_label}</div>'
                f'<div style="height:32px; padding:0 10px; border-radius:4px; box-sizing:border-box; background:var(--ctrl); border:1px solid var(--hairline); '
                f'border-bottom:2px solid var(--accent); display:flex; align-items:center;">{field}</div></div></div>'
                f'<div style="padding:24px; background:var(--dialog-foot); border-top:1px solid var(--hairline); display:flex; gap:8px;">'
                f'<div style="flex:1; display:flex;">{self.btn(primary, kind="primary", disabled=not primary_on).replace("flex-shrink:0;", "flex:1;")}</div>'
                f'<div style="flex:1; display:flex;">{self.btn("Cancel").replace("flex-shrink:0;", "flex:1;")}</div></div></div>')

    def infobar(self, title, msg, action):
        return (f'<div style="display:flex; align-items:center; gap:10px; padding:10px 12px; border-radius:4px; background:var(--caution-bg); '
                f'border:1px solid var(--hairline); flex-shrink:0;">{svg("warn", 15, "var(--caution-fg)")}<div style="font-size:12.5px; font-weight:600;">{title}</div>'
                f'<div style="font-size:12.5px; flex:1;">{msg}</div>{self.btn(action, size="sm")}</div>')


# ---------------------------------------------------------------- GNOME (GTK 4 / libadwaita)

class Gnome(Platform):
    key, folder, short, suffix = "linux", "linux", "GNOME", "GNOME libadwaita"
    FONT = '"Adwaita Sans", "Inter", "Cantarell", system-ui, -apple-system, sans-serif'
    BODY_BG = "#DFE2E7"
    SHEET_BG = "var(--win-bg)"
    WIN_R, CARD_R, CTRL_R, HEART_R = 12, 12, 6, 999
    FW, FW_TITLE, FW_ROW = 700, 700, 600
    H1 = 20
    STATUS_ICON, STATUS_TITLE = 40, 17
    MENU_ITEM_H = 32
    MENU_SURFACE = ("padding:6px; border-radius:12px; background:var(--popover); border:1px solid var(--hairline); box-sizing:border-box; "
                    "box-shadow:0 1px 3px rgba(0,0,0,0.16), 0 6px 18px rgba(0,0,0,0.14);")
    MENU_SEP = '<div style="height:1px; margin:6px 0; background:var(--hairline);"></div>'
    PLAYER_SURFACE = "background:var(--player-bg);"
    PROPS = {k: v for k, v in Win.PROPS.items() if k != "mica"}
    LIGHT = {
        "--win-bg": "#FAFAFA",
        "--view-bg": "#FAFAFA",
        "--sidebar-bg": "#EBEBEB",
        "--header-bg": "#FFFFFF",
        "--card": "#FFFFFF",
        "--card-hi": "#F6F6F6",
        "--player-bg": "#FFFFFF",
        "--popover": "#FFFFFF",
        "--dialog": "#FFFFFF",
        "--ctrl": "rgba(0,0,0,0.06)",
        "--subtle": "rgba(0,0,0,0.05)",
        "--subtle-sel": "rgba(0,0,0,0.09)",
        "--label": "rgba(0,0,0,0.82)",
        "--label2": "rgba(0,0,0,0.55)",
        "--label3": "rgba(0,0,0,0.38)",
        "--hairline": "rgba(0,0,0,0.12)",
        "--stroke": "rgba(0,0,0,0.22)",
        "--seg": "rgba(0,0,0,0.10)",
        "--mushaf": "#FDFBF7",
        "--orn-s": "#FBF6EC",
        "--orn-b": "#B08A3E",
        "--orn-t": "#6B5220",
        "--danger": "#C01C28",
        "--thumb": "#FFFFFF",
    }
    DARK = {
        "--win-bg": "#222226",
        "--view-bg": "#1D1D20",
        "--sidebar-bg": "#2E2E32",
        "--header-bg": "#2A2A2E",
        "--card": "#303035",
        "--card-hi": "#38383E",
        "--player-bg": "#2A2A2E",
        "--popover": "#36363A",
        "--dialog": "#36363A",
        "--ctrl": "rgba(255,255,255,0.08)",
        "--subtle": "rgba(255,255,255,0.06)",
        "--subtle-sel": "rgba(255,255,255,0.11)",
        "--label": "#FFFFFF",
        "--label2": "rgba(255,255,255,0.62)",
        "--label3": "rgba(255,255,255,0.42)",
        "--hairline": "rgba(255,255,255,0.12)",
        "--stroke": "rgba(255,255,255,0.24)",
        "--seg": "rgba(255,255,255,0.12)",
        "--mushaf": "#17140F",
        "--orn-s": "#211B12",
        "--orn-b": "#C9A45C",
        "--orn-t": "#E2C88E",
        "--danger": "#FF938C",
        "--thumb": "#FFFFFF",
    }
    ROOT_ACCENT = {"--accent": "#1B7A5A", "--accent-fg": "#1B7A5A", "--on-accent": "#FFFFFF", "--accent-soft": "rgba(27,122,90,0.13)",
                   "--accent-wash": "rgba(27,122,90,0.07)"}

    def script(self):
        return ("""const ACCENTS = {
  System: { light: "#3584E4", dark: "#3584E4", darkFg: "#78AEED", onLight: "#FFFFFF", onDark: "#FFFFFF" },
  Green:  { light: "#1B7A5A", dark: "#3FBF8F", darkFg: "#3FBF8F", onLight: "#FFFFFF", onDark: "#062117" },
  Gold:   { light: "#97762B", dark: "#D8B463", darkFg: "#D8B463", onLight: "#FFFFFF", onDark: "#211705" },
};
""" + RGBA_JS + "\n" + TILES_JS + """
class Component extends DCLogic {
  themeVars() {
    const dark = (this.props.appearance ?? "Light") === "Dark";
    const font = this.props.readerFont ?? "Amiri Quran";
    const vars = dark ? {
""" + js_vars(self.DARK) + """
    } : {
""" + js_vars(self.LIGHT) + """
    };
    const pick = ACCENTS[this.props.accent ?? "Green"] ?? ACCENTS.System;
    const acc = dark ? pick.dark : pick.light;
    const fg = dark ? pick.darkFg : pick.light;
    vars["--accent"] = acc;
    vars["--accent-fg"] = fg;
    vars["--on-accent"] = dark ? pick.onDark : pick.onLight;
    vars["--accent-soft"] = RGBA(fg, dark ? 0.18 : 0.13);
    vars["--accent-wash"] = RGBA(fg, dark ? 0.10 : 0.07);
    vars["--quran"] = `'${font}', 'Amiri Quran', serif`;
    TILES.forEach((t, i) => {
      vars[`--t${i}-bg`] = dark ? t.dbg : t.bg;
      vars[`--t${i}-ink`] = dark ? t.dink : t.ink;
    });
    return vars;
  }
  renderVals() { return { theme: this.themeVars() }; }
}""")

    def btn(self, label, icon=None, kind="std", size="md", disabled=False):
        h = 34 if size == "md" else 30
        fs = 13 if size == "md" else 12
        ic = svg(icon, 12) if icon else ""
        op = " opacity:0.5;" if disabled else ""
        if kind == "primary":
            style = "background:var(--accent); color:var(--on-accent);"
        elif kind == "flat":
            style = "color:var(--accent-fg);"
        else:
            style = "background:var(--ctrl);"
        radius = 999 if kind != "flat" else 6
        return (f'<div style="height:{h}px; padding:0 {18 if size == "md" else 14}px; border-radius:{radius}px; box-sizing:border-box; {style} font-size:{fs}px; '
                f'font-weight:600; display:flex; align-items:center; justify-content:center; gap:7px; white-space:nowrap; flex-shrink:0;{op}">{ic}{label}</div>')

    def icon_btn(self, icon, title, on=False, std=False, color=None):
        style = "background:var(--ctrl);" if std else ("background:var(--subtle-sel);" if on else "")
        r = 999 if std else 6
        return (f'<div title="{title}" style="width:{34 if std else 32}px; height:{34 if std else 32}px; border-radius:{r}px; {style} display:flex; '
                f'align-items:center; justify-content:center; flex-shrink:0;" style-hover="background:var(--subtle);">{svg(icon, 14, color or "currentColor")}</div>')

    def chip(self, label, on=False, icon=None):
        ic = svg(icon, 10, sw=1.2) if icon else ""
        style = "background:var(--accent); color:var(--on-accent); font-weight:600;" if on else "background:var(--ctrl);"
        return (f'<div style="height:28px; padding:0 14px; border-radius:999px; {style} font-size:12px; display:flex; align-items:center; gap:6px; '
                f'box-sizing:border-box;">{ic}{label}</div>')

    def ayah_pill(self, text):
        return (f'<div title="Current āyah" style="padding:4px 10px; border-radius:999px; background:var(--accent-soft); color:var(--accent-fg); '
                f'font-size:10.5px; font-weight:600; white-space:nowrap;">{text}</div>')

    def tick(self, t):
        return f'<div style="position:absolute; left:{t}%; top:11px; width:1.5px; height:5px; background:var(--label3);"></div>'

    def thumb(self, frac):
        return (f'<div style="position:absolute; left:{frac}%; margin-left:-7px; width:14px; height:14px; border-radius:50%; background:var(--thumb); '
                'border:1px solid var(--hairline); box-sizing:border-box; box-shadow:0 1px 2px rgba(0,0,0,0.2);"></div>')

    def col_header(self, cells):
        return ""  # libadwaita boxed lists have no column header

    def play_cell(self, state="play"):
        on = state == "pause"
        style = "background:var(--accent-soft); color:var(--accent-fg);" if on else f"color:var(--label{3 if state == 'off' else 2});"
        title = {"pause": "Pause", "off": "Unavailable"}.get(state, "Play")
        return (f'<div title="{title}" style="width:28px; height:28px; border-radius:999px; {style} display:flex; align-items:center; '
                f'justify-content:center; flex-shrink:0;">{svg("play" if state == "off" else state, 10)}</div>')

    def sidebar(self, sel):
        def item(icon, label, count=None, h=36, icon_color=None):
            on = sel == label
            cnt = (f'<div style="flex:1;"></div><div style="font-size:11px; color:var(--label2); font-variant-numeric:tabular-nums;">{count}</div>'
                   if count is not None else "")
            return (f'<div style="display:flex; align-items:center; gap:10px; height:{h}px; padding:0 12px; border-radius:6px; flex-shrink:0;'
                    f'{" background:var(--subtle-sel); font-weight:600;" if on else ""}"{"" if on else " style-hover=" + chr(34) + "background:var(--subtle);" + chr(34)}>'
                    f'{svg(icon, 14, icon_color or "currentColor", 1.45 if on else 1.35)}<div style="font-size:13px;">{label}</div>{cnt}</div>')
        rows = [item("home", "Home"), item("person", "Reciters"), item("clock", "History"),
                '<div style="display:flex; align-items:center; padding:14px 12px 6px;"><div style="font-size:11px; font-weight:700; color:var(--label2);">Library</div>'
                '<div style="flex:1;"></div><div title="New Collection" style="width:22px; height:22px; border-radius:6px; display:flex; align-items:center; '
                f'justify-content:center;" style-hover="background:var(--subtle);">{svg("plus", 11, sw=1.5)}</div></div>',
                item("star_fill", "Favorites", 14, icon_color="var(--accent-fg)"),
                '<div style="height:1px; margin:6px 10px; background:var(--hairline);"></div>']
        rows += [item("list", n, c, h=34) for n, c in COLLECTIONS]
        return (f'<div style="width:240px; flex-shrink:0; background:var(--sidebar-bg); border-right:1px solid var(--hairline); display:flex; flex-direction:column;">'
                f'<div style="height:46px; padding:0 8px 0 14px; display:flex; align-items:center; justify-content:space-between; flex-shrink:0;">'
                f'<div style="font-size:14px; font-weight:700;">Tilawa</div>'
                f'<div title="Main Menu (F10) · Preferences (Ctrl+,)" style="width:32px; height:32px; border-radius:6px; display:flex; align-items:center; '
                f'justify-content:center;" style-hover="background:var(--subtle);">{svg("menu", 15)}</div></div>'
                f'<div style="padding:4px 8px; display:flex; flex-direction:column; gap:2px; flex:1;">{"".join(rows)}</div></div>')

    def headerbar(self, title, back, search_on, queue, extra):
        left = (f'<div title="Back to {back} (Alt+Left)" style="width:32px; height:32px; border-radius:6px; display:flex; align-items:center; justify-content:center;" '
                f'style-hover="background:var(--subtle);">{svg("chev_left", 16, sw=1.8)}</div>') if back else ""
        close = ('<div title="Close" style="width:24px; height:24px; border-radius:999px; background:var(--ctrl); display:flex; align-items:center; '
                 f'justify-content:center; margin-left:6px;">{svg("close", 10, sw=1.6)}</div>')
        return (f'<div style="height:46px; flex-shrink:0; box-sizing:border-box; background:var(--header-bg); border-bottom:1px solid var(--hairline); padding:0 8px; '
                f'display:flex; align-items:center; gap:4px;"><div style="width:180px; display:flex; align-items:center; gap:4px;">{left}</div>'
                f'<div style="flex:1; text-align:center; font-size:14px; font-weight:700; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{title}</div>'
                f'<div style="width:180px; display:flex; align-items:center; justify-content:flex-end; gap:4px;">{extra}'
                f'{self.icon_btn("search", "Search (Ctrl+F)", on=search_on)}{self.icon_btn("queue", "Hide Queue" if queue else "Show Queue", on=queue)}'
                f'{close}</div></div>')

    def frame(self, label, body, nav, title=None, back=None, crumb=None, search="Search reciters", queue=None, player="playing", extra="",
              search_bar=False):
        bar = (f'<div style="padding:10px 32px; background:var(--header-bg); border-bottom:1px solid var(--hairline); display:flex; justify-content:center; '
               f'flex-shrink:0;"><div style="width:420px; height:32px; padding:0 12px; border-radius:8px; background:var(--ctrl); display:flex; align-items:center; '
               f'gap:8px; box-sizing:border-box;">{svg("search", 13, "var(--label2)", 1.4)}<div style="font-size:12.5px; color:var(--label2);">{search}…</div></div></div>'
               ) if search_bar else ""
        pane = (f'<div style="width:320px; flex-shrink:0; background:var(--sidebar-bg); border-left:1px solid var(--hairline); overflow:hidden; display:flex; '
                f'flex-direction:column;">{queue}</div>') if queue else ""
        main = (f'<div style="flex:1; min-width:0; background:var(--view-bg); display:flex; flex-direction:column;">'
                f'{self.headerbar(title or nav, back, search_bar, bool(queue), extra)}{bar}<div style="flex:1; min-height:0; display:flex;">'
                f'<div style="flex:1; min-width:0; overflow:hidden; padding:22px 32px; display:flex; flex-direction:column; gap:18px;">{body}</div>{pane}</div></div>')
        return (f'<div data-screen-label="{label} — {self.suffix}" style="position:relative; width:1280px; height:800px; overflow:hidden; border-radius:12px; '
                f'background:var(--win-bg); color:var(--label); border:1px solid var(--hairline); box-sizing:border-box; display:flex; flex-direction:column;">'
                f'<div style="flex:1; min-height:0; display:flex;">{self.sidebar(nav)}{main}</div>{self.player(player)}</div>')

    def dialog(self, title, field_label, value, placeholder, primary, primary_on):
        field = (f'<div style="font-size:13px; color:{"inherit" if value else "var(--label2)"};">{value or placeholder}</div>'
                 + ('<div style="width:1px; height:15px; background:var(--label); margin-left:1px;"></div>' if value else ""))
        op = "" if primary_on else " opacity:0.5;"
        return (f'<div style="width:360px; border-radius:14px; background:var(--dialog); flex-shrink:0; padding:24px 24px 18px; box-sizing:border-box; '
                f'display:flex; flex-direction:column; align-items:center; gap:14px; box-shadow:0 2px 6px rgba(0,0,0,0.12), 0 12px 32px rgba(0,0,0,0.22);">'
                f'<div style="font-size:17px; font-weight:800;">{title}</div>'
                f'<div title="{field_label}" style="width:100%; height:36px; padding:0 12px; border-radius:6px; box-sizing:border-box; background:var(--ctrl); '
                f'box-shadow:0 0 0 2px var(--accent-soft); display:flex; align-items:center;">{field}</div>'
                f'<div style="display:flex; gap:12px; width:100%; padding-top:6px;">'
                f'<div style="flex:1; height:34px; border-radius:999px; background:var(--ctrl); display:flex; align-items:center; justify-content:center; '
                f'font-size:13px; font-weight:600;">Cancel</div>'
                f'<div style="flex:1; height:34px; border-radius:999px; background:var(--accent); color:var(--on-accent); display:flex; align-items:center; '
                f'justify-content:center; font-size:13px; font-weight:600;{op}">{primary}</div></div></div>')

    def infobar(self, title, msg, action):
        return (f'<div style="display:flex; align-items:center; justify-content:center; gap:12px; padding:8px 12px; background:var(--accent-soft); '
                f'border-radius:8px; flex-shrink:0;"><div style="font-size:12.5px;"><b>{title}</b> — {msg}</div>{self.btn(action, size="sm")}</div>')


# ---------------------------------------------------------------- shared screen parts

def edition_body(P, rows=10):
    hero = (f'<div style="display:flex; align-items:flex-end; gap:20px; flex-shrink:0;">{P.ornament_tile("م")}'
            f'<div style="display:flex; flex-direction:column; gap:8px; padding-bottom:4px; min-width:0;">{P.kicker("Recording edition")}'
            f'<div style="display:flex; align-items:baseline; gap:12px;"><div style="font-size:28px; font-weight:{P.FW_TITLE}; letter-spacing:-0.02em;">Murattal</div>'
            f'{P.arabic("مرتل", 22)}</div><div style="font-size:12.5px; color:var(--label2);">Mishary Rashid Alafasy · Ḥafṣ ʿan ʿĀṣim · 114 surahs · 6,236 āyāt</div>'
            f'<div style="display:flex; align-items:center; gap:8px; padding-top:4px;">{P.btn("Play All", "play", "primary")}{P.btn("Shuffle", "shuffle")}'
            f'{P.ayah_pill("Āyah timing verified")}</div></div></div>')
    header = P.col_header([("", "width:12px"), ("", "width:26px"), ("Surah", "width:260px"), ("Āyāt", "flex:1"), ("Time", "width:58px; text-align:right"),
                           ("", "width:28px")])
    out = []
    for i, (num, en, ar, ayat, time) in enumerate(EDITION[:rows]):
        active = i == 0
        fav = i < 2
        if P.is_win:
            cells = (P.heart_cell(fav) + P.play_cell("pause" if active else "play") + P.title_cell(en, ar, active=active, width=260)
                     + f'<div style="flex:1; font-size:12px; color:var(--label2);">{ayat} āyāt</div>')
        else:
            cells = P.heart_cell(fav) + P.play_cell("pause" if active else "play") + P.title_cell(en, ar, f"{ayat} āyāt", active=active)
        cells += (P.eq() if active else "") + P.col(time, 58) + P.more_cell()
        out.append(P.row(cells, active=active, last=i == rows - 1, two=not P.is_win))
    return hero + P.list_card(out, header)


def queue_pane(P):
    pad = "16px 16px 8px" if P.is_win else "14px 14px 6px"
    now = P.row(P.number_tile("١", 36) + P.title_cell("Al-Fatihah", "الفاتحة", ALAFASY, active=True) + P.eq() + P.col("0:51", 40), active=True, two=True)
    rows = []
    for i, (num, en, ar, ayat, time) in enumerate(EDITION[1:9]):
        rows.append(P.row(P.grip_cell() + P.number_tile(num, 28) + P.title_cell(en, ar, ALAFASY) + P.col(time, 52) + P.more_cell(), two=True))
    label = lambda t, trailing="": (f'<div style="display:flex; align-items:center; padding:{pad};"><div style="font-size:13px; font-weight:{P.FW_TITLE};">{t}</div>'
                                    f'<div style="flex:1;"></div>{trailing}</div>')
    return (label("Now Playing") + f'<div style="margin:0 8px; border-radius:{P.CARD_R}px; overflow:hidden;">{now}</div>'
            + label("Up Next <span style=\"font-weight:400; color:var(--label2); font-size:12px; margin-left:6px;\">9</span>", P.btn("Clear", kind="flat", size="sm"))
            + f'<div style="display:flex; flex-direction:column; margin:0 8px;">{"".join(rows)}</div>')


def collection_hero(P, tile, kicker, title, meta, actions):
    return (f'<div style="display:flex; align-items:flex-end; gap:20px; flex-shrink:0;">{tile}'
            f'<div style="display:flex; flex-direction:column; gap:8px; padding-bottom:2px;">{P.kicker(kicker)}'
            f'<div style="font-size:28px; font-weight:{P.FW_TITLE}; letter-spacing:-0.02em;">{title}</div>'
            f'<div style="font-size:12.5px; color:var(--label2);">{meta}</div>'
            f'<div style="display:flex; align-items:center; gap:8px; padding-top:4px;">{actions}</div></div></div>')


# ---------------------------------------------------------------- screens

def s_home(P):
    body = P.heading("Featured reciters", "10") + P.grid(P.reciter_card(r, "fav" if r.fav else None) for r in RECITERS)
    return P.frame("Home", body, "Home", title="Home")


def s_reciters(P):
    row1 = P.chip("All riwayat", True) + "".join(P.chip(x) for x in ("Ḥafṣ", "Warsh", "Qālūn", "Al-Dūrī"))
    row2 = (P.chip("All recordings", True) + "".join(P.chip(x) for x in ("Murattal", "Mujawwad", "Muʿallim"))
            + '<div style="width:1px; height:18px; margin:0 4px; background:var(--hairline);"></div>' + P.chip("Verse Sync", icon="sync")
            + '<div title="Clear filters" style="padding:0 8px; font-size:12px; color:var(--label2);">Clear</div>')
    chips = (f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;"><div style="display:flex; flex-wrap:wrap; gap:6px; align-items:center;">{row1}</div>'
             f'<div style="display:flex; flex-wrap:wrap; gap:6px; align-items:center;">{row2}</div></div>')
    body = P.heading("All reciters", "244 of 244") + chips + P.grid(P.reciter_card(r, "fav" if r.fav else None) for r in RECITERS[:8])
    return P.frame("Reciters", body, "Reciters", search_bar=True)


def s_reciter_detail(P):
    hero = (f'<div style="display:flex; align-items:flex-end; gap:24px; flex-shrink:0;">{P.letter_tile("ع", 5, 168, 76)}'
            f'<div style="display:flex; flex-direction:column; gap:6px; padding-bottom:2px;">{P.kicker("Reciter")}'
            f'<div style="font-size:28px; font-weight:{P.FW_TITLE}; letter-spacing:-0.02em;">Abdul Basit Abdul Samad</div>{P.arabic("عبد الباسط عبد الصمد", 20)}'
            f'<div style="font-size:12.5px; color:var(--label2);">3 recording editions · 2 riwayat · Verse Sync on 1 edition</div>'
            f'<div style="display:flex; align-items:center; gap:8px; padding-top:6px;">{P.btn("Play Al-Fatihah", "play", "primary")}'
            f'{P.icon_btn("heart_fill", "Remove from Favorites", std=True, color=P.acc())}</div></div></div>')

    def style_row(en, ar, featured, desc, badge, last):
        feat = P.tag("Featured", "featured") if featured else ""
        cells = (f'<div style="flex:1; min-width:0; display:flex; flex-direction:column; gap:2px; line-height:1.3;">'
                 f'<div style="display:flex; align-items:baseline; gap:8px;"><span style="font-size:14px; font-weight:{P.FW_TITLE};">{en}</span>'
                 f'{P.arabic(ar, 15)}{feat}</div><div style="font-size:12px; color:var(--label2);">{desc}</div></div>'
                 f'{P.badge(badge)}{svg("chev_right", 14, "var(--label3)")}')
        return P.row(cells, last=last, two=True).replace("height:52px", "height:60px").replace("height:58px", "height:64px")

    groups = [
        ("Ḥafṣ ʿan ʿĀṣim", "2 styles", [("Murattal", "مرتل", False, "114 surahs · Verse Sync verified for this recording", "sync"),
                                         ("Mujawwad", "مجود", True, "37 surahs · continuous audio, no timing map", "full")]),
        ("Warsh ʿan Nāfiʿ", "1 style", [("Murattal", "مرتل", False, "114 surahs · continuous audio, no timing map", "full")]),
    ]
    body = hero
    for name, count, styles in groups:
        rows = [style_row(*s, last=i == len(styles) - 1) for i, s in enumerate(styles)]
        body += f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{P.section(name, count)}{P.list_card(rows)}</div>'
    return P.frame("Reciter detail", body, "Reciters", title="Abdul Basit Abdul Samad", back="Reciters", crumb="Abdul Basit Abdul Samad")


def s_edition(P):
    return P.frame("Recording edition", edition_body(P), "Reciters", title="Murattal · Ḥafṣ", back="Alafasy", crumb="Murattal · Ḥafṣ", search="Find surah")


def s_queue(P):
    return P.frame("Queue panel", edition_body(P, 8), "Reciters", title="Murattal · Ḥafṣ", back="Alafasy", crumb="Murattal · Ḥafṣ", search="Find surah",
                   queue=queue_pane(P))


def s_history(P):
    resume = (f'<div style="display:flex; align-items:center; gap:18px; padding:16px 18px;">{P.number_tile("١", 72)}'
              f'<div style="flex:1; min-width:0; display:flex; flex-direction:column; gap:4px;">{P.kicker("Continue listening")}'
              f'<div style="display:flex; align-items:baseline; gap:10px;"><span style="font-size:17px; font-weight:{P.FW_TITLE};">Al-Fatihah</span>'
              f'{P.arabic("الفاتحة", 17)}{P.tag("Sync")}</div>'
              f'<div style="font-size:12.5px; color:var(--label2);">Mishary Rashid Alafasy · Murattal · Ḥafṣ</div>'
              f'<div style="font-size:12px; font-weight:600; color:{P.acc()};">Āyah 4 of 7 · 0:29 left</div></div>{P.btn("Pause", "pause", "primary")}</div>')
    body = P.heading("History", "41 sessions", P.btn("Clear History")) + P.card(resume)
    for day, items in HISTORY:
        rows = []
        for i, (en, ar, sub, riw, heard, when) in enumerate(items):
            cells = (P.play_cell() + P.title_cell(en, ar, sub) + P.tag(riw, "neutral") + P.col(f"{heard} heard", 78) + P.col(when, 62)
                     + P.remove_cell("Remove from History") + P.more_cell())
            rows.append(P.row(cells, last=i == len(items) - 1, two=True))
        body += f'<div style="display:flex; flex-direction:column; gap:6px; flex-shrink:0;">{P.group_label(day)}{P.list_card(rows)}</div>'
    return P.frame("History", body, "History", search="Search history")


def s_favorites(P):
    tile = (f'<div style="width:120px; height:120px; border-radius:{P.CARD_R}px; flex-shrink:0; background:var(--accent-soft); display:flex; align-items:center; '
            f'justify-content:center;">{svg("star_fill", 48, P.acc())}</div>')
    hero = collection_hero(P, tile, "Pinned collection", "Favorites", "12 recitations · 6 reciters",
                           P.btn("Play All", "play", "primary") + P.btn("Shuffle", "shuffle"))
    fav_reciters = [r for r in RECITERS if r.fav]
    cards = "".join(
        P.card(f'<div style="display:flex; align-items:center; gap:12px; padding:12px 14px;">{P.letter_tile(r.letter, r.tile, 48, radius=P.CTRL_R + 4)}'
               f'<div style="flex:1; min-width:0; line-height:1.3;"><div style="font-size:13.5px; font-weight:{P.FW_TITLE};">{r.en}</div>{P.arabic(r.ar, 13)}'
               f'<div style="font-size:11px; color:var(--label2);">{r.styles}</div></div>{P.icon_btn("heart_fill", "Remove from Favorites", color=P.acc())}</div>')
        for r in fav_reciters)
    header = P.col_header([("", "width:12px"), ("", "width:26px"), ("Surah", "flex:1"), ("Added", "width:84px"), ("Time", "width:58px; text-align:right"),
                           ("", "width:28px")])
    rows = [P.row(P.heart_cell(True) + P.play_cell() + P.title_cell(en, ar, sub) + P.col(added, 84, align="left") + P.col(time, 58) + P.more_cell(),
                  last=i == len(FAVORITES) - 1, two=True) for i, (en, ar, sub, added, time) in enumerate(FAVORITES)]
    body = (hero + f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{P.section("Reciters", "2")}'
            f'<div style="display:grid; grid-template-columns:repeat(2, minmax(0,1fr)); gap:12px;">{cards}</div></div>'
            f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{P.section("Recitations", "12")}{P.list_card(rows, header)}</div>')
    return P.frame("Favorites", body, "Favorites", search="Search favorites")


def s_collection(P):
    more = P.icon_btn("more_h" if P.is_win else "more_v", "Collection actions", std=P.is_win)
    actions = P.btn("Play All", "play", "primary") + P.btn("Shuffle", "shuffle") + (more if P.is_win else "")
    hero = collection_hero(P, P.ornament_tile("ﷲ", 120, 44), "Collection", "Night recitation", "8 recitations · 5 reciters · updated 2 days ago", actions)
    header = P.col_header([("", "width:12px"), ("", "width:26px"), ("Surah", "flex:1"), ("Time", "width:58px; text-align:right"), ("", "width:28px")])
    rows = []
    for i, (en, ar, sub, time) in enumerate(NIGHT):
        gone = time is None
        cells = (P.grip_cell() + P.play_cell("off" if gone else "play") + P.title_cell(en, ar, ("Unavailable · " if gone else "") + sub, dim=gone)
                 + P.col(time or "—", 58) + P.more_cell())
        rows.append(P.row(cells, last=i == len(NIGHT) - 1, two=True))
    body = hero + P.list_card(rows, header)
    extra = "" if P.is_win else P.icon_btn("more_v", "Collection actions")
    return P.frame("Collection — Night recitation", body, "Night recitation", title="Night recitation", search="Filter in collection", extra=extra)


SWATCHES = {"windows": ("#0067C0", "#1B7A5A", "#97762B"), "linux": ("#3584E4", "#1B7A5A", "#97762B")}


def swatches(P):
    out = []
    for name, color in zip(("System", "Green", "Gold"), SWATCHES[P.key]):
        on = name == "Green"
        ring = f"outline:2px solid {color}; outline-offset:2px;" if on else ""
        check = svg("check", 12, "#FFFFFF", 1.8) if on else ""
        out.append(f'<div title="{name}" style="display:flex; flex-direction:column; align-items:center; gap:6px;"><div style="width:28px; height:28px; '
                   f'border-radius:999px; background:{color}; {ring} display:flex; align-items:center; justify-content:center;">{check}</div>'
                   f'<div style="font-size:11.5px; color:var(--label2);">{name}</div></div>')
    return f'<div role="radiogroup" style="display:flex; gap:18px;">{"".join(out)}</div>'


def s_settings(P):
    if P.is_win:
        def setting(icon, title, desc, control):
            return P.card(f'<div style="display:flex; align-items:center; gap:16px; padding:14px 18px; min-height:68px; box-sizing:border-box;">'
                          f'{svg(icon, 18, "var(--label)")}<div style="flex:1;"><div style="font-size:13.5px;">{title}</div>'
                          f'<div style="font-size:12px; color:var(--label2);">{desc}</div></div>{control}</div>')
        combo = ('<div title="App theme" style="width:180px; height:32px; padding:0 10px 0 12px; border-radius:4px; box-sizing:border-box; background:var(--ctrl); '
                 'border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke); display:flex; align-items:center; font-size:13px;">'
                 f'<div style="flex:1;">System</div>{svg("chev_down", 12, "var(--label2)")}</div>')
        body = (P.heading("Settings") + '<div style="font-size:14px; font-weight:600; flex-shrink:0;">Appearance</div>'
                + '<div style="display:flex; flex-direction:column; gap:4px; flex-shrink:0;">'
                + setting("theme", "App theme", "System follows your Windows setting. Light and Dark apply at once.", combo)
                + setting("palette", "Accent color", "Buttons, the selected item and the player. System uses your Windows accent.", swatches(P))
                + "</div>")
        return "Settings-General", "Settings — General", 1280, 800, P.frame("Settings — General", body, "Settings", search="Search reciters")

    seg = "".join(f'<div style="padding:0 14px; height:30px; display:flex; align-items:center; font-size:12.5px; font-weight:600;'
                  f'{" background:var(--subtle-sel);" if n == "System" else ""}{" border-left:1px solid var(--hairline);" if n != "System" else ""}">{n}</div>'
                  for n in ("System", "Light", "Dark"))

    def prow(title, sub, control, last=False):
        return (f'<div style="display:flex; align-items:center; gap:16px; min-height:64px; padding:10px 16px; box-sizing:border-box;'
                f'{"" if last else " border-bottom:1px solid var(--hairline);"}"><div style="flex:1;"><div style="font-size:13.5px;">{title}</div>'
                f'<div style="font-size:12px; color:var(--label2);">{sub}</div></div>{control}</div>')
    inner = (f'<div style="height:46px; display:flex; align-items:center; padding:0 10px; border-bottom:1px solid var(--hairline);"><div style="width:30px;"></div>'
             f'<div style="flex:1; text-align:center; font-size:14px; font-weight:700;">Preferences</div><div title="Close" style="width:24px; height:24px; '
             f'border-radius:999px; background:var(--ctrl); display:flex; align-items:center; justify-content:center;">{svg("close", 10, sw=1.6)}</div></div>'
             f'<div style="padding:26px 40px; display:flex; flex-direction:column; gap:10px;"><div style="font-size:14px; font-weight:700;">Appearance</div>'
             + P.list_card([prow("Style", "System follows your GNOME setting",
                                 f'<div role="radiogroup" style="display:flex; border-radius:8px; overflow:hidden; background:var(--ctrl);">{seg}</div>'),
                            prow("Accent Color", "System uses your GNOME accent", swatches(P), last=True)])
             + '<div style="font-size:12px; color:var(--label2); padding:2px;">Both apply at once and are kept across launches.</div></div>')
    dialog = (f'<div data-screen-label="Settings — General — {P.suffix}" style="width:640px; height:420px; overflow:hidden; border-radius:12px; background:var(--win-bg); '
              f'color:var(--label); border:1px solid var(--hairline); box-sizing:border-box; display:flex; flex-direction:column;">{inner}</div>')
    return "Settings-General", "Preferences — General", 640, 420, dialog


def s_menus(P):
    more = "⋯" if P.is_win else "⋮"

    def block(title, desc, inner):
        return (f'<div style="display:flex; flex-direction:column; gap:10px;"><div><div style="font-size:13px; font-weight:{P.FW_TITLE};">{title}</div>'
                f'<div style="font-size:11.5px; color:var(--label2); max-width:300px; line-height:1.4;">{desc}</div></div>{inner}</div>')
    if P.is_win:
        surah = (f'<div style="display:flex; align-items:flex-start;">{P.menu(SURAH_MENU, 240, hot="Add to Collection")}'
                 f'<div style="margin-top:198px; margin-left:-6px;">{P.menu(SUBMENU, 200)}</div></div>')
        sub_note = "MenuFlyoutSubItem opens beside the item."
    else:
        sub_head = (f'<div style="display:flex; align-items:center; gap:6px; height:32px; padding:0 8px; font-size:13px; font-weight:700;">'
                    f'{svg("chev_left", 12, sw=1.8)}<div style="flex:1; text-align:center; padding-right:18px;">Add to Collection</div></div>')
        submenu = P.menu(SUBMENU, 220).replace(P.MENU_SURFACE + '">', P.MENU_SURFACE + '">' + sub_head + P.MENU_SEP, 1)
        surah = f'<div style="display:flex; align-items:flex-start; gap:20px;">{P.menu(SURAH_MENU, 240, hot="Add to Collection")}{submenu}</div>'
        sub_note = "Gtk.PopoverMenu slides the submenu in place, with a back row."
    top = (f'<div style="display:flex; gap:48px; align-items:flex-start;">'
           + block(f"Surah row {more}", f"Edition, History, Favorites and collection rows, and the row’s right-click menu. History rows add Remove from History; "
                   f"rows in your own collections add Remove from Collection. {sub_note}", surah)
           + block(f"Queue row {more}", "Up Next in the queue panel. Drag the grip to reorder.", P.menu(QUEUE_MENU, 220))
           + block(f"Collection {more}", "A user collection’s actions." + (" Beside Shuffle." if P.is_win else " Headerbar menu button."),
                   P.menu(COLLECTION_MENU, 180))
           + "</div>")
    order = "Primary left, Cancel right (ContentDialog)." if P.is_win else "Cancel left, suggested response right (Adw.AlertDialog)."
    dialogs = (f'<div style="display:flex; gap:40px; align-items:flex-start; margin-top:36px;">'
               + block("New Collection…", f"From the sidebar + or the Add to Collection submenu. Create stays disabled until a name is typed. {order}",
                       P.dialog("New Collection", "Name", "", "Collection name", "Create", False))
               + block("Rename…", "Opens with the current name selected.", P.dialog("Rename Collection", "Name", "Night recitation", "", "Rename", True))
               + "</div>")
    return "Overflow-menus", f"Overflow menus ({more}) and collection dialogs", 1280, 820, P.sheet(f"Overflow menus — {P.suffix}", 1280, 820, top + dialogs)


def s_card_states(P):
    r = RECITERS[0]
    menu = P.menu([("Add to Favorites", "")], 190, hot="Add to Favorites")

    def col(title, desc, card, overlay=""):
        return (f'<div style="width:230px; display:flex; flex-direction:column; gap:10px;"><div style="height:44px;"><div style="font-size:13px; '
                f'font-weight:{P.FW_TITLE};">{title}</div><div style="font-size:11.5px; color:var(--label2); line-height:1.4;">{desc}</div></div>'
                f'<div style="position:relative;">{card}{overlay}</div></div>')
    cols = (col("At rest", "No heart: the grid stays calm.", P.reciter_card(r))
            + col("Hover", "A heart button appears on the artwork.", P.reciter_card(r, "hover", hover=True))
            + col("In Favorites", "The filled heart stays, so favorites read at a glance.", P.reciter_card(r, "fav"))
            + col("Right-click", "Add to Favorites, or Remove from Favorites once added." + (" MenuFlyout." if P.is_win else " Gtk.PopoverMenu."),
                  P.reciter_card(r), f'<div style="position:absolute; left:96px; top:118px;">{menu}</div>'))
    inner = f'<div style="display:flex; gap:28px; align-items:flex-start;">{cols}</div>'
    return "Reciter-card-Favorite", "Reciter card — favorite states", 1100, 440, P.sheet(f"Reciter card — {P.suffix}", 1100, 440, inner)


def s_states(P):
    def panel(title, inner, pad="0"):
        return (f'<div style="display:flex; flex-direction:column; gap:8px; min-width:0;"><div style="font-size:12px; font-weight:{P.FW_TITLE}; '
                f'color:var(--label2);">{title}</div>{P.card(inner, f"height:200px; overflow:hidden; padding:{pad}; box-sizing:border-box;")}</div>')
    more = "⋯" if P.is_win else "⋮"
    hist_rows = [P.row(P.play_cell() + P.title_cell(en, ar, sub) + P.col(f"{heard} heard", 72), two=True, last=i == 1)
                 for i, (en, ar, sub, riw, heard, when) in enumerate(HISTORY[0][1])]
    offline = (P.infobar("You’re offline.", "History and collections stay available.", "Retry")
               + f'<div style="margin-top:10px; border-radius:{P.CARD_R}px; border:1px solid var(--hairline); overflow:hidden;">{"".join(hist_rows)}</div>')
    gone = P.row(P.grip_cell() + P.play_cell("off") + P.title_cell("An-Naba", "النبأ", "Unavailable · Yasser Al-Dosari", dim=True)
                 + P.col("—", 40) + P.more_cell(), two=True, last=True)
    gone_session = P.row(P.play_cell("off") + P.title_cell("Yusuf", "يوسف", "Saud Ash-Shuraym · Murattal", dim=True) + P.tag("Unavailable", "neutral")
                         + P.col("74% heard", 70) + P.remove_cell("Remove from History"), two=True, last=True)
    skeleton = "".join(
        f'<div style="display:flex; align-items:center; gap:12px; height:44px; padding:0 16px;"><div style="width:28px; height:28px; border-radius:999px; '
        f'background:var(--seg);"></div><div style="flex:1; display:flex; flex-direction:column; gap:6px;"><div style="width:{w}%; height:9px; border-radius:4px; '
        f'background:var(--seg);"></div><div style="width:{w // 2}%; height:7px; border-radius:4px; background:var(--seg);"></div></div></div>'
        for w in (52, 38, 46, 30))
    grid = "".join([
        panel("Empty — History", P.status("clock", "No listening history", "Surahs you play appear here, newest first, grouped by day.")),
        panel("No results — Reciters", P.status("search", "No reciters match", "Nothing matches “Qālūn” with Mujawwad. Try another name or clear the filters.",
                                                "Clear Filters")),
        panel("Offline — History", offline, "12px"),
        panel("Empty — Favorites", P.status("heart", "No favorites yet", "Use the heart on a recitation or a reciter to keep it here.")),
        panel("Empty — Collection", P.status("list", "This collection is empty", f"Add a recitation from any surah’s {more} menu with Add to Collection.")),
        panel("Empty — Up Next", P.status("queue", "Nothing up next", f"Choose Play Next or Add to Queue from any surah’s {more} menu.")),
        panel("Unavailable — collection item", f'<div style="padding:12px 0;">{gone}</div><div style="padding:0 16px; font-size:11.5px; color:var(--label2); '
              'line-height:1.45;">The recording left the catalog. The item keeps its saved names and its place, dimmed; Play is disabled and Remove from Collection stays.</div>'),
        panel("Unavailable — history session", f'<div style="padding:12px 0;">{gone_session}</div><div style="padding:0 16px; font-size:11.5px; '
              'color:var(--label2); line-height:1.45;">Unavailable replaces the riwayah; Resume is disabled and the row can still be removed. An edition never lists a surah it lacks.</div>'),
        panel("Loading — any list", f'<div style="padding:8px 0;">{skeleton}</div>'),
    ])
    inner = f'<div style="display:grid; grid-template-columns:repeat(3, minmax(0,1fr)); gap:22px 24px;">{grid}</div>'
    return "Required-states", "Required states", 1280, 800, P.sheet(f"Required states — {P.suffix}", 1280, 800, inner)


def s_player_states(P):
    states = [("playing", "Playing — timed recording: one mark per āyah boundary and the āyah position"),
              ("paused", "Paused — same position, Play shown"),
              ("buffering", "Preparing or buffering — reported by the engine, never by the button press"),
              ("untimed", "Untimed recording, or more than 120 āyāt — plain scrubber, no āyah position"),
              ("failed", "Failed — plain-language reason and Retry; the position is kept"),
              ("idle", "No recording loaded — transport disabled until the queue has a surah")]
    rows = "".join(
        f'<div style="display:flex; flex-direction:column; gap:6px;"><div style="font-size:12px; font-weight:{P.FW_TITLE}; color:var(--label2);">{label}</div>'
        f'<div style="border-radius:{P.CARD_R}px; overflow:hidden; border:1px solid var(--hairline); background:var(--{"mica-wall" if P.is_win else "win-bg"});">'
        f'{P.player(state).replace("border-top:1px solid var(--hairline); ", "")}</div></div>'
        for state, label in states)
    inner = f'<div style="display:flex; flex-direction:column; gap:16px;">{rows}</div>'
    return "Player-bar-states", "Player bar states", 1280, 800, P.sheet(f"Player bar states — {P.suffix}", 1280, 800, inner)


FRAME_SCREENS = [  # (file, board title, fn)
    ("Home", "Home", s_home),
    ("Reciters", "Reciters", s_reciters),
    ("Reciter-detail", "Reciter detail", s_reciter_detail),
    ("Recording-edition", "Recording edition", s_edition),
    ("Queue", "Queue panel", s_queue),
    ("Recently-played", "History", s_history),
    ("Favorites", "Favorites", s_favorites),
    ("Collection-Night-recitation", "Collection — Night recitation", s_collection),
]
SHEET_SCREENS = [s_settings, s_menus, s_card_states, s_states, s_player_states]


NOTES = {
    "windows": {
        "browse": "Windows translates macOS behavior into Fluent 2 without copying macOS chrome:\n\n• Window: 8px radius, integrated TitleBar with Back (Alt+Left), the AutoSuggestBox for the page’s search (Ctrl+F), the queue toggle and caption buttons.\n• NavigationView on Mica: leading 3px accent bar on the selected item, Library group with Favorites and collections, Settings pinned to the footer.\n• Controls: 4px buttons and ToggleButton filter chips, 8px cards and ListView rows (44px, 52px with a subtitle). Double-click or Enter plays.\n• Player bar: 84px DesktopAcrylic row of the root Grid.\n\nSample data: Al-Huthaify and Al Muaiqly carry no Sync badge (Full Audio editions 74 and 102). Abdul Basit’s Featured edition is 51, Mujawwad.",
        "library": "Queue: the titlebar toggle opens a 340px pane beside the page: Now Playing, then Up Next with grips, ⋯ and Clear.\n\nHistory: the surah in the player sits in Continue listening (live āyah and time left, Pause or Resume, no progress bar). Day groups below; each row removes itself.\n\nFavorites keeps reciters above the recitations. A user collection reorders by grip, and a recording that left the catalog stays listed as Unavailable.",
        "settings": "Settings is a NavigationView page (Ctrl+,) of SettingsCards: App theme (System, Light, Dark) and Accent color (System, Green, Gold). Both apply at once.\n\nMenus are MenuFlyouts with accelerators; Add to Collection is a MenuFlyoutSubItem. ContentDialogs put the primary button on the left.\n\nReciter card: a heart button appears on hover and stays filled while the reciter is a favorite.",
        "states": "Required states: content region only. Each one is a state PRODUCT.md names as mandatory. Offline uses an InfoBar; History and collections stay readable.\n\nPlayer bar states: the bar reflects the engine’s reported state, never the last button pressed. Ayah marks appear only for a timed recording under 120 āyāt.\n\nTokens: TilawaTokens.xaml (Light, Dark, HighContrast) from Tilawa/scripts/generate_tokens.py.",
    },
    "linux": {
        "browse": "Linux translates macOS behavior into libadwaita and the GNOME HIG, without blur or macOS chrome:\n\n• Opaque luminance steps: sidebar #EBEBEB/#2E2E32, view #FAFAFA/#1D1D20, cards #FFFFFF/#303035, player toolbar #FFFFFF/#2A2A2E.\n• Adw.NavigationSplitView with split Adw.HeaderBars: ☰ main menu (Preferences, Ctrl+,) on the sidebar; back, search toggle, queue toggle and close on the content.\n• .navigation-sidebar rows use neutral selection, never an accent flood. Lists are .boxed-list Adw.ActionRows (50px, 58px with a subtitle).\n• Player bar: Adw.ToolbarView bottom bar with Gtk.Scale marks.\n\nSample data: Al-Huthaify and Al Muaiqly carry no Sync badge (Full Audio editions 74 and 102). Abdul Basit’s Featured edition is 51, Mujawwad.",
        "library": "Queue: the headerbar toggle shows an Adw.OverlaySplitView end pane: Now Playing, then Up Next with grips, ⋮ and Clear.\n\nHistory: the surah in the player sits in Continue listening (live āyah and time left, Pause or Resume, no progress bar). Day groups are boxed lists; each row removes itself.\n\nFavorites keeps reciters above the recitations. A user collection’s menu button sits in the headerbar; a recording that left the catalog stays listed as Unavailable.",
        "settings": "Preferences is an Adw.PreferencesDialog from the ☰ main menu (Ctrl+,): Style (System, Light, Dark) via Adw.StyleManager, and Accent Color (System, Green, Gold). Both apply at once.\n\nMenus are Gtk.PopoverMenus; Add to Collection slides in as a submenu. Adw.AlertDialogs put the suggested response on the right.\n\nReciter card: a round heart button appears on hover and stays filled while the reciter is a favorite.",
        "states": "Required states: content region only. Empty and no-results states are Adw.StatusPages; offline is an Adw.Banner, and History and collections stay readable.\n\nPlayer bar states: the bar reflects GStreamer’s reported state, never the last button pressed. Ayah marks appear only for a timed recording under 120 āyāt.\n\nStyles: AdwApplication loads style.css from Tilawa/scripts/generate_tokens.py. GTK media queries handle dark mode and high contrast.",
    },
}


def build(P):
    out_dir = DESIGN / P.folder
    boards = []  # (file, title, w, h)
    for name, title, fn in FRAME_SCREENS:
        (out_dir / f"{name}.dc.html").write_text(P.page(f"{title} ({P.short})", fn(P), 1280, 800), encoding="utf-8", newline="\n")
        boards.append((name, title, 1280, 800))
    for fn in SHEET_SCREENS:
        name, title, w, h, inner = fn(P)
        (out_dir / f"{name}.dc.html").write_text(P.page(f"{title} ({P.short})", inner, w, h), encoding="utf-8", newline="\n")
        boards.append((name, title, w, h))

    kit = "Windows UI Kit — WinUI 3 / Fluent 2" if P.is_win else "GNOME UI Kit — GTK 4 + libadwaita"
    by = {b[0]: b for b in boards}
    art = []

    def place(name, x, y, title=None, page_title=None):
        f, t, w, h = by[name] if name in by else (name, title, 1280, 860)
        art.append({"file": f"{f}.dc.html", "x": x, "y": y, "w": w, "h": h, "title": page_title or f"{t} ({P.short})", "page": "app", "radius": P.WIN_R})

    for i, n in enumerate(["Home", "Reciters", "Reciter-detail", "Recording-edition"]):
        place(n, i * 1360, 300)
    for i, n in enumerate(["Queue", "Recently-played", "Favorites", "Collection-Night-recitation"]):
        place(n, i * 1360, 1520)
    x = 0
    for n in ["Settings-General", "Overflow-menus", "Reciter-card-Favorite"]:
        place(n, x, 2740)
        x += by[n][2] + 80
    settings_end = x
    place("UI-Kit", 0, 3860, kit, kit)
    place("Required-states", 1360, 3860)
    place("Player-bar-states", 2720, 3860)

    notes = NOTES[P.key]
    pre = P.key[0]
    ann = [
        {"id": f"{pre}t1", "x": 0, "y": 0, "w": 240, "maxW": 5360, "text": "1 · Browse and listen", "kind": "title1", "page": "app"},
        {"id": f"{pre}s1", "x": 5440, "y": 300, "w": 380, "text": notes["browse"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t2", "x": 0, "y": 1220, "w": 240, "maxW": 5360, "text": "2 · Queue, History, Collections", "kind": "title1", "page": "app"},
        {"id": f"{pre}s2", "x": 5440, "y": 1520, "w": 380, "text": notes["library"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t3", "x": 0, "y": 2440, "w": 240, "maxW": settings_end, "text": "3 · Settings, menus, reciter card", "kind": "title1", "page": "app"},
        {"id": f"{pre}s3", "x": settings_end, "y": 2740, "w": 380, "text": notes["settings"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t4", "x": 0, "y": 3560, "w": 240, "maxW": 4000, "text": "4 · UI kit and required states", "kind": "title1", "page": "app"},
        {"id": f"{pre}s4", "x": 4080, "y": 3860, "w": 380, "text": notes["states"], "fill": "gray", "page": "app"},
    ]
    page_name = "Windows — WinUI 3 / Fluent 2" if P.is_win else "GNOME — GTK 4 + libadwaita"
    canvas = {"artboards": art, "annotations": ann, "launch": {"view": "canvas", "page": "app"}, "pages": [{"id": "app", "name": page_name}]}
    (out_dir / "canvas.json").write_text(json.dumps(canvas, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    missing = [a["file"] for a in art if not (out_dir / a["file"]).exists()]
    assert not missing, f"canvas.json in {P.folder} names missing boards: {missing}"
    return boards


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    for P in (Win(), Gnome()):
        for b in build(P):
            print(P.folder, *b)
