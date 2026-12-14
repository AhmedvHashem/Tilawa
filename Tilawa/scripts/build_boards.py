"""Builds the Tilawa desktop design boards for macOS, Windows (WinUI 3) and GNOME (libadwaita).

Usage, from the repository root: python3 Tilawa/scripts/build_boards.py
Writes the as-built .dc.html boards and canvas.json into design/macOS, design/windows and design/linux.
Hand-made boards stay: the Windows and GNOME UI kits and the macOS "later" page.
Edit this script, not the generated boards. Sample data follows docs/images; PRODUCT.md wins.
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
# The bundled calligraphy lives in design/fonts, so serve design/ (not one platform folder) to see it.
FONT_FACES = (
    '  @font-face { font-family: "Tilawa Ruqaa Ink"; src: url("../fonts/TilawaRuqaaInk-Regular.ttf") format("truetype"); }\n'
    '  @font-face { font-family: "Surah Names"; src: url("../fonts/surah-name-v4.ttf") format("truetype"); }'
)

STAR = '<path d="M8 1.9 9.9 5.8l4.2.6-3 3 .7 4.2L8 11.6l-3.8 2 .7-4.2-3-3 4.2-.6Z"></path>'
ICONS = {
    "home": ("0 0 16 16", "s", '<path d="M2.6 7.4 8 3l5.4 4.4"></path><path d="M4.2 6.2v7h7.6v-7"></path>'),
    "person": ("0 0 16 16", "s", '<circle cx="8" cy="5.4" r="2.8"></circle><path d="M2.8 13.8c0-2.6 2.3-4.2 5.2-4.2s5.2 1.6 5.2 4.2"></path>'),
    "clock": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="6"></circle><path d="M8 4.4V8l2.4 1.6"></path>'),
    "list": ("0 0 16 16", "s", '<path d="M2.4 4.6h11.2M2.4 8h11.2M2.4 11.4h11.2"></path>'),
    "gear": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="2.2"></circle><path d="M8 2v1.6M8 12.4V14M2 8h1.6M12.4 8H14M3.8 3.8l1.1 1.1M11.1 11.1l1.1 1.1M3.8 12.2l1.1-1.1M11.1 4.9l1.1-1.1"></path>'),
    "search": ("0 0 14 14", "s", '<circle cx="6.2" cy="6.2" r="4.2"></circle><path d="m9.4 9.4 2.8 2.8"></path>'),
    "queue": ("0 0 16 16", "s", '<rect x="1.8" y="3" width="12.4" height="10" rx="1.5"></rect><path d="M10.2 3v10"></path>'),
    "sidebar": ("0 0 16 16", "s", '<rect x="1.8" y="3" width="12.4" height="10" rx="1.5"></rect><path d="M5.8 3v10"></path>'),
    "arrow_back": ("0 0 12 12", "s", '<path d="M9.5 6H2.5M5.5 2.8 2.3 6l3.2 3.2"></path>'),
    "chev_left": ("0 0 16 16", "s", '<path d="M10 3 5 8l5 5"></path>'),
    "chev_right": ("0 0 16 16", "s", '<path d="M6 3.5 10.5 8 6 12.5"></path>'),
    "chev_down": ("0 0 16 16", "s", '<path d="M4 6l4 4 4-4"></path>'),
    "updown": ("0 0 12 12", "s", '<path d="M3.6 4.6 6 2.4l2.4 2.2M3.6 7.4 6 9.6l2.4-2.2"></path>'),
    "download": ("0 0 14 14", "s", '<path d="M7 1.8v7.6M3.9 6.4 7 9.5l3.1-3.1M2.2 12.2h9.6"></path>'),
    "sync": ("0 0 12 12", "s", '<path d="M1 6h1M3.5 3v6M6 1.2v9.6M8.5 3.4v5.2M11 6h-1"></path>'),
    "close": ("0 0 12 12", "s", '<path d="M3 3l6 6M9 3l-6 6"></path>'),
    "minimize": ("0 0 12 12", "s", '<path d="M3 6.5h6"></path>'),
    "maximize": ("0 0 12 12", "s", '<rect x="3" y="3" width="6" height="6" rx="1"></rect>'),
    "plus": ("0 0 12 12", "s", '<path d="M6 2.2v7.6M2.2 6h7.6"></path>'),
    "star": ("0 0 16 16", "s", STAR),
    "star_fill": ("0 0 16 16", "f", STAR),
    "stack": ("0 0 16 16", "s", '<rect x="2.4" y="5.2" width="11.2" height="8.4" rx="1.6"></rect><path d="M4 3.4h8M5.6 1.8h4.8"></path>'),
    "play": ("0 0 12 12", "f", '<path d="M3.4 1.8v8.4L10.4 6 3.4 1.8Z"></path>'),
    "pause": ("0 0 12 12", "f", '<rect x="2.6" y="2" width="2.4" height="8" rx="0.5"></rect><rect x="7" y="2" width="2.4" height="8" rx="0.5"></rect>'),
    "play_big": ("0 0 16 16", "f", '<path d="M4.6 2.6v10.8L13.2 8 4.6 2.6Z"></path>'),
    "pause_big": ("0 0 16 16", "f", '<rect x="3.4" y="2.6" width="3.2" height="10.8" rx="0.8"></rect><rect x="9.4" y="2.6" width="3.2" height="10.8" rx="0.8"></rect>'),
    "prev": ("0 0 16 16", "f", '<rect x="2.6" y="3.2" width="1.9" height="9.6" rx="0.6"></rect><path d="M13.4 3.6v8.8L6.2 8l7.2-4.4Z"></path>'),
    "next": ("0 0 16 16", "f", '<rect x="11.5" y="3.2" width="1.9" height="9.6" rx="0.6"></rect><path d="M2.6 3.6v8.8L9.8 8 2.6 3.6Z"></path>'),
    "volume": ("0 0 16 16", "f", '<path d="M7.4 2.2 4 5.1H1.8v5.8H4l3.4 2.9V2.2Z"></path><path d="M10 5.4a3.6 3.6 0 0 1 0 5.2M12 3.6a6 6 0 0 1 0 8.8" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round"></path>'),
    "handle": ("0 0 12 12", "s", '<path d="M2.4 4.6h7.2M2.4 7.4h7.2"></path>'),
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
    "globe": ("0 0 16 16", "s", '<circle cx="8" cy="8" r="6"></circle><path d="M2 8h12M8 2c1.8 1.8 2.6 3.8 2.6 6S9.8 12.2 8 14C6.2 12.2 5.4 10.2 5.4 8S6.2 3.8 8 2Z"></path>'),
    "refresh": ("0 0 16 16", "s", '<path d="M13 2.6v2.4h-2.4"></path><path d="M12.8 5A5.4 5.4 0 1 0 13.4 8"></path>'),
    "shield": ("0 0 16 16", "s", '<path d="M8 1.8 13 3.8v4c0 3-2.2 5.2-5 6.4C5.2 13 3 10.8 3 7.8v-4L8 1.8Z"></path>'),
}


def svg(name, size, color="currentColor", sw=1.35):
    vb, kind, body = ICONS[name]
    paint = 'fill="currentColor"' if kind == "f" else f'fill="none" stroke="currentColor" stroke-width="{sw}" stroke-linecap="round" stroke-linejoin="round"'
    return f'<svg width="{size}" height="{size}" viewBox="{vb}" {paint} aria-hidden="true" style="flex-shrink:0; color:{color};">{body}</svg>'


def reciter_ink(name, fs):
    """A reciter's family name in Tilawa Ruqaa Ink, gold leaf, as ReciterTile draws it."""
    return (f'<span dir="rtl" style="display:inline-block; font-family:\'Tilawa Ruqaa Ink\', var(--quran); font-size:{fs}px; line-height:1; '
            f'color:#E2C88E; white-space:nowrap; transform:translateY(-0.11em);">{name}</span>')


def surah_ink(n, fs, color=None):
    """Surah n in the QUL surah-name face (U+E000 + n). Gold-leaf gradient on artwork, a solid ink elsewhere."""
    paint = (f"color:{color};" if color else
             "background:linear-gradient(#F0DEAE, #C9A45C); -webkit-background-clip:text; background-clip:text; color:transparent;")
    return (f'<span style="display:inline-block; font-family:\'Surah Names\'; font-size:{fs}px; line-height:1; white-space:nowrap; {paint}">'
            f'&#x{0xE000 + n:X};</span>')


# ---------------------------------------------------------------- sample data (docs/images captures; PRODUCT.md wins)

class Reciter:
    def __init__(self, en, ar, art, styles, sync=True, fav=False):
        self.en, self.ar, self.art, self.styles, self.sync, self.fav = en, ar, art, styles, sync, fav


# Artwork names are the shared core's featured family names. Al-Huthaify and Al Muaiqly are Full Audio.
RECITERS = [
    Reciter("Mishary Rashid Alafasy", "مشاري راشد العفاسي", "العفاسي", "Murattal"),
    Reciter("Abdur-Rahman As-Sudais", "عبد الرحمن السديس", "السديس", "Murattal"),
    Reciter("Saud Ash-Shuraym", "سعود الشريم", "الشريم", "Murattal"),
    Reciter("Mahmoud Khalil Al-Husary", "محمود خليل الحصري", "الحصري", "Murattal · Mujawwad"),
    Reciter("Mohamed Siddiq Al-Minshawi", "محمد صديق المنشاوي", "المنشاوي", "Murattal · Mujawwad · Muʿallim"),
    Reciter("Abdul Basit Abdul Samad", "عبد الباسط عبد الصمد", "عبد الباسط", "Murattal · Mujawwad", fav=True),
    Reciter("Saad Al-Ghamdi", "سعد الغامدي", "الغامدي", "Murattal", fav=True),
    Reciter("Ali Al-Huthaify", "علي الحذيفي", "الحذيفي", "Murattal", sync=False),
    Reciter("Maher Al Muaiqly", "ماهر المعيقلي", "المعيقلي", "Murattal", sync=False),
    Reciter("Yasser Al-Dosari", "ياسر الدوسري", "الدوسري", "Murattal"),
]
BASIT, GHAMDI = RECITERS[5], RECITERS[6]

SURAHS = {1: ("Al-Fatihah", "الفاتحة", 7), 2: ("Al-Baqarah", "البقرة", 286), 3: ("Ali 'Imran", "آل عمران", 200), 4: ("An-Nisa", "النساء", 176),
          5: ("Al-Ma'idah", "المائدة", 120), 6: ("Al-An'am", "الأنعام", 165), 7: ("Al-A'raf", "الأعراف", 206), 8: ("Al-Anfal", "الأنفال", 75),
          9: ("At-Tawbah", "التوبة", 129), 10: ("Yunus", "يونس", 109), 11: ("Hud", "هود", 123), 12: ("Yusuf", "يوسف", 111),
          13: ("Ar-Ra'd", "الرعد", 43), 14: ("Ibrahim", "إبراهيم", 52), 18: ("Al-Kahf", "الكهف", 110), 19: ("Maryam", "مريم", 98),
          32: ("As-Sajdah", "السجدة", 30), 36: ("Ya-Sin", "يس", 83), 44: ("Ad-Dukhan", "الدخان", 59), 55: ("Ar-Rahman", "الرحمن", 78),
          56: ("Al-Waqi'ah", "الواقعة", 96), 59: ("Al-Hashr", "الحشر", 24), 66: ("At-Tahrim", "التحريم", 12), 67: ("Al-Mulk", "الملك", 30),
          68: ("Al-Qalam", "القلم", 52), 73: ("Al-Muzzammil", "المزمل", 20), 76: ("Al-Insan", "الإنسان", 31), 78: ("An-Naba", "النبأ", 40),
          93: ("Ad-Duhaa", "الضحى", 11), 112: ("Al-Ikhlas", "الإخلاص", 4)}
GHAMDI_TIMES = ["0:48", "1:57:36", "1:05:37", "1:13:08", "50:19", "55:35", "1:04:16", "22:36", "48:54", "35:22", "35:59", "32:17", "14:59", "17:55"]
BASIT_TIMES = ["0:59", "1:54:10", "1:04:22", "1:09:48", "52:41", "57:03", "1:06:35", "23:40", "50:12", "36:28"]

COLLECTIONS = [("Night Recitation", 10), ("Ramadan Time", 12)]
FAVORITES_COUNT = 11

# (surah, reciter · recording, heard, duration, percent, when, starred)
HISTORY = [
    ("Today", [(1, "Saad Al-Ghamdi · Murattal", "0:48", "0:48", 100, "23 min ago", False),
               (18, "Mahmoud Khalil Al-Husary · Murattal", "30:36", "47:49", 64, "31 min ago", True),
               (67, "Maher Al Muaiqly · Murattal", "5:26", "5:26", 100, "40 min ago", True)]),
    ("Yesterday", [(55, "Abdur-Rahman As-Sudais · Murattal", "8:31", "8:31", 100, "6:33 AM", True),
                   (36, "Abdul Basit Abdul Samad · Mujawwad", "18:37", "35:09", 53, "5:33 AM", True),
                   (56, "Mishary Rashid Alafasy · Murattal", "10:30", "11:56", 88, "2:33 AM", False)]),
    ("Earlier this week", [(19, "Yasser Al-Dosari · Murattal", "6:39", "19:00", 35, "Sat", False),
                           (12, "Saud Ash-Shuraym · Murattal", "25:11", "25:11", 100, "Sat", True)]),
]
# (surah, reciter, recording, time, added)
FAVORITES = [(2, "Saad Al-Ghamdi", "Murattal", "1:57:36", "Today"), (55, "Abdur-Rahman As-Sudais", "Murattal", "8:31", "Yesterday"),
             (36, "Abdul Basit Abdul Samad", "Mujawwad", "35:09", "Yesterday"), (67, "Maher Al Muaiqly", "Murattal", "5:26", "Yesterday"),
             (18, "Mahmoud Khalil Al-Husary", "Murattal", "47:49", "2 days ago"), (19, "Mishary Rashid Alafasy", "Murattal", "21:22", "2 days ago"),
             (12, "Saud Ash-Shuraym", "Murattal", "25:11", "3 days ago"), (93, "Mohamed Siddiq Al-Minshawi", "Murattal", "1:09", "3 days ago"),
             (1, "Mishary Rashid Alafasy", "Murattal", "0:51", "4 days ago")]
# (surah, reciter, recording, time, starred)
NIGHT = [(67, "Maher Al Muaiqly", "Murattal", "5:26", True), (32, "Mohamed Siddiq Al-Minshawi", "Murattal", "7:28", False),
         (56, "Mishary Rashid Alafasy", "Murattal", "11:57", False), (36, "Abdul Basit Abdul Samad", "Mujawwad", "35:09", True),
         (76, "Ali Al-Huthaify", "Murattal", "5:50", False), (73, "Saad Al-Ghamdi", "Murattal", "3:56", False),
         (18, "Mahmoud Khalil Al-Husary", "Murattal", "47:49", True), (44, "Abdur-Rahman As-Sudais", "Murattal", "5:48", False),
         (59, "Yasser Al-Dosari", "Murattal", "9:22", False), (112, "Saud Ash-Shuraym", "Murattal", "0:12", False)]

# Āyah lens around Al-Baqarah 172: (āyah, % across the band). 172 sits under the medallion at 50%.
LENS = [(161, 3), (162, 5.4), (163, 7.8), (164, 18.6), (165, 24.4), (166, 26.6), (167, 31.2), (168, 35), (169, 39), (170, 43.2), (171, 47),
        (173, 55.6), (174, 62.6), (175, 65.6), (176, 68.4), (177, 81.6), (178, 89.4), (179, 91.6), (180, 95.6)]

SURAH_MENU = [("Play", "Enter"), ("Play Next", ""), ("Add to Queue", ""), None, ("Go to Reciter", ""), ("Go to Recording", ""), None,
              ("Add to Favorites", ""), ("Add to Collection", "▸"), None, ("Remove from Collection", ""), ("Remove from History", "Del")]
QUEUE_MENU = [("Play", "Enter"), None, ("Go to Reciter", ""), ("Go to Recording", ""), None, ("Add to Favorites", ""), ("Add to Collection", "▸"), None,
              ("Move Up", "Alt+Up"), ("Move Down", "Alt+Down"), None, ("Remove from Queue", "Del")]
SUBMENU = [("New Collection…", ""), None] + [(name, "") for name, _ in COLLECTIONS]
COLLECTION_MENU = [("Rename…", "F2"), ("Delete…", "")]
SWATCHES = {"macos": ("#007AFF", "#1B7A5A", "#97762B"), "windows": ("#0067C0", "#1B7A5A", "#97762B"), "linux": ("#3584E4", "#1B7A5A", "#97762B")}

RGBA_JS = """const RGBA = (hex, a) => {
  const n = parseInt(hex.replace("#", ""), 16);
  return `rgba(${(n >> 16) & 255},${(n >> 8) & 255},${n & 255},${a})`;
};"""
COMMON = {"light": {"--mushaf": "#FDFBF7", "--orn-s": "#FBF6EC", "--orn-b": "#B08A3E", "--orn-t": "#6B5220"},
          "dark": {"--mushaf": "#17140F", "--orn-s": "#211B12", "--orn-b": "#C9A45C", "--orn-t": "#E2C88E"}}


def dimmed(html):
    """A drawn control at the opacity of a disabled one."""
    return html.replace('style="', 'style="opacity:0.45; ', 1)


def js_vars(d, indent="      "):
    return "\n".join(f'{indent}"{k}": ' + (f'glass ? "{v[0]}" : "{v[1]}"' if isinstance(v, tuple) else f'"{v}"') + "," for k, v in d.items())


# ---------------------------------------------------------------- platform base

class Platform:
    CARD_EXTRA = ""
    PLAY_SHADOW = ""
    MENU_HOT = "background:var(--subtle-sel);"

    @property
    def light(self):
        return {**COMMON["light"], **self.LIGHT}

    @property
    def dark(self):
        return {**COMMON["dark"], **self.DARK}

    # -- page
    def page(self, title, inner, w, h):
        a = self.ACCENTS["Green"]
        root = {**self.light, "--accent": a["light"], "--accent-fg": a["light"], "--on-accent": a["onLight"],
                "--accent-soft": "rgba(27,122,90,0.12)", "--accent-wash": "rgba(27,122,90,0.08)", "--accent-border": "rgba(27,122,90,0.30)",
                "--glow": "rgba(27,122,90,0.22)", "--glow-edge": "rgba(27,122,90,0.03)"}
        root_css = "\n".join(f"    {k}: {v[0] if isinstance(v, tuple) else v};" for k, v in root.items())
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
{FONT_FACES}
  :root {{
{root_css}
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

    def script(self):
        glass = f"this.props.{self.GLASS_PROP} ?? true" if self.GLASS_PROP else "true"
        return f"""const ACCENTS = {json.dumps(self.ACCENTS)};
{RGBA_JS}
class Component extends DCLogic {{
  themeVars() {{
    const dark = (this.props.appearance ?? "Light") === "Dark";
    const glass = {glass};
    const font = this.props.readerFont ?? "Amiri Quran";
    const vars = dark ? {{
{js_vars(self.dark)}
    }} : {{
{js_vars(self.light)}
    }};
    const pick = ACCENTS[this.props.accent ?? "Green"] ?? ACCENTS.Green;
    const acc = dark ? pick.dark : pick.light;
    const fg = dark ? (pick.darkFg ?? pick.dark) : pick.light;
    vars["--accent"] = acc;
    vars["--accent-fg"] = fg;
    vars["--on-accent"] = dark ? pick.onDark : pick.onLight;
    vars["--accent-soft"] = RGBA(fg, dark ? 0.18 : 0.12);
    vars["--accent-wash"] = RGBA(fg, dark ? 0.12 : 0.08);
    vars["--accent-border"] = RGBA(fg, dark ? 0.42 : 0.30);
    vars["--glow"] = RGBA(acc, dark ? 0.16 : 0.22);
    vars["--glow-edge"] = RGBA(acc, 0.03);
    vars["--quran"] = `'${{font}}', 'Amiri Quran', serif`;
    return vars;
  }}
  renderVals() {{ return {{ theme: this.themeVars() }}; }}
}}"""

    def sheet(self, label, w, h, inner, pad="28px 32px"):
        return (f'<div data-screen-label="{label}" style="position:relative; width:{w}px; height:{h}px; overflow:hidden; box-sizing:border-box; '
                f'padding:{pad}; border-radius:{self.WIN_R}px; background:{self.SHEET_BG}; color:var(--label);">{inner}</div>')

    # -- small parts
    def arabic(self, text, size=14, color="var(--label2)"):
        return f'<span style="font-family:var(--quran); font-size:{size}px; line-height:1.5; color:{color}; white-space:nowrap;">{text}</span>'

    def art(self, inner, w, h, r, extra=""):
        """Artwork backdrop: obsidian with an accent-tinted radial glow, as ArtworkBackdrop draws it."""
        return (f'<div style="position:relative; width:{w}; height:{h}; border-radius:{r}px; overflow:hidden; flex-shrink:0; '
                f'background:radial-gradient(circle at 50% 50%, var(--glow) 0%, var(--glow-edge) 72%), #121214; '
                f'box-shadow:inset 0 0 0 1px var(--accent-border); display:flex; align-items:center; justify-content:center;">{inner}{extra}</div>')

    def surah_art(self, n, size, r=10):
        return self.art(surah_ink(n, round(size * 0.52)), f"{size}px", f"{size}px", r)

    def number_tile(self, n, size=30, playing=False):
        inner = self.eq() if playing else n
        return (f'<div style="width:{size}px; height:{size}px; border-radius:{7 if size < 40 else 10}px; flex-shrink:0; background:var(--accent-wash); '
                f'border:1px solid var(--accent-border); box-sizing:border-box; display:flex; align-items:center; justify-content:center; '
                f'font-family:var(--num-font); font-size:{round(size * 0.44)}px; font-variant-numeric:tabular-nums; color:var(--accent-fg);">{inner}</div>')

    def ornament_tile(self, content, size=120, surface="var(--orn-s)", ink="var(--orn-b)"):
        rule = (f'<div style="position:absolute; left:14px; right:14px; bottom:12px; display:flex; align-items:center; gap:4px; color:{ink};">'
                '<div style="flex:1; height:1px; background:currentColor; opacity:0.4;"></div>'
                '<div style="width:4px; height:4px; border-radius:50%; background:currentColor; opacity:0.5;"></div>'
                '<div style="flex:1; height:1px; background:currentColor; opacity:0.4;"></div></div>')
        return (f'<div style="width:{size}px; height:{size}px; border-radius:{self.CARD_R}px; flex-shrink:0; position:relative; background:{surface}; '
                f'border:1px solid var(--hairline); box-sizing:border-box; display:flex; align-items:center; justify-content:center;{self.CARD_EXTRA}">'
                f'{content}{rule}</div>')

    def kicker(self, text):
        return f'<div style="font-size:11px; font-weight:{self.FW}; letter-spacing:0.05em; text-transform:uppercase; color:var(--label2);">{text}</div>'

    def tag(self, text, kind="accent", icon=None):
        style = "background:var(--accent-soft); color:var(--accent-fg);" if kind == "accent" else "background:var(--seg); color:var(--label2);"
        ic = svg(icon, 9, sw=1.3) if icon else ""
        return (f'<div style="display:flex; align-items:center; gap:4px; padding:1px 6px; border-radius:4px; {style} font-size:10.5px; font-weight:600; '
                f'white-space:nowrap; flex-shrink:0;">{ic}{text}</div>')

    def heading(self, title, count=None, trailing=""):
        cnt = f'<div style="font-size:12.5px; color:var(--label2);">{count}</div>' if count else ""
        return (f'<div style="display:flex; align-items:center; gap:10px; flex-shrink:0;"><div style="display:flex; align-items:baseline; gap:10px;">'
                f'<div style="font-size:{self.H1}px; font-weight:{self.FW_TITLE}; letter-spacing:-0.015em;">{title}</div>{cnt}</div>'
                f'<div style="flex:1;"></div>{trailing}</div>')

    def section(self, title, count=None, trailing=""):
        cnt = f'<div style="font-size:12px; color:var(--label2);">{count}</div>' if count else ""
        return (f'<div style="display:flex; align-items:center; gap:8px; flex-shrink:0;"><div style="font-size:14px; font-weight:{self.FW_TITLE};">{title}</div>'
                f'{cnt}<div style="flex:1;"></div>{trailing}</div>')

    def group_label(self, text):
        mac = self.key == "macos"
        return (f'<div style="font-size:{11 if mac else 12}px; font-weight:{self.FW}; color:var(--label2); padding:4px 2px 0; flex-shrink:0;'
                f'{" text-transform:uppercase; letter-spacing:0.04em;" if mac else ""}">{text}</div>')

    def spinner(self, size, color="var(--accent)", track="transparent"):
        return (f'<div style="width:{size}px; height:{size}px; border-radius:50%; box-sizing:border-box; border:2px solid {track}; '
                f'border-top-color:{color}; border-right-color:{color}; flex-shrink:0;"></div>')

    def eq(self):
        return ('<div title="Playing" style="display:flex; align-items:flex-end; gap:2px; height:11px; flex-shrink:0;">'
                + "".join(f'<div style="width:2px; height:{h}px; border-radius:1px; background:var(--accent-fg);"></div>' for h in (6, 11, 8)) + '</div>')

    def card(self, inner, extra=""):
        return (f'<div style="border-radius:{self.CARD_R}px; background:var(--card); border:1px solid var(--hairline); flex-shrink:0;{self.CARD_EXTRA} '
                f'{extra}">{inner}</div>')

    def list_card(self, rows):
        return self.card("".join(rows), "overflow:hidden; display:flex; flex-direction:column;")

    def switch(self, on=True):
        w, h = self.SWITCH
        k = h - 6
        return (f'<div role="switch" style="width:{w}px; height:{h}px; border-radius:999px; flex-shrink:0; position:relative; '
                f'background:{"var(--accent)" if on else "var(--seg)"};"><div style="position:absolute; top:3px; {"right" if on else "left"}:3px; '
                f'width:{k}px; height:{k}px; border-radius:50%; background:#FFFFFF; box-shadow:0 1px 2px rgba(0,0,0,0.25);"></div></div>')

    def combo(self, value, width=180):
        return (f'<div style="width:{width}px; height:30px; padding:0 10px 0 12px; border-radius:{self.CTRL_R}px; box-sizing:border-box; '
                f'background:var(--ctrl); border:1px solid var(--hairline); display:flex; align-items:center; font-size:13px; flex-shrink:0;">'
                f'<div style="flex:1;">{value}</div>{svg("chev_down", 12, "var(--label2)")}</div>')

    # -- list rows
    def row(self, cells, active=False, last=False, two=False, plain=False):
        h = self.ROW_H[1 if two else 0]
        bg = " background:var(--accent-wash);" if active else ""
        bar = ('<div style="position:absolute; left:0; top:50%; margin-top:-10px; width:3px; height:20px; border-radius:2px; background:var(--accent);"></div>'
               if active and self.key == "windows" else "")
        border = "" if last or plain else " border-bottom:1px solid var(--hairline);"
        radius = f" border-radius:{self.CTRL_R + 2}px;" if plain else ""
        hov = "" if active else ' style-hover="background:var(--subtle);"'
        return (f'<div style="position:relative; display:flex; align-items:center; gap:12px; height:{h}px; padding:0 14px; box-sizing:border-box; '
                f'flex-shrink:0;{border}{bg}{radius}"{hov}>{bar}{cells}</div>')

    def title_cell(self, en, ar, sub=None, active=False, dim=False, width=None):
        w = f"width:{width}px; flex-shrink:0;" if width else "flex:1;"
        color = "var(--accent-fg)" if active else ("var(--label2)" if dim else "inherit")
        line2 = (f'<div style="font-size:11.5px; color:var(--label2); white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{sub}</div>'
                 if sub else "")
        return (f'<div style="{w} min-width:0; display:flex; flex-direction:column; line-height:1.3;">'
                f'<div style="display:flex; align-items:baseline; gap:8px; min-width:0; overflow:hidden;"><span style="font-size:13px; font-weight:{self.FW_ROW}; color:{color}; '
                f'white-space:nowrap;">{en}</span>{self.arabic(ar)}</div>{line2}</div>')

    def surah_cell(self, n, sub=None, active=False, dim=False, width=None):
        en, ar, _ = SURAHS[n]
        return self.title_cell(en, ar, sub, active, dim, width)

    def col(self, text, w, color="var(--label2)", align="right"):
        size = f"width:{w}px; flex-shrink:0;" if w else "flex:1; min-width:0; overflow:hidden; text-overflow:ellipsis;"
        return (f'<div style="{size} text-align:{align}; font-size:12px; font-variant-numeric:tabular-nums; color:{color}; '
                f'white-space:nowrap;">{text}</div>')

    def star_cell(self, on):
        title = "Remove from Favorites" if on else "Add to Favorites"
        icon = svg("star_fill", 13, "var(--accent-fg)") if on else svg("star", 13, "var(--label3)", 1.2)
        return f'<div title="{title}" style="display:flex; flex-shrink:0;">{icon}</div>'

    def grip_cell(self):
        icon = svg("grip", 12, "var(--label3)") if self.key == "linux" else svg("handle", 12, "var(--label3)", 1.3)
        return f'<div title="Drag to reorder" style="display:flex; flex-shrink:0;">{icon}</div>'

    def more_cell(self, title="More actions"):
        return (f'<div title="{title}" style="width:26px; height:26px; border-radius:{self.CTRL_R}px; display:flex; align-items:center; justify-content:center; '
                f'color:var(--label2); flex-shrink:0;" style-hover="background:var(--subtle);">{svg("more_v" if self.key == "linux" else "more_h", 14)}</div>')

    def remove_cell(self, title):
        return (f'<div title="{title}" style="width:26px; height:26px; border-radius:{self.CTRL_R}px; display:flex; align-items:center; justify-content:center; '
                f'color:var(--label2); flex-shrink:0;" style-hover="background:var(--subtle);">{svg("close", 11, sw=1.4)}</div>')

    # -- player bar: time rule, transport and surah pager, then the āyah lens for a timed recording
    def player(self, state="playing"):
        s = dict(cur=2, prev=1, nxt=3, reciter="Saad Al-Ghamdi", el="59:49", dur="1:57:36", frac=51, lens=True, main="pause", err=None, off=False)
        if state == "paused":
            s.update(main="play")
        elif state == "buffering":
            s.update(main="spinner")
        elif state == "untimed":
            s.update(cur=67, prev=66, nxt=68, reciter="Maher Al Muaiqly", el="1:41", dur="5:26", frac=31, lens=False)
        elif state == "failed":
            s.update(main="play", err="Couldn’t play. Check your connection.")
        elif state == "idle":
            s.update(cur=None, prev=None, nxt=None, el="0:00", dur="0:00", frac=0, lens=False, main="play", off=True)
        dim = " opacity:0.45;" if s["off"] else ""
        time = lambda t, align: (f'<div style="width:50px; text-align:{align}; font-size:10.5px; font-variant-numeric:tabular-nums; '
                                 f'color:var(--label2);">{t}</div>')
        fill = (f'<div style="position:absolute; left:0; width:{s["frac"]}%; height:4px; border-radius:2px; background:var(--accent);"></div>'
                f'{self.thumb(s["frac"])}') if not s["off"] else ""
        rule = (f'<div title="Seek" style="height:28px; display:flex; align-items:center; gap:8px; padding:0 14px; box-sizing:border-box;{dim}">'
                f'{time(s["el"], "left")}<div style="position:relative; flex:1; height:16px; display:flex; align-items:center;">'
                f'<div style="position:absolute; left:0; right:0; height:4px; border-radius:2px; background:var(--seg);"></div>{fill}</div>'
                f'{time(s["dur"], "right")}</div>')

        def side(n, edge):
            label = "Previous Surah" if edge == "prev" else "Next Surah"
            btn = (f'<div title="{label}" style="width:28px; height:28px; border-radius:999px; display:flex; align-items:center; justify-content:center;'
                   f'{"" if n else " opacity:0.35;"}" style-hover="background:var(--subtle);">{svg(edge, 12)}</div>')
            name = (f'<div style="width:56px; display:flex; justify-content:center; opacity:0.5;">{surah_ink(n, 20, "var(--orn-b)")}</div>'
                    if n else '<div style="width:56px;"></div>')
            return btn + name if edge == "prev" else name + btn
        if s["cur"]:
            en = SURAHS[s["cur"]][0]
            sub = (f'<div style="font-size:10.5px; color:var(--danger); white-space:nowrap;">{s["err"]}</div>' if s["err"] else
                   f'<div style="font-size:10.5px; color:var(--label2); white-space:nowrap;">{en} · {s["reciter"]}</div>')
            center = f'{surah_ink(s["cur"], 25, "var(--orn-b)")}{sub}'
        else:
            center = ('<div style="font-size:12.5px; font-weight:600;">No surah selected</div>'
                      '<div style="font-size:10.5px; color:var(--label2);">Choose a reciter to start listening</div>')
        pager = (f'<div style="height:46px; padding:0 4px; display:flex; align-items:center; border-radius:{self.PAGER_R}px; background:var(--pager); '
                 f'border:1px solid var(--hairline); box-sizing:border-box; flex-shrink:0;">{side(s["prev"], "prev")}'
                 f'<div style="width:224px; display:flex; flex-direction:column; align-items:center; gap:1px; line-height:1.2; overflow:hidden;">{center}</div>'
                 f'{side(s["nxt"], "next")}</div>')
        inner = self.spinner(16, "var(--on-accent)") if s["main"] == "spinner" else svg(f'{s["main"]}_big', 15)
        title = {"pause": "Pause (Space)", "play": "Play (Space)", "spinner": "Buffering"}[s["main"]]
        play = (f'<div title="{title}" style="width:{self.PLAY}px; height:{self.PLAY}px; border-radius:999px; background:var(--accent); '
                f'color:var(--on-accent); display:flex; align-items:center; justify-content:center;{self.PLAY_SHADOW}{dim}">{inner}</div>')
        retry = self.btn("Retry", size="sm") if s["err"] else ""
        controls = (f'<div style="height:56px; padding:0 16px 6px; display:flex; align-items:center; gap:16px; box-sizing:border-box;">'
                    f'<div style="flex:1; display:flex;">{play}</div>{pager}'
                    f'<div style="flex:1; display:flex; align-items:center; justify-content:flex-end; gap:8px;">{retry}{self.volume()}</div></div>')
        return (f'<div style="flex-shrink:0; {self.PLAYER_SURFACE} border-top:1px solid var(--hairline); display:flex; flex-direction:column;">'
                f'{rule}{controls}{self.lens() if s["lens"] else ""}</div>')

    def lens(self):
        marks = []
        for n, x in LENS:
            c = "var(--accent-fg)" if x < 50 else "var(--label2)"
            marks.append(f'<div style="position:absolute; left:{x}%; top:4px; transform:translateX(-50%); display:flex; flex-direction:column; align-items:center; '
                         f'gap:4px;"><div style="font-size:8.5px; line-height:11px; font-variant-numeric:tabular-nums; color:{c};">{n}</div>'
                         f'<div style="width:3px; height:3px; border-radius:50%; background:{c};"></div></div>')
        medallion = ('<div title="Āyah 172 of 286" style="position:absolute; left:50%; top:9px; margin-left:-12px; width:24px; height:24px;">'
                     '<svg width="24" height="24" viewBox="0 0 24 24" style="position:absolute; inset:0;"><g fill="var(--octa)" stroke="var(--accent-fg)" '
                     'stroke-width="1.1"><rect x="5" y="5" width="14" height="14"></rect><rect x="5" y="5" width="14" height="14" '
                     'transform="rotate(45 12 12)"></rect></g></svg><div style="position:absolute; inset:0; display:flex; align-items:center; '
                     'justify-content:center; font-size:7.5px; font-weight:700; color:var(--accent-fg);">172</div></div>')
        line = ('<div style="position:absolute; left:0; right:0; top:20px; height:1px; background:var(--hairline);"></div>'
                '<div style="position:absolute; left:0; width:50%; top:19.5px; height:2px; border-radius:1px; background:var(--accent);"></div>')
        chev = lambda icon, title: (f'<div title="{title}" style="width:22px; height:22px; display:flex; align-items:center; justify-content:center; '
                                    f'color:var(--label2);">{svg(icon, 12, sw=1.6)}</div>')
        return (f'<div style="height:36px; display:flex; align-items:center; gap:6px; padding:0 8px; box-sizing:border-box; border-top:1px solid var(--hairline);">'
                f'{chev("chev_left", "Previous Āyah")}<div title="Āyah lens: drag to seek by āyah" style="position:relative; flex:1; height:100%;">'
                f'{line}{"".join(marks)}{medallion}</div>{chev("chev_right", "Next Āyah")}</div>')

    def thumb(self, frac):
        return (f'<div style="position:absolute; left:{frac}%; margin-left:-7px; width:14px; height:14px; border-radius:50%; background:#FFFFFF; '
                'border:1px solid var(--hairline); box-sizing:border-box; box-shadow:0 1px 3px rgba(0,0,0,0.25);"></div>')

    def volume(self):
        return (f'<div title="Volume" style="width:30px; height:30px; border-radius:999px; display:flex; align-items:center; justify-content:center; '
                f'color:var(--label);" style-hover="background:var(--subtle);">{svg("volume", 14)}</div>')

    # -- reciter card
    def reciter_card(self, r, star=None, hover=False):
        badge = ""
        if star:
            on = star == "fav"
            badge = (f'<div title="{"Remove from Favorites" if on else "Add to Favorites"}" style="position:absolute; top:8px; right:8px; width:26px; '
                     f'height:26px; border-radius:999px; background:rgba(0,0,0,0.38); display:flex; align-items:center; justify-content:center;">'
                     f'{svg("star_fill", 13, "var(--accent-fg)") if on else svg("star", 13, "#FFFFFF", 1.3)}</div>')
        sync = self.tag("Sync", icon="sync") if r.sync else ""
        lift = " box-shadow:0 6px 18px rgba(0,0,0,0.16); transform:translateY(-2px);" if hover else ""
        return (f'<div style="border-radius:{self.CARD_R}px; overflow:hidden; background:var(--card); border:1px solid var(--hairline); display:flex; '
                f'flex-direction:column;{self.CARD_EXTRA}{lift}">'
                f'{self.art(reciter_ink(r.art, 50), "100%", "auto; aspect-ratio:4/3", 0, badge)}'
                f'<div style="padding:10px 12px 11px; display:flex; flex-direction:column; gap:4px; min-width:0; border-top:1px solid var(--hairline);">'
                f'<div style="font-size:13px; font-weight:{self.FW_TITLE}; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{r.en}</div>'
                f'<div style="display:flex; align-items:center; gap:6px; min-width:0;"><div style="font-size:11.5px; color:var(--label2); '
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
            trail = svg("chev_right", 12, "currentColor") if accel == "▸" else (
                f'<div style="font-size:11.5px; opacity:0.6;">{accel}</div>' if accel and self.key == "windows" else "")
            bg = f" {self.MENU_HOT}" if label == hot else ""
            out.append(f'<div style="display:flex; align-items:center; gap:12px; height:{self.MENU_ITEM_H}px; padding:0 10px; border-radius:{self.CTRL_R}px; '
                       f'font-size:13px;{bg}" style-hover="background:var(--subtle);"><div style="flex:1; white-space:nowrap;">{label}</div>{trail}</div>')
        return f'<div style="width:{width}px; flex-shrink:0; {self.MENU_SURFACE}">{"".join(out)}</div>'

    # -- status / empty states
    def status(self, icon, title, desc, action=None):
        act = f'<div style="margin-top:8px;">{self.btn(action, kind="primary", size="sm")}</div>' if action else ""
        return (f'<div style="height:100%; display:flex; flex-direction:column; align-items:center; justify-content:center; text-align:center; gap:6px; padding:0 20px;">'
                f'{svg(icon, self.STATUS_ICON, "var(--label3)", 1.2)}<div style="font-size:{self.STATUS_TITLE}px; font-weight:{self.FW_TITLE}; margin-top:6px;">{title}</div>'
                f'<div style="font-size:12px; color:var(--label2); max-width:260px; line-height:1.45;">{desc}</div>{act}</div>')


# ---------------------------------------------------------------- macOS 26 (SwiftUI, Liquid Glass)

class Mac(Platform):
    key, folder, short, suffix = "macos", "macOS", "macOS", "macOS"
    FONT = '-apple-system, "SF Pro Text", system-ui, "Helvetica Neue", Arial, sans-serif'
    BODY_BG = "#E9E8EC"
    SHEET_BG = "var(--content)"
    WIN_R, CARD_R, CTRL_R = 14, 12, 6
    FW, FW_TITLE, FW_ROW = 600, 700, 500
    H1 = 22
    ROW_H = (46, 54)
    SWITCH = (38, 22)
    STATUS_ICON, STATUS_TITLE = 34, 15
    MENU_ITEM_H = 24
    MENU_SURFACE = ("padding:5px; border-radius:10px; background:var(--flyout); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur); "
                    "border:1px solid var(--hairline); box-sizing:border-box; box-shadow:0 12px 32px rgba(0,0,0,0.2);")
    MENU_SEP = '<div style="height:1px; margin:5px 10px; background:var(--hairline);"></div>'
    MENU_HOT = "background:var(--accent); color:var(--on-accent);"
    PLAYER_SURFACE = "background:var(--player); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur);"
    CARD_EXTRA = " box-shadow:var(--card-shadow);"
    PLAY, PAGER_R = 40, 999
    PLAY_SHADOW = " box-shadow:0 2px 6px var(--accent-border);"
    GLASS_PROP = "liquidGlass"
    PROPS = {
        "appearance": {"editor": "enum", "options": ["Light", "Dark"], "default": "Light", "tsType": "string", "section": "Appearance"},
        "accent": {"editor": "enum", "options": ["System", "Green", "Gold"], "default": "Green", "tsType": "string", "section": "Appearance"},
        "liquidGlass": {"editor": "boolean", "default": True, "tsType": "boolean", "section": "Appearance"},
        "readerFont": {"editor": "enum", "options": ["Amiri Quran", "Scheherazade New"], "default": "Amiri Quran", "tsType": "string", "section": "Typography"},
    }
    ACCENTS = {"System": {"light": "#007AFF", "dark": "#0A84FF", "onLight": "#FFFFFF", "onDark": "#FFFFFF"},
               "Green": {"light": "#1B7A5A", "dark": "#3FBF8F", "onLight": "#FFFFFF", "onDark": "#FFFFFF"},
               "Gold": {"light": "#97762B", "dark": "#D8B463", "onLight": "#FFFFFF", "onDark": "#FFFFFF"}}
    LIGHT = {
        "--content": "#FFFFFF",
        "--sidebar": ("rgba(236,236,239,0.82)", "#ECECEF"),
        "--player": ("rgba(236,236,236,0.86)", "#ECECEC"),
        "--pager": ("rgba(255,255,255,0.74)", "#FFFFFF"),
        "--octa": "#ECECEC",
        "--card": "#FFFFFF",
        "--ctrl": ("rgba(255,255,255,0.8)", "#FFFFFF"),
        "--field": "rgba(0,0,0,0.045)",
        "--flyout": ("rgba(246,246,248,0.9)", "#F6F6F8"),
        "--dialog": "#F2F2F4",
        "--subtle": "rgba(0,0,0,0.04)",
        "--subtle-sel": "rgba(0,0,0,0.07)",
        "--label": "#1D1D1F",
        "--label2": "#606065",
        "--label3": "rgba(0,0,0,0.42)",
        "--hairline": "rgba(0,0,0,0.12)",
        "--stroke": "rgba(0,0,0,0.2)",
        "--seg": "rgba(120,120,128,0.14)",
        "--danger": "#D70015",
        "--card-shadow": "0 1px 2px rgba(0,0,0,0.05), 0 8px 24px -12px rgba(0,0,0,0.16)",
        "--blur": ("saturate(180%) blur(26px)", "none"),
        "--num-font": "ui-serif, 'New York', 'Times New Roman', serif",
    }
    DARK = {
        "--content": "#141416",
        "--sidebar": ("rgba(30,30,33,0.82)", "#1E1E21"),
        "--player": ("rgba(35,35,38,0.88)", "#232326"),
        "--pager": ("rgba(255,255,255,0.06)", "#2C2C30"),
        "--octa": "#232326",
        "--card": "#232326",
        "--ctrl": ("rgba(255,255,255,0.08)", "#2C2C30"),
        "--field": "rgba(255,255,255,0.07)",
        "--flyout": ("rgba(40,40,44,0.92)", "#28282C"),
        "--dialog": "#262629",
        "--subtle": "rgba(255,255,255,0.05)",
        "--subtle-sel": "rgba(255,255,255,0.09)",
        "--label": "#FFFFFF",
        "--label2": "#98989D",
        "--label3": "rgba(255,255,255,0.42)",
        "--hairline": "rgba(255,255,255,0.14)",
        "--stroke": "rgba(255,255,255,0.24)",
        "--seg": "rgba(255,255,255,0.12)",
        "--danger": "#FF6961",
        "--card-shadow": "0 1px 2px rgba(0,0,0,0.4), 0 8px 24px -12px rgba(0,0,0,0.6)",
        "--blur": ("saturate(180%) blur(26px)", "none"),
        "--num-font": "ui-serif, 'New York', 'Times New Roman', serif",
    }

    def btn(self, label, icon=None, kind="std", size="md", disabled=False):
        h, fs, pad = (30, 13, 16) if size == "md" else (26, 12, 12)
        style = {"primary": "background:var(--accent); color:var(--on-accent); box-shadow:0 1px 3px var(--accent-border);",
                 "flat": "color:var(--accent-fg);"}.get(kind, "background:var(--ctrl); border:1px solid var(--hairline); box-shadow:0 1px 2px rgba(0,0,0,0.06);")
        return (f'<div style="height:{h}px; padding:0 {pad}px; border-radius:999px; box-sizing:border-box; {style} font-size:{fs}px; font-weight:600; '
                f'display:flex; align-items:center; justify-content:center; gap:7px; white-space:nowrap; flex-shrink:0;{" opacity:0.45;" if disabled else ""}">'
                f'{svg(icon, 12) if icon else ""}{label}</div>')

    def icon_btn(self, icon, title, on=False, std=True, color=None):
        return (f'<div title="{title}" style="width:30px; height:30px; border-radius:999px; box-sizing:border-box; background:var(--ctrl); '
                f'border:1px solid var(--hairline); display:flex; align-items:center; justify-content:center; flex-shrink:0;{" color:var(--accent-fg);" if on else ""}" '
                f'style-hover="background:var(--subtle-sel);">{svg(icon, 14, color or "currentColor")}</div>')

    def chip(self, label, on=False, icon=None, menu=False):
        style = ("background:var(--accent); color:var(--on-accent); font-weight:600;" if on else
                 "background:var(--seg);" if menu else "color:var(--label2);")
        return (f'<div style="height:26px; padding:0 12px; border-radius:999px; box-sizing:border-box; {style} font-size:12px; display:flex; '
                f'align-items:center; gap:6px; flex-shrink:0;" style-hover="background:var(--subtle-sel);">{svg(icon, 11, sw=1.3) if icon else ""}{label}'
                f'{svg("chev_down", 10, sw=1.6) if menu else ""}</div>')

    def volume(self):
        return self.icon_btn("volume", "Volume")

    def sidebar(self, sel):
        def item(icon, label, count=None, icon_color="var(--accent-fg)"):
            on = sel == label
            style = " background:var(--accent); color:var(--on-accent); font-weight:600;" if on else ""
            cnt = (f'<div style="flex:1;"></div><div style="font-size:11.5px; font-variant-numeric:tabular-nums; opacity:{0.85 if on else 0.6};">{count}</div>'
                   if count is not None else "")
            return (f'<div style="display:flex; align-items:center; gap:9px; height:30px; padding:0 10px; border-radius:8px; font-size:13px; flex-shrink:0;'
                    f'{style}"{"" if on else " style-hover=" + chr(34) + "background:var(--subtle);" + chr(34)}>'
                    f'{svg(icon, 15, "currentColor" if on else icon_color)}<div>{label}</div>{cnt}</div>')
        lights = "".join(f'<div style="width:12px; height:12px; border-radius:50%; background:{c};"></div>' for c in ("#FF5F57", "#FEBC2E", "#28C840"))
        rows = [item("home", "Home"), item("person", "Reciters"), item("clock", "History"),
                '<div style="display:flex; align-items:center; padding:16px 10px 6px; font-size:11px; font-weight:600; color:var(--label2);">'
                f'<div style="flex:1;">Library</div><div title="New Collection">{svg("plus", 11, sw=1.5)}</div></div>',
                item("star_fill", "Favorites", FAVORITES_COUNT),
                '<div style="height:1px; margin:8px 10px; background:var(--hairline);"></div>']
        rows += [item("list", n, c) for n, c in COLLECTIONS]
        return (f'<div style="width:220px; flex-shrink:0; background:var(--sidebar); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur); '
                f'border-right:1px solid var(--hairline); display:flex; flex-direction:column; padding:0 10px; box-sizing:border-box;">'
                f'<div style="height:52px; display:flex; align-items:center; gap:8px; padding-left:8px; flex-shrink:0;">{lights}<div style="flex:1;"></div>'
                f'{self.icon_btn("sidebar", "Hide Sidebar")}</div><div style="display:flex; flex-direction:column; gap:2px;">{"".join(rows)}</div></div>')

    def search_field(self, text):
        return (f'<div style="width:220px; height:30px; padding:0 12px; border-radius:999px; box-sizing:border-box; background:var(--field); '
                f'border:1px solid var(--hairline); display:flex; align-items:center; gap:7px; flex-shrink:0;">{svg("search", 12, "var(--label2)", 1.4)}'
                f'<div style="font-size:12.5px; color:var(--label2);">{text}</div></div>')

    def frame(self, label, body, nav, title=None, back=None, search=None, queue=None, player="playing", extra="", search_bar=False):
        left = (self.icon_btn("chev_left", f"Back to {back} (⌘[)") if back else "") + (
            f'<div style="font-size:15px; font-weight:700;">{title}</div>' if title and not back else "")
        right = extra + (self.search_field(search) if search else "") + ("" if queue else self.icon_btn("queue", "Show Queue (⌥⌘Q)"))
        toolbar = (f'<div style="height:52px; flex-shrink:0; display:flex; align-items:center; gap:10px; padding:0 14px;">{left}<div style="flex:1;"></div>'
                   f'{right}</div>')
        main = (f'<div style="flex:1; min-width:0; display:flex; flex-direction:column; background:var(--content);">{toolbar}'
                f'<div style="flex:1; min-height:0; overflow:hidden; padding:8px 36px 0; display:flex; flex-direction:column; gap:18px;">{body}</div></div>')
        pane = (f'<div style="width:300px; flex-shrink:0; background:var(--sidebar); border-left:1px solid var(--hairline); overflow:hidden; display:flex; '
                f'flex-direction:column;"><div style="height:52px; display:flex; align-items:center; padding:0 14px; flex-shrink:0;">'
                f'{self.icon_btn("queue", "Hide Queue (⌥⌘Q)", on=True)}</div>{queue}</div>') if queue else ""
        return (f'<div data-screen-label="{label} — {self.suffix}" style="position:relative; width:1280px; height:800px; overflow:hidden; '
                f'border-radius:{self.WIN_R}px; background:var(--content); color:var(--label); display:flex; flex-direction:column; '
                f'box-shadow:inset 0 0 0 1px var(--hairline);"><div style="flex:1; min-height:0; display:flex;">{self.sidebar(nav)}{main}{pane}</div>'
                f'{self.player(player)}</div>')

    def dialog(self, title, field_label, value, placeholder, primary, primary_on):
        field = (f'<div style="font-size:13px; color:{"inherit" if value else "var(--label2)"};">{value or placeholder}</div>'
                 + ('<div style="width:1px; height:15px; background:var(--label); margin-left:1px;"></div>' if value else ""))
        return (f'<div style="width:300px; border-radius:16px; background:var(--dialog); flex-shrink:0; padding:20px; box-sizing:border-box; display:flex; '
                f'flex-direction:column; gap:12px; box-shadow:0 0 0 1px var(--hairline), 0 20px 50px rgba(0,0,0,0.25);">'
                f'<div style="font-size:13px; font-weight:700; text-align:center;">{title}</div>'
                f'<div title="{field_label}" style="height:26px; padding:0 8px; border-radius:6px; box-sizing:border-box; background:var(--card); '
                f'box-shadow:0 0 0 3px var(--accent-soft), inset 0 0 0 1px var(--accent); display:flex; align-items:center;">{field}</div>'
                f'<div style="display:flex; gap:8px; padding-top:4px;">'
                f'<div style="flex:1; display:flex;">{self.btn("Cancel").replace("flex-shrink:0;", "flex:1;")}</div>'
                f'<div style="flex:1; display:flex;">{self.btn(primary, kind="primary", disabled=not primary_on).replace("flex-shrink:0;", "flex:1;")}</div>'
                f'</div></div>')

    def infobar(self, title, msg, action):
        return (f'<div style="display:flex; align-items:center; gap:10px; padding:10px 12px; border-radius:10px; background:var(--seg); flex-shrink:0;">'
                f'{svg("offline", 15, "var(--label2)")}<div style="font-size:12.5px; flex:1;"><b>{title}</b> {msg}</div>{self.btn(action, size="sm")}</div>')


# ---------------------------------------------------------------- Windows (WinUI 3 / Fluent 2)

class Win(Platform):
    key, folder, short, suffix = "windows", "windows", "Windows", "WinUI 3"
    FONT = '"Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, sans-serif'
    BODY_BG = "#DDE1E8"
    SHEET_BG = "var(--mica-wall)"
    WIN_R, CARD_R, CTRL_R = 8, 8, 4
    FW, FW_TITLE, FW_ROW = 600, 600, 400
    H1 = 24
    ROW_H = (44, 52)
    SWITCH = (40, 20)
    STATUS_ICON, STATUS_TITLE = 32, 15
    MENU_ITEM_H = 30
    MENU_SURFACE = ("padding:4px; border-radius:8px; background:var(--flyout); border:1px solid var(--hairline); box-sizing:border-box; "
                    "box-shadow:0 8px 16px rgba(0,0,0,0.14);")
    MENU_SEP = '<div style="height:1px; margin:4px -4px; background:var(--hairline);"></div>'
    PLAYER_SURFACE = "background:var(--player); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur);"
    PLAY, PAGER_R = 36, 8
    GLASS_PROP = "mica"
    PROPS = {
        "appearance": {"editor": "enum", "options": ["Light", "Dark"], "default": "Light", "tsType": "string", "section": "Appearance"},
        "accent": {"editor": "enum", "options": ["System", "Green", "Gold"], "default": "Green", "tsType": "string", "section": "Appearance"},
        "mica": {"editor": "boolean", "default": True, "tsType": "boolean", "section": "Appearance"},
        "readerFont": {"editor": "enum", "options": ["Amiri Quran", "Scheherazade New"], "default": "Amiri Quran", "tsType": "string", "section": "Typography"},
    }
    ACCENTS = {"System": {"light": "#0067C0", "dark": "#60CDFF", "onLight": "#FFFFFF", "onDark": "#000000"},
               "Green": {"light": "#1B7A5A", "dark": "#3FBF8F", "onLight": "#FFFFFF", "onDark": "#062117"},
               "Gold": {"light": "#97762B", "dark": "#D8B463", "onLight": "#FFFFFF", "onDark": "#211705"}}
    LIGHT = {
        "--mica-wall": ("linear-gradient(160deg, #F4F2EE 0%, #EFF1F5 55%, #EAECEF 100%)", "#F3F3F3"),
        "--layer": ("rgba(255,255,255,0.72)", "#F9F9F9"),
        "--card": ("rgba(255,255,255,0.75)", "#FFFFFF"),
        "--player": ("rgba(249,249,249,0.86)", "#F3F3F3"),
        "--pager": "#FFFFFF",
        "--octa": "#F3F3F3",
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
        "--danger": "#C42B1C",
        "--caution-bg": "#FFF4CE",
        "--caution-fg": "#9D5D00",
        "--dialog": "#FFFFFF",
        "--dialog-foot": "#F3F3F3",
        "--num-font": "inherit",
    }
    DARK = {
        "--mica-wall": ("linear-gradient(160deg, #22201D 0%, #1D1F24 55%, #181A1E 100%)", "#202020"),
        "--layer": ("rgba(44,44,48,0.55)", "#272727"),
        "--card": ("rgba(255,255,255,0.055)", "#2D2D30"),
        "--player": ("rgba(39,39,43,0.88)", "#2B2B2E"),
        "--pager": "#2D2D30",
        "--octa": "#2B2B2E",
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
        "--danger": "#FF99A4",
        "--caution-bg": "#433519",
        "--caution-fg": "#FCE100",
        "--dialog": "#2B2B2B",
        "--dialog-foot": "#202020",
        "--num-font": "inherit",
    }

    def btn(self, label, icon=None, kind="std", size="md", disabled=False):
        h, fs, pad = (32, 13, 14) if size == "md" else (28, 12, 12)
        style = {"primary": "background:var(--accent); color:var(--on-accent); font-weight:600;", "flat": "color:var(--accent-fg); font-weight:600;"}.get(
            kind, "background:var(--ctrl); border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke);")
        return (f'<div style="height:{h}px; padding:0 {pad}px; border-radius:4px; box-sizing:border-box; {style} font-size:{fs}px; '
                f'display:flex; align-items:center; justify-content:center; gap:7px; white-space:nowrap; flex-shrink:0;{" opacity:0.4;" if disabled else ""}">'
                f'{svg(icon, 12) if icon else ""}{label}</div>')

    def icon_btn(self, icon, title, on=False, std=False, color=None):
        style = "background:var(--ctrl); border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke);" if std else (
            "background:var(--subtle-sel);" if on else "")
        return (f'<div title="{title}" style="width:32px; height:32px; border-radius:4px; box-sizing:border-box; {style} display:flex; align-items:center; '
                f'justify-content:center; flex-shrink:0;" style-hover="background:var(--subtle);">{svg(icon, 14, color or "currentColor")}</div>')

    def chip(self, label, on=False, icon=None, menu=False):
        style = "background:var(--accent); color:var(--on-accent); font-weight:600;" if on else "background:var(--ctrl); border:1px solid var(--hairline);"
        return (f'<div style="height:28px; padding:0 12px; border-radius:4px; box-sizing:border-box; {style} font-size:12px; display:flex; align-items:center; '
                f'gap:6px; flex-shrink:0;" style-hover="background:var(--subtle-sel);">{svg(icon, 11, sw=1.3) if icon else ""}{label}'
                f'{svg("chev_down", 10, sw=1.6) if menu else ""}</div>')

    def titlebar(self, back, crumb, search, queue):
        btn = lambda icon, title, extra="": (f'<div title="{title}" style="width:32px; height:28px; border-radius:4px; display:flex; align-items:center; '
                                             f'justify-content:center;{extra}" style-hover="background:var(--subtle);">{svg(icon, 13, sw=1.4)}</div>')
        crumb_html = f'<div style="font-size:12px; color:var(--label2); margin-left:8px;">{crumb}</div>' if crumb else ""
        caps = "".join(f'<div style="width:46px; display:flex; align-items:center; justify-content:center;">{svg(i, 10, sw=1.1)}</div>'
                       for i in ("minimize", "maximize", "close"))
        search_box = (f'<div style="display:flex; align-items:center; gap:8px; width:280px; height:30px; padding:0 10px; border-radius:4px; '
                      f'background:var(--ctrl); border:1px solid var(--hairline); border-bottom:1.5px solid var(--stroke); box-sizing:border-box;">'
                      f'<div style="font-size:12px; color:var(--label2); flex:1;">{search} (Ctrl+F)</div>{svg("search", 12, "var(--label2)", 1.4)}</div>')
        return (f'<div style="height:44px; flex-shrink:0; display:flex; align-items:center; padding:0 0 0 6px; gap:2px;">'
                f'{btn("menu", "Close Navigation")}{btn("arrow_back", f"Back to {back} (Alt+Left)" if back else "Back", "" if back else " opacity:0.35;")}'
                '<div style="width:16px; height:16px; border-radius:4px; background:#121214; display:flex; align-items:center; justify-content:center; '
                'margin-left:8px;"><div style="width:6px; height:6px; border-radius:50%; background:#E2C88E;"></div></div>'
                f'<div style="font-size:12px; margin-left:8px;">Tilawa</div>{crumb_html}<div style="flex:1;"></div>{search_box}<div style="flex:1;"></div>'
                f'{btn("queue", "Hide Queue" if queue else "Show Queue", " background:var(--subtle-sel); color:var(--accent-fg);" if queue else "")}'
                f'<div style="display:flex; height:44px; margin-left:8px;">{caps}</div></div>')

    def nav_item(self, icon, label, sel, count=None, icon_color=None):
        bar = '<div style="position:absolute; left:0; width:3px; height:16px; border-radius:2px; background:var(--accent);"></div>' if sel else ""
        cnt = (f'<div style="flex:1;"></div><div style="font-size:11px; color:var(--label2); font-variant-numeric:tabular-nums;">{count}</div>'
               if count is not None else "")
        return (f'<div style="position:relative; display:flex; align-items:center; gap:12px; height:36px; padding:0 12px; border-radius:4px; '
                f'flex-shrink:0;{" background:var(--subtle-sel);" if sel else ""}"{"" if sel else " style-hover=" + chr(34) + "background:var(--subtle);" + chr(34)}>'
                f'{bar}{svg(icon, 15, icon_color or "currentColor")}<div style="font-size:13.5px;">{label}</div>{cnt}</div>')

    def nav(self, sel):
        items = [self.nav_item(i, l, sel == l) for i, l in (("home", "Home"), ("person", "Reciters"), ("clock", "History"))]
        items.append('<div style="display:flex; align-items:center; padding:14px 12px 6px;"><div style="font-size:11.5px; color:var(--label2);">'
                     'Library</div><div style="flex:1;"></div><div title="New Collection" style="color:var(--accent-fg);">'
                     f'{svg("plus", 11, sw=1.5)}</div></div>')
        items.append(self.nav_item("star_fill", "Favorites", sel == "Favorites", FAVORITES_COUNT, icon_color="var(--accent-fg)"))
        items.append('<div style="height:1px; margin:6px 4px; background:var(--hairline);"></div>')
        items += [self.nav_item("list", n, sel == n, c) for n, c in COLLECTIONS]
        items.append('<div style="flex:1;"></div>')
        items.append(self.nav_item("gear", "Settings", sel == "Settings"))
        return (f'<div style="width:240px; flex-shrink:0; padding:4px 6px 12px; display:flex; flex-direction:column; gap:2px; box-sizing:border-box;">'
                f'{"".join(items)}</div>')

    def frame(self, label, body, nav, title=None, back=None, search=None, queue=None, player="playing", extra="", search_bar=False):
        content = (f'<div style="flex:1; min-width:0; border-top-left-radius:8px; background:var(--layer); border-top:1px solid var(--hairline); '
                   f'border-left:1px solid var(--hairline); overflow:hidden; padding:24px 32px; display:flex; flex-direction:column; gap:18px;">{body}</div>')
        pane = (f'<div style="width:330px; flex-shrink:0; background:var(--layer); border-top:1px solid var(--hairline); border-left:1px solid var(--hairline); '
                f'overflow:hidden; display:flex; flex-direction:column; padding-top:6px;">{queue}</div>') if queue else ""
        crumb = None if nav == "Home" and not back else (title or nav)
        return (f'<div data-screen-label="{label} — {self.suffix}" style="position:relative; width:1280px; height:800px; overflow:hidden; border-radius:8px; '
                f'background:var(--mica-wall); color:var(--label); display:flex; flex-direction:column;">'
                f'{self.titlebar(back, crumb, search or "Search reciters", bool(queue))}<div style="flex:1; min-height:0; display:flex;">{self.nav(nav)}{content}{pane}</div>'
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
    WIN_R, CARD_R, CTRL_R = 12, 12, 6
    FW, FW_TITLE, FW_ROW = 700, 700, 600
    H1 = 20
    ROW_H = (50, 56)
    SWITCH = (42, 24)
    STATUS_ICON, STATUS_TITLE = 40, 17
    MENU_ITEM_H = 32
    MENU_SURFACE = ("padding:6px; border-radius:12px; background:var(--popover); border:1px solid var(--hairline); box-sizing:border-box; "
                    "box-shadow:0 1px 3px rgba(0,0,0,0.16), 0 6px 18px rgba(0,0,0,0.14);")
    MENU_SEP = '<div style="height:1px; margin:6px 0; background:var(--hairline);"></div>'
    PLAYER_SURFACE = "background:var(--player-bg);"
    PLAY, PAGER_R = 38, 24
    GLASS_PROP = None
    PROPS = {k: v for k, v in Win.PROPS.items() if k != "mica"}
    ACCENTS = {"System": {"light": "#3584E4", "dark": "#3584E4", "darkFg": "#78AEED", "onLight": "#FFFFFF", "onDark": "#FFFFFF"},
               "Green": {"light": "#1B7A5A", "dark": "#3FBF8F", "darkFg": "#3FBF8F", "onLight": "#FFFFFF", "onDark": "#062117"},
               "Gold": {"light": "#97762B", "dark": "#D8B463", "darkFg": "#D8B463", "onLight": "#FFFFFF", "onDark": "#211705"}}
    LIGHT = {
        "--win-bg": "#FAFAFA",
        "--view-bg": "#FAFAFA",
        "--sidebar-bg": "#EBEBEB",
        "--header-bg": "#FAFAFA",
        "--card": "#FFFFFF",
        "--player-bg": "#FFFFFF",
        "--pager": "#FFFFFF",
        "--octa": "#FFFFFF",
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
        "--danger": "#C01C28",
        "--num-font": "inherit",
    }
    DARK = {
        "--win-bg": "#222226",
        "--view-bg": "#1D1D20",
        "--sidebar-bg": "#2E2E32",
        "--header-bg": "#1D1D20",
        "--card": "#303035",
        "--player-bg": "#2A2A2E",
        "--pager": "#303035",
        "--octa": "#2A2A2E",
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
        "--danger": "#FF938C",
        "--num-font": "inherit",
    }

    def btn(self, label, icon=None, kind="std", size="md", disabled=False):
        h, fs, pad = (34, 13, 18) if size == "md" else (30, 12, 14)
        style = {"primary": "background:var(--accent); color:var(--on-accent);", "flat": "color:var(--accent-fg);"}.get(kind, "background:var(--ctrl);")
        return (f'<div style="height:{h}px; padding:0 {pad}px; border-radius:{6 if kind == "flat" else 999}px; box-sizing:border-box; {style} font-size:{fs}px; '
                f'font-weight:700; display:flex; align-items:center; justify-content:center; gap:7px; white-space:nowrap; flex-shrink:0;'
                f'{" opacity:0.5;" if disabled else ""}">{svg(icon, 12) if icon else ""}{label}</div>')

    def icon_btn(self, icon, title, on=False, std=False, color=None):
        style = "background:var(--ctrl);" if std else ("background:var(--subtle-sel);" if on else "")
        size = 34 if std else 32
        return (f'<div title="{title}" style="width:{size}px; height:{size}px; border-radius:{999 if std else 6}px; {style} display:flex; '
                f'align-items:center; justify-content:center; flex-shrink:0;" style-hover="background:var(--subtle);">{svg(icon, 14, color or "currentColor")}</div>')

    def chip(self, label, on=False, icon=None, menu=False):
        style = "background:var(--accent); color:var(--on-accent); font-weight:700;" if on else "background:var(--ctrl);"
        return (f'<div style="height:28px; padding:0 14px; border-radius:999px; {style} font-size:12px; display:flex; align-items:center; gap:6px; '
                f'box-sizing:border-box; flex-shrink:0;">{svg(icon, 11, sw=1.3) if icon else ""}{label}{svg("chev_down", 10, sw=1.6) if menu else ""}</div>')

    def combo(self, value, width=None):
        return (f'<div style="display:flex; align-items:center; gap:8px; font-size:13px; color:var(--label2); flex-shrink:0;">{value}'
                f'{svg("chev_down", 12, "var(--label2)")}</div>')

    def sidebar(self, sel):
        def item(icon, label, count=None, menu=False):
            on = sel == label
            cnt = (f'<div style="flex:1;"></div><div style="font-size:11.5px; color:var(--label2); font-variant-numeric:tabular-nums;">{count}</div>'
                   if count is not None else "")
            more = f'<div style="margin-left:6px; color:var(--label2); display:flex;">{svg("more_v", 13)}</div>' if menu else ""
            return (f'<div style="display:flex; align-items:center; gap:10px; height:36px; padding:0 10px; border-radius:6px; flex-shrink:0;'
                    f'{" background:var(--subtle-sel); font-weight:700;" if on else ""}"{"" if on else " style-hover=" + chr(34) + "background:var(--subtle);" + chr(34)}>'
                    f'{svg(icon, 14)}<div style="font-size:13px;">{label}</div>{cnt}{more}</div>')
        rows = [item("home", "Home"), item("person", "Reciters"), item("clock", "History"),
                '<div style="display:flex; align-items:center; padding:14px 10px 6px;"><div style="font-size:12px; font-weight:700;">Library</div>'
                f'<div style="flex:1;"></div><div title="New Collection">{svg("plus", 12, sw=1.5)}</div></div>',
                item("star_fill", "Favorites", FAVORITES_COUNT),
                '<div style="height:1px; margin:6px 10px; background:var(--hairline);"></div>']
        rows += [item("list", n, c, menu=True) for n, c in COLLECTIONS]
        return (f'<div style="width:240px; flex-shrink:0; background:var(--sidebar-bg); border-right:1px solid var(--hairline); display:flex; flex-direction:column;">'
                f'<div style="height:46px; padding:0 8px; display:flex; align-items:center; flex-shrink:0;">'
                f'<div title="Main Menu (F10)" style="width:32px; height:32px; border-radius:6px; display:flex; align-items:center; justify-content:center;">'
                f'{svg("menu", 15)}</div><div style="flex:1; text-align:center; font-size:14px; font-weight:700; padding-right:32px;">Tilawa</div></div>'
                f'<div style="padding:4px 10px; display:flex; flex-direction:column; gap:2px; flex:1;">{"".join(rows)}</div></div>')

    def headerbar(self, title, back, search_on, queue, extra):
        left = (f'<div title="Back to {back} (Alt+Left)" style="width:32px; height:32px; border-radius:6px; display:flex; align-items:center; justify-content:center;">'
                f'{svg("chev_left", 16, sw=1.8)}</div>') if back else ""
        controls = "".join(f'<div style="width:24px; height:24px; border-radius:999px; background:var(--ctrl); display:flex; align-items:center; '
                           f'justify-content:center; margin-left:8px;">{svg(i, 10, sw=1.5)}</div>' for i in ("minimize", "maximize", "close"))
        return (f'<div style="height:46px; flex-shrink:0; box-sizing:border-box; background:var(--header-bg); padding:0 8px; display:flex; align-items:center; gap:4px;">'
                f'<div style="width:240px; display:flex; align-items:center; gap:4px;">{left}</div>'
                f'<div style="flex:1; text-align:center; font-size:14px; font-weight:700; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">{title}</div>'
                f'<div style="width:240px; display:flex; align-items:center; justify-content:flex-end; gap:4px;">{extra}'
                f'{self.icon_btn("search", "Search (Ctrl+F)", on=search_on)}{self.icon_btn("queue", "Hide Queue" if queue else "Show Queue", on=queue)}'
                f'{controls}</div></div>')

    def frame(self, label, body, nav, title=None, back=None, search=None, queue=None, player="playing", extra="", search_bar=False):
        bar = (f'<div style="padding:4px 32px 10px; background:var(--header-bg); display:flex; justify-content:center; flex-shrink:0;">'
               f'<div style="width:420px; height:32px; padding:0 12px; border-radius:8px; background:var(--ctrl); display:flex; align-items:center; gap:8px; '
               f'box-sizing:border-box;">{svg("search", 13, "var(--label2)", 1.4)}<div style="font-size:12.5px; color:var(--label2);">{search}…</div></div></div>'
               ) if search_bar else ""
        pane = (f'<div style="width:320px; flex-shrink:0; background:var(--sidebar-bg); border-left:1px solid var(--hairline); overflow:hidden; display:flex; '
                f'flex-direction:column; padding-top:8px;">{queue}</div>') if queue else ""
        main = (f'<div style="flex:1; min-width:0; background:var(--view-bg); display:flex; flex-direction:column;">'
                f'{self.headerbar(title or nav, back, search_bar, bool(queue), extra)}{bar}<div style="flex:1; min-height:0; display:flex;">'
                f'<div style="flex:1; min-width:0; overflow:hidden; padding:18px 32px; display:flex; flex-direction:column; gap:18px;">{body}</div>{pane}</div></div>')
        return (f'<div data-screen-label="{label} — {self.suffix}" style="position:relative; width:1280px; height:800px; overflow:hidden; border-radius:12px; '
                f'background:var(--win-bg); color:var(--label); border:1px solid var(--hairline); box-sizing:border-box; display:flex; flex-direction:column;">'
                f'<div style="flex:1; min-height:0; display:flex;">{self.sidebar(nav)}{main}</div>{self.player(player)}</div>')

    def dialog(self, title, field_label, value, placeholder, primary, primary_on):
        field = (f'<div style="font-size:13px; color:{"inherit" if value else "var(--label2)"};">{value or placeholder}</div>'
                 + ('<div style="width:1px; height:15px; background:var(--label); margin-left:1px;"></div>' if value else ""))
        return (f'<div style="width:360px; border-radius:14px; background:var(--dialog); flex-shrink:0; padding:24px 24px 18px; box-sizing:border-box; '
                f'display:flex; flex-direction:column; align-items:center; gap:14px; box-shadow:0 2px 6px rgba(0,0,0,0.12), 0 12px 32px rgba(0,0,0,0.22);">'
                f'<div style="font-size:17px; font-weight:800;">{title}</div>'
                f'<div title="{field_label}" style="width:100%; height:36px; padding:0 12px; border-radius:6px; box-sizing:border-box; background:var(--ctrl); '
                f'box-shadow:0 0 0 2px var(--accent-soft); display:flex; align-items:center;">{field}</div>'
                f'<div style="display:flex; gap:12px; width:100%; padding-top:6px;">'
                f'<div style="flex:1; display:flex;">{self.btn("Cancel").replace("flex-shrink:0;", "flex:1;")}</div>'
                f'<div style="flex:1; display:flex;">{self.btn(primary, kind="primary", disabled=not primary_on).replace("flex-shrink:0;", "flex:1;")}</div>'
                f'</div></div>')

    def infobar(self, title, msg, action):
        return (f'<div style="display:flex; align-items:center; justify-content:center; gap:12px; padding:8px 12px; background:var(--accent-soft); '
                f'border-radius:8px; flex-shrink:0;"><div style="font-size:12.5px;"><b>{title}</b> — {msg}</div>{self.btn(action, size="sm")}</div>')


# ---------------------------------------------------------------- shared screen parts

def surah_list(P, times, rows, active=None, starred=()):
    out = []
    for i in range(rows):
        n = i + 1
        _, _, ayat = SURAHS[n]
        on = n == active
        cells = (P.star_cell(n in starred) + P.number_tile(n, playing=on) + P.surah_cell(n, active=on)
                 + P.col(f"{ayat} āyāt", 64) + P.col(times[i], 58) + P.more_cell())
        out.append(P.row(cells, active=on, last=i == rows - 1))
    return P.list_card(out)


def reciter_page(P, r, times, tabs, chips, rows, cover_h, active=None, starred=()):
    """The reciter page: calligraphic cover, actions, one tab per riwayah, and every surah of the open recording inline."""
    hero = (f'<div style="display:flex; flex-direction:column; align-items:center; gap:12px; flex-shrink:0;">'
            f'{P.art(reciter_ink(r.art, round(cover_h * 0.56)), "100%", f"{cover_h}px", P.CARD_R)}'
            f'<div style="font-size:26px; font-weight:{P.FW_TITLE}; letter-spacing:-0.01em;">{r.en}</div>'
            f'<div style="display:flex; align-items:center; gap:8px;">{P.icon_btn("star_fill", "Remove from Favorites", std=True, color="var(--accent-fg)")}'
            f'{P.btn("Start", "play", "primary")}{dimmed(P.icon_btn("download", "Download", std=True))}</div></div>')
    tab_html = "".join(
        f'<div style="padding:6px 14px 8px; display:flex; flex-direction:column; line-height:1.35; margin-bottom:-1px;'
        f'{" border-bottom:2px solid var(--accent);" if on else " color:var(--label2);"}"><div style="font-size:13px; font-weight:{P.FW_TITLE};">{t}</div>'
        f'<div style="font-size:11px; color:var(--label2);">{sub}</div></div>' for t, sub, on in tabs)
    bar = f'<div role="tablist" style="display:flex; border-bottom:1px solid var(--hairline); flex-shrink:0;">{tab_html}</div>'
    chip_row = (f'<div style="display:flex; gap:6px; flex-shrink:0;">{"".join(P.chip(c, on) for c, on in chips)}</div>') if chips else ""
    summary = (f'<div style="display:flex; align-items:center; gap:8px; flex-shrink:0;">{P.tag("Default")}'
               f'<div style="font-size:12px; color:var(--label2);">Murattal · 114 surahs</div><div style="flex:1;"></div>{P.tag("Verse Sync", icon="sync")}</div>')
    panel = f'<div style="display:flex; flex-direction:column; gap:12px; flex-shrink:0;">{bar}{chip_row}{summary}{surah_list(P, times, rows, active, starred)}</div>'
    return hero + panel


def queue_pane(P):
    pad = "8px 16px 6px"
    sub = "Saad Al-Ghamdi · Murattal"
    now = P.row(P.number_tile(2, playing=True) + P.surah_cell(2, sub, active=True) + P.col(GHAMDI_TIMES[1], 52), active=True, two=True, last=True)
    rows = [P.row(P.grip_cell() + P.number_tile(n) + P.surah_cell(n, sub) + P.col(GHAMDI_TIMES[n - 1], 46) + P.more_cell(), two=True)
            for n in range(3, 13)]
    label = lambda t, trailing="": (f'<div style="display:flex; align-items:center; padding:{pad}; flex-shrink:0;"><div style="font-size:13px; '
                                    f'font-weight:{P.FW_TITLE};">{t}</div><div style="flex:1;"></div>{trailing}</div>')
    return (label("Listening Now") + f'<div style="margin:0 8px; border-radius:{P.CARD_R}px; overflow:hidden; flex-shrink:0;">{now}</div>'
            + label('Up Next <span style="font-weight:400; color:var(--label2); font-size:12px; margin-left:6px;">112</span>', P.btn("Clear", kind="flat", size="sm"))
            + f'<div style="display:flex; flex-direction:column; margin:0 8px;">{"".join(rows)}</div>')


def collection_hero(P, tile, kicker, title, meta, actions):
    return (f'<div style="display:flex; align-items:center; gap:22px; flex-shrink:0;">{tile}'
            f'<div style="display:flex; flex-direction:column; gap:7px;">{P.kicker(kicker)}'
            f'<div style="font-size:28px; font-weight:{P.FW_TITLE}; letter-spacing:-0.02em;">{title}</div>'
            f'<div style="font-size:12.5px; color:var(--label2);">{meta}</div>'
            f'<div style="display:flex; align-items:center; gap:8px; padding-top:4px;">{actions}</div></div></div>')


def recitation_row(P, n, reciter, recording, time, star, active=False, added=None, last=False, grip=True):
    _, _, ayat = SURAHS[n]
    cells = ((P.grip_cell() if grip else "") + P.star_cell(star) + P.number_tile(n, playing=active) + P.surah_cell(n, active=active, width=200)
             + P.col(reciter, None, "var(--label)", "left") + P.col("Ḥafṣ", 44, align="left") + P.col(recording, 72, align="left")
             + P.col(f"{ayat} āyāt", 60) + P.col(time, 54) + (P.col(added, 76) if added else "") + P.more_cell())
    return P.row(cells, active=active, last=last)


# ---------------------------------------------------------------- screens

def continue_card(P):
    mac = P.key == "macos"
    left = "Āyah 172 of 286 · 57:50 left"
    resume = (f'<div style="display:flex; align-items:center; gap:18px; padding:14px 16px;">{P.surah_art(2, 72)}'
              f'<div style="flex:1; min-width:0; display:flex; flex-direction:column; gap:3px;">{"" if mac else P.kicker("Continue listening")}'
              f'<div style="display:flex; align-items:baseline; gap:8px;"><span style="font-size:17px; font-weight:{P.FW_TITLE};">Al-Baqarah</span>'
              f'{P.arabic("البقرة", 16)}{P.tag("Sync", icon="sync")}</div>'
              f'<div style="font-size:12.5px; color:var(--label2);">Saad Al-Ghamdi · Murattal · Ḥafṣ</div>'
              f'<div style="font-size:12px; {"color:var(--label2);" if mac else "font-weight:600; color:var(--accent-fg);"}">{left}</div></div>'
              f'{P.btn("Pause", "pause", "primary")}{P.more_cell()}</div>')
    return P.card(resume)


def history_rows(P, items):
    mac = P.key == "macos"
    rows = []
    for i, (n, sub, heard, dur, pct, when, star) in enumerate(items):
        progress = (f'<div title="Listened" style="width:130px; flex-shrink:0; display:flex; flex-direction:column; align-items:center; gap:4px;">'
                    f'<div style="font-size:11.5px; font-variant-numeric:tabular-nums; color:var(--label2);">{heard} / {dur}</div>'
                    f'<div style="width:100%; height:3px; border-radius:2px; background:var(--seg);"><div style="width:{pct}%; height:3px; '
                    f'border-radius:2px; background:var(--accent);"></div></div></div>')
        riwayah = P.tag("Ḥafṣ", "neutral") if P.key == "windows" else P.col("Ḥafṣ", 44, align="left")
        cells = (P.star_cell(star) + P.number_tile(n) + P.surah_cell(n, sub) + riwayah + progress + P.col(when, 76)
                 + P.remove_cell("Remove from History") + (P.more_cell() if P.key == "windows" else ""))
        rows.append(P.row(cells, last=i == len(items) - 1, two=True, plain=mac))
    return "".join(rows) if mac else P.list_card(rows)


def favorite_reciter_cards(P, reciters):
    cards = "".join(
        P.card(f'<div style="display:flex; align-items:center; gap:12px; padding:10px 14px;">'
               f'{P.art(reciter_ink(r.art, 13), "44px", "44px", P.CTRL_R + 2)}'
               f'<div style="flex:1; min-width:0; line-height:1.35;"><div style="font-size:13.5px; font-weight:{P.FW_TITLE};">{r.en}</div>'
               f'<div style="font-size:11.5px; color:var(--label2);">{r.styles}</div></div>{P.star_cell(True)}</div>')
        for r in reciters)
    return f'<div style="display:grid; grid-template-columns:repeat(2, minmax(0,1fr)); gap:12px;">{cards}</div>'


def s_home(P):
    """Continue listening, Recently played, Favorites (surahs, then reciters), then Featured reciters, as on the phones."""
    def see_all(name):
        return f'<div title="{name}" style="font-size:12.5px; color:var(--accent-fg);">See All</div>'

    def group(*parts):
        return f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{"".join(parts)}</div>'

    surahs = [recitation_row(P, n, rec, style, time, True, last=i == 2, grip=False) for i, (n, rec, style, time, _) in enumerate(FAVORITES[:3])]
    body = ((P.heading("Continue listening") if P.key == "macos" else "") + continue_card(P)
            + group(P.heading("Recently played", trailing=see_all("Show History")), history_rows(P, HISTORY[0][1]))
            + group(P.heading("Favorites", trailing=see_all("Show Favorites")), P.section("Surahs", str(len(FAVORITES))),
                    P.list_card(surahs), P.section("Reciters", "2"), favorite_reciter_cards(P, (GHAMDI, BASIT)))
            + P.heading("Featured reciters", "10") + P.grid(P.reciter_card(r, "fav" if r.fav else None) for r in RECITERS))
    return P.frame("Home", body, "Home", title="Home")


def s_reciters(P):
    row1 = P.chip("All riwayat", True) + "".join(P.chip(x) for x in ("Ḥafṣ", "Warsh", "Qālūn", "Al-Dūrī")) + P.chip("More", menu=True)
    row2 = (P.chip("All recordings", True) + "".join(P.chip(x) for x in ("Murattal", "Mujawwad", "Muʿallim")) + P.chip("More", menu=True)
            + '<div style="width:1px; height:18px; margin:0 4px; background:var(--hairline);"></div>' + P.chip("Verse Sync", icon="sync")
            + '<div title="Clear filters" style="padding:0 8px; font-size:12px; color:var(--accent-fg);">Clear</div>')
    chips = (f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;"><div style="display:flex; flex-wrap:wrap; gap:6px; align-items:center;">{row1}</div>'
             f'<div style="display:flex; flex-wrap:wrap; gap:6px; align-items:center;">{row2}</div></div>')
    body = P.heading("All reciters", "245 of 245") + chips + P.grid(P.reciter_card(r, "fav" if r.fav else None) for r in RECITERS[:8])
    return P.frame("Reciters", body, "Reciters", title="Reciters", search="Search reciters", search_bar=True)


def s_reciter_detail(P):
    body = reciter_page(P, BASIT, BASIT_TIMES, [("Ḥafṣ", "ʿan ʿĀṣim", True), ("Warsh", "ʿan Nāfiʿ", False)],
                        [("Murattal", True), ("Mujawwad", False)], 10, 150, starred=(1,))
    return P.frame("Reciter", body, "Reciters", title=BASIT.en, back="Reciters", search="Find surah")


def s_queue(P):
    body = reciter_page(P, GHAMDI, GHAMDI_TIMES, [("Ḥafṣ", "ʿan ʿĀṣim", True)], None, 8, 130, active=2, starred=(2,))
    return P.frame("Queue panel", body, "Home", title=GHAMDI.en, back="Home", search="Find surah", queue=queue_pane(P))


def s_history(P):
    mac = P.key == "macos"
    clear = P.btn("Clear History", size="sm")
    body = (P.heading("Continue listening") + continue_card(P) + P.heading("History", "10 sessions")) if mac else (
        P.heading("History", "10 sessions", clear) + continue_card(P))
    for day, items in HISTORY:
        body += f'<div style="display:flex; flex-direction:column; gap:6px; flex-shrink:0;">{P.group_label(day)}{history_rows(P, items)}</div>'
    return P.frame("History", body, "History", title="History", search="Search history", extra=clear if mac else "")


def s_favorites(P):
    linux = P.key == "linux"
    tile = P.ornament_tile(svg("star_fill", 44, "var(--orn-b)" if linux else "var(--accent-fg)"),
                           surface="var(--orn-s)" if linux else "var(--accent-soft)", ink="var(--orn-b)" if linux else "var(--accent-fg)")
    hero = collection_hero(P, tile, "Pinned collection", "Favorites", "9 recitations · 8 reciters",
                           P.btn("Play All", "play", "primary") + dimmed(P.icon_btn("download", "Download", std=True)))
    rows = [recitation_row(P, n, rec, style, time, True, active=i == 0, added=added, last=i == len(FAVORITES) - 1)
            for i, (n, rec, style, time, added) in enumerate(FAVORITES)]
    body = (hero + f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{P.section("Reciters", "2")}'
            f'{favorite_reciter_cards(P, (GHAMDI, BASIT))}</div>'
            f'<div style="display:flex; flex-direction:column; gap:8px; flex-shrink:0;">{P.section("Recitations", "9")}{P.list_card(rows)}</div>')
    return P.frame("Favorites", body, "Favorites", title="Favorites", search="Search favorites")


def s_collection(P):
    more = P.icon_btn("more_v" if P.key == "linux" else "more_h", "Collection actions", std=P.key == "windows")
    actions = P.btn("Play All", "play", "primary") + dimmed(P.icon_btn("download", "Download", std=True)) + (more if P.key == "windows" else "")
    hero = collection_hero(P, P.ornament_tile(svg("stack", 40, "var(--orn-b)", 1.2)), "Collection", "Night Recitation",
                           "10 recitations · 10 reciters · updated 5 hours ago", actions)
    rows = [recitation_row(P, n, rec, style, time, star, last=i == len(NIGHT) - 1) for i, (n, rec, style, time, star) in enumerate(NIGHT)]
    extra = "" if P.key == "windows" else more
    return P.frame("Collection — Night Recitation", hero + P.list_card(rows), "Night Recitation", title="Night Recitation",
                   search="Filter in collection", extra=extra)


def swatches(P, size=28):
    out = []
    for name, color in zip(("System", "Green", "Gold"), SWATCHES[P.key]):
        on = name == "Green"
        ring = f"outline:2px solid {color}; outline-offset:2px;" if on else ""
        check = f'<div style="width:{size // 3}px; height:{size // 3}px; border-radius:50%; background:#FFFFFF;"></div>' if on else ""
        out.append(f'<div title="{name} accent" style="display:flex; flex-direction:column; align-items:center; gap:6px;"><div style="width:{size}px; '
                   f'height:{size}px; border-radius:999px; background:{color}; {ring} display:flex; align-items:center; justify-content:center;">{check}</div>'
                   f'<div style="font-size:11px; color:{"var(--label)" if on else "var(--label2)"};">{name}</div></div>')
    return f'<div role="radiogroup" style="display:flex; gap:16px;">{"".join(out)}</div>'


def s_settings(P):
    privacy_note = "Crash reports and anonymous launch counts, with your {} version. Never what you listen to or search for."
    if P.key == "macos":
        seg = "".join(f'<div style="padding:0 12px; height:22px; display:flex; align-items:center; font-size:12px; border-radius:5px;'
                      f'{" background:var(--card); box-shadow:0 1px 2px rgba(0,0,0,0.15);" if n == "System" else ""}">{n}</div>' for n in ("System", "Light", "Dark"))

        def group(rows, header=None, footer=None):
            inner = "".join(f'<div style="display:flex; align-items:center; gap:12px; min-height:40px; padding:6px 12px; box-sizing:border-box;'
                            f'{"" if i == len(rows) - 1 else " border-bottom:1px solid var(--hairline);"}"><div style="flex:1; font-size:13px;">{t}</div>{c}</div>'
                            for i, (t, c) in enumerate(rows))
            head = f'<div style="font-size:13px; font-weight:700; padding:8px 4px 6px;">{header}</div>' if header else ""
            foot = f'<div style="font-size:11px; color:var(--label2); padding:6px 4px 0; line-height:1.4;">{footer}</div>' if footer else ""
            return f'<div>{head}<div style="border-radius:10px; background:var(--card); border:1px solid var(--hairline);">{inner}</div>{foot}</div>'
        popup = (f'<div style="display:flex; align-items:center; gap:6px; height:22px; padding:0 6px 0 10px; border-radius:6px; background:var(--ctrl); '
                 f'border:1px solid var(--hairline); font-size:12.5px;">System{svg("updown", 10, "var(--label2)", 1.4)}</div>')
        lights = "".join(f'<div style="width:12px; height:12px; border-radius:50%; background:{c};"></div>' for c in ("#FF5F57", "#FEBC2E", "#28C840"))
        inner = (f'<div style="height:64px; display:flex; align-items:center; padding:0 16px; position:relative;"><div style="display:flex; gap:8px;">{lights}</div>'
                 f'<div style="position:absolute; left:50%; transform:translateX(-50%); display:flex; flex-direction:column; align-items:center; gap:2px; '
                 f'padding:6px 12px; border-radius:8px; background:var(--subtle-sel); color:var(--accent-fg);">{svg("gear", 18)}'
                 f'<div style="font-size:11px; font-weight:600;">General</div></div></div>'
                 f'<div style="padding:4px 20px 20px; display:flex; flex-direction:column; gap:14px;">'
                 + group([("Language", popup)])
                 + group([("Appearance", f'<div style="display:flex; padding:2px; border-radius:7px; background:var(--seg);">{seg}</div>'),
                          ("Accent color", swatches(P, 18))])
                 + group([("Automatically check for updates", P.switch()), ("", P.btn("Check for Updates…", size="sm"))], "Updates")
                 + group([("Share crash reports", P.switch(False))], "Privacy", privacy_note.format("Mac’s model and macOS"))
                 + "</div>")
        window = (f'<div data-screen-label="Settings — General — {P.suffix}" style="width:480px; height:560px; overflow:hidden; border-radius:{P.WIN_R}px; '
                  f'background:var(--dialog); color:var(--label); box-shadow:inset 0 0 0 1px var(--hairline);">{inner}</div>')
        return "Settings-General", "Settings — General (⌘,)", 480, 560, window

    if P.key == "windows":
        def setting(icon, title, desc, control):
            return P.card(f'<div style="display:flex; align-items:center; gap:16px; padding:12px 18px; min-height:64px; box-sizing:border-box;">'
                          f'{svg(icon, 18, "var(--label)")}<div style="flex:1;"><div style="font-size:13.5px;">{title}</div>'
                          f'<div style="font-size:12px; color:var(--label2);">{desc}</div></div>{control}</div>')
        head = lambda t: f'<div style="font-size:14px; font-weight:600; flex-shrink:0; padding-top:6px;">{t}</div>'
        stack = lambda *cards: f'<div style="display:flex; flex-direction:column; gap:4px; flex-shrink:0;">{"".join(cards)}</div>'
        body = (P.heading("Settings") + head("Appearance")
                + stack(setting("theme", "App theme", "System follows your Windows setting. Light and Dark apply at once.", P.combo("System")),
                        setting("palette", "Accent color", "Buttons, the selected item and the player. System uses your Windows accent.", swatches(P)),
                        setting("globe", "Language", "Tilawa changes language when it opens again.", P.combo("System")))
                + head("Updates")
                + stack(setting("refresh", "Check for updates automatically", "Tilawa checks once a day and asks before installing.", P.switch()),
                        setting("refresh", "App updates", "Version 0.2.0", P.btn("Check for Updates")))
                + head("Privacy")
                + stack(setting("shield", "Share crash reports", privacy_note.format("Windows"), P.switch(False))))
        return "Settings-General", "Settings — General", 1280, 800, P.frame("Settings — General", body, "Settings")

    def prow(title, control, sub=None, last=False):
        subtitle = f'<div style="font-size:12px; color:var(--label2);">{sub}</div>' if sub else ""
        return (f'<div style="display:flex; align-items:center; gap:16px; min-height:52px; padding:8px 14px; box-sizing:border-box;'
                f'{"" if last else " border-bottom:1px solid var(--hairline);"}"><div style="flex:1;"><div style="font-size:13.5px;">{title}</div>'
                f'{subtitle}</div>{control}</div>')
    group = lambda title, rows: (f'<div style="display:flex; flex-direction:column; gap:8px;"><div style="font-size:13px; font-weight:700;">{title}</div>'
                                 f'{P.list_card(rows)}</div>')
    inner = (f'<div style="height:46px; display:flex; align-items:center; padding:0 10px;"><div style="width:30px;"></div>'
             f'<div style="flex:1; text-align:center; font-size:14px; font-weight:700;">Preferences</div><div title="Close" style="width:24px; height:24px; '
             f'border-radius:999px; background:var(--ctrl); display:flex; align-items:center; justify-content:center;">{svg("close", 10, sw=1.6)}</div></div>'
             f'<div style="padding:16px 40px 24px; display:flex; flex-direction:column; gap:20px;">'
             + group("Appearance", [prow("Style", P.combo("System")), prow("Accent Color", P.combo("Green"), last=True)])
             + group("Language", [prow("Language", P.combo("System"), "Tilawa changes language when it opens again.", last=True)])
             + group("Privacy", [prow("Share crash reports", P.switch(False), privacy_note.format("Linux"), last=True)])
             + "</div>")
    dialog = (f'<div data-screen-label="Preferences — {P.suffix}" style="width:640px; height:520px; overflow:hidden; border-radius:12px; background:var(--win-bg); '
              f'color:var(--label); border:1px solid var(--hairline); box-sizing:border-box; display:flex; flex-direction:column;">{inner}</div>')
    return "Settings-General", "Preferences (Ctrl+,)", 640, 520, dialog


def s_menus(P):
    more = "⋮" if P.key == "linux" else "⋯"

    def block(title, desc, inner):
        return (f'<div style="display:flex; flex-direction:column; gap:10px;"><div><div style="font-size:13px; font-weight:{P.FW_TITLE};">{title}</div>'
                f'<div style="font-size:11.5px; color:var(--label2); max-width:300px; line-height:1.4;">{desc}</div></div>{inner}</div>')
    if P.key == "linux":
        sub_head = (f'<div style="display:flex; align-items:center; gap:6px; height:32px; padding:0 8px; font-size:13px; font-weight:700;">'
                    f'{svg("chev_left", 12, sw=1.8)}<div style="flex:1; text-align:center; padding-right:18px;">Add to Collection</div></div>')
        submenu = P.menu(SUBMENU, 220).replace(P.MENU_SURFACE + '">', P.MENU_SURFACE + '">' + sub_head + P.MENU_SEP, 1)
        surah = f'<div style="display:flex; align-items:flex-start; gap:20px;">{P.menu(SURAH_MENU, 240, hot="Add to Collection")}{submenu}</div>'
        sub_note = "Gtk.PopoverMenu slides the submenu in place, with a back row."
    else:
        top = {"windows": 198, "macos": 150}[P.key]
        surah = (f'<div style="display:flex; align-items:flex-start;">{P.menu(SURAH_MENU, 230, hot="Add to Collection")}'
                 f'<div style="margin-top:{top}px; margin-left:-6px;">{P.menu(SUBMENU, 190)}</div></div>')
        sub_note = "The submenu opens beside the item." if P.key == "macos" else "MenuFlyoutSubItem opens beside the item."
    where = {"macos": " Toolbar ⋯ button.", "windows": " Beside Download.", "linux": " Headerbar menu button."}[P.key]
    top_row = (f'<div style="display:flex; gap:48px; align-items:flex-start;">'
               + block(f"Surah row {more}", "Reciter page, History, Favorites and collection rows, and the row’s context menu. History rows add Remove from "
                       f"History; rows in your own collections add Remove from Collection. {sub_note}", surah)
               + block(f"Queue row {more}", "Up Next in the queue panel. Drag the handle to reorder.", P.menu(QUEUE_MENU, 220))
               + block(f"Collection {more}", "A user collection’s actions." + where, P.menu(COLLECTION_MENU, 180))
               + "</div>")
    order = {"macos": "Cancel left, default button right.", "windows": "Primary left, Cancel right (ContentDialog).",
             "linux": "Cancel left, suggested response right (Adw.AlertDialog)."}[P.key]
    dialogs = (f'<div style="display:flex; gap:40px; align-items:flex-start; margin-top:36px;">'
               + block("New Collection…", f"From the sidebar + or the Add to Collection submenu. Create stays disabled until a name is typed. {order}",
                       P.dialog("New Collection", "Name", "", "Collection name", "Create", False))
               + block("Rename…", "Opens with the current name selected.", P.dialog("Rename Collection", "Name", "Night Recitation", "", "Rename", True))
               + "</div>")
    return "Overflow-menus", f"Overflow menus ({more}) and collection dialogs", 1280, 820, P.sheet(f"Overflow menus — {P.suffix}", 1280, 820, top_row + dialogs)


def s_card_states(P):
    r = RECITERS[0]
    menu = P.menu([("Add to Favorites", "")], 190, hot="Add to Favorites")

    def col(title, desc, card, overlay=""):
        return (f'<div style="width:230px; display:flex; flex-direction:column; gap:10px;"><div style="height:44px;"><div style="font-size:13px; '
                f'font-weight:{P.FW_TITLE};">{title}</div><div style="font-size:11.5px; color:var(--label2); line-height:1.4;">{desc}</div></div>'
                f'<div style="position:relative;">{card}{overlay}</div></div>')
    cols = (col("At rest", "No star: the grid stays calm.", P.reciter_card(r))
            + col("Hover", "A star button appears on the artwork.", P.reciter_card(r, "hover", hover=True))
            + col("In Favorites", "The filled star stays, so favorites read at a glance.", P.reciter_card(r, "fav"))
            + col("Context menu", "Add to Favorites, or Remove from Favorites once added.", P.reciter_card(r),
                  f'<div style="position:absolute; left:96px; top:118px;">{menu}</div>'))
    inner = f'<div style="display:flex; gap:28px; align-items:flex-start;">{cols}</div>'
    return "Reciter-card-Favorite", "Reciter card — favorite states", 1100, 440, P.sheet(f"Reciter card — {P.suffix}", 1100, 440, inner)


def s_states(P):
    def panel(title, inner, pad="0"):
        return (f'<div style="display:flex; flex-direction:column; gap:8px; min-width:0;"><div style="font-size:12px; font-weight:{P.FW_TITLE}; '
                f'color:var(--label2);">{title}</div>{P.card(inner, f"height:210px; overflow:hidden; padding:{pad}; box-sizing:border-box;")}</div>')
    more = "⋮" if P.key == "linux" else "⋯"
    hist_rows = [P.row(P.number_tile(n) + P.surah_cell(n, sub) + P.col(f"{heard} / {dur}", 86), two=True, last=i == 1)
                 for i, (n, sub, heard, dur, *_) in enumerate(HISTORY[0][1][1:])]
    offline = (P.infobar("Offline.", "Saved lists still work.", "Retry")
               + f'<div style="margin-top:10px; border-radius:{P.CARD_R}px; border:1px solid var(--hairline); overflow:hidden;">{"".join(hist_rows)}</div>')
    gone = P.row(P.grip_cell() + P.star_cell(False) + P.number_tile(78) + P.surah_cell(78, "Unavailable · Yasser Al-Dosari", dim=True)
                 + P.col("—", 30) + P.more_cell(), two=True, last=True)
    gone_session = P.row(P.number_tile(12) + P.surah_cell(12, "Saud Ash-Shuraym · Murattal", dim=True) + P.tag("Unavailable", "neutral")
                         + P.remove_cell("Remove from History"), two=True, last=True)
    skeleton = "".join(
        f'<div style="display:flex; align-items:center; gap:12px; height:44px; padding:0 16px;"><div style="width:30px; height:30px; border-radius:7px; '
        f'background:var(--seg);"></div><div style="flex:1; display:flex; flex-direction:column; gap:6px;"><div style="width:{w}%; height:9px; border-radius:4px; '
        f'background:var(--seg);"></div><div style="width:{w // 2}%; height:7px; border-radius:4px; background:var(--seg);"></div></div></div>'
        for w in (52, 38, 46, 30))
    note = lambda t: f'<div style="padding:0 16px; font-size:11.5px; color:var(--label2); line-height:1.45;">{t}</div>'
    grid = "".join([
        panel("Loading — any list", f'<div style="padding:8px 0;">{skeleton}</div>'),
        panel("Catalog failure — Reciters", P.status("warn", "Couldn’t reach the catalogue", "Check your connection, then try again. History and "
                                                     "collections still work.", "Try Again")),
        panel("No results — Reciters", P.status("search", "No reciters match", "Nothing matches “Qālūn” with Mujawwad. Try another name or clear the filters.",
                                                "Clear Filters")),
        panel("Offline — History", offline, "12px"),
        panel("Empty — History", P.status("clock", "No listening history", "Surahs you play appear here, newest first, grouped by day.")),
        panel("Empty — Favorites", P.status("star", "No favorites yet", "Use the star on a recitation or a reciter to keep it here.")),
        panel("Empty — Collection", P.status("stack", "This collection is empty", f"Add a recitation from any surah’s {more} menu with Add to Collection.")),
        panel("Empty — Up Next", P.status("queue", "Nothing up next", f"Choose Play Next or Add to Queue from any surah’s {more} menu.")),
        panel("Unavailable — collection item", f'<div style="padding:12px 0;">{gone}</div>' + note(
            "The recording left the catalog. The item keeps its saved names and its place, dimmed; Play is disabled and Remove from Collection stays.")),
        panel("Unavailable — history session", f'<div style="padding:12px 0;">{gone_session}</div>' + note(
            "Unavailable replaces the riwayah; Resume is disabled and the row can still be removed. A reciter page never lists a surah its recording lacks.")),
        panel("No match — Find surah", P.status("search", "No surah matches “Kahf 2”", "Search by name or number in English or Arabic.")),
    ])
    inner = f'<div style="display:grid; grid-template-columns:repeat(4, minmax(0,1fr)); gap:22px 22px;">{grid}</div>'
    return "Required-states", "Required states", 1280, 800, P.sheet(f"Required states — {P.suffix}", 1280, 800, inner)


def s_player_states(P):
    states = [("playing", "Playing — timed recording: time rule, surah pager and the āyah lens on the current āyah"),
              ("paused", "Paused — same position, Play shown"),
              ("buffering", "Preparing or buffering — reported by the engine, never by the button press"),
              ("untimed", "Full Audio recording — no timing, so no lens; the bar is shorter"),
              ("failed", "Failed — plain-language reason and Retry; the position is kept"),
              ("idle", "No surah loaded — transport disabled until the queue has a surah")]
    bg = {"macos": "content", "windows": "mica-wall", "linux": "win-bg"}[P.key]
    rows = "".join(
        f'<div style="display:flex; flex-direction:column; gap:6px;"><div style="font-size:12px; font-weight:{P.FW_TITLE}; color:var(--label2);">{label}</div>'
        f'<div style="border-radius:{P.CARD_R}px; overflow:hidden; border:1px solid var(--hairline); background:var(--{bg});">'
        f'{P.player(state).replace("border-top:1px solid var(--hairline); display:flex", "display:flex", 1)}</div></div>'
        for state, label in states)
    inner = f'<div style="display:flex; flex-direction:column; gap:14px;">{rows}</div>'
    return "Player-bar-states", "Player bar states", 1280, 940, P.sheet(f"Player bar states — {P.suffix}", 1280, 940, inner)


FRAME_SCREENS = [  # (file, board title, fn)
    ("Home", "Home", s_home),
    ("Reciters", "Reciters", s_reciters),
    ("Reciter-detail", "Reciter page", s_reciter_detail),
    ("Queue", "Queue panel", s_queue),
    ("Recently-played", "History", s_history),
    ("Favorites", "Favorites", s_favorites),
    ("Collection-Night-recitation", "Collection — Night Recitation", s_collection),
]
SHEET_SCREENS = [s_settings, s_menus, s_card_states, s_states, s_player_states]

SHARED_BROWSE = ("Home, as on the phones: Continue listening, Recently played and Favorites (surahs, then reciters), each with See All, then the "
                 "featured reciters, which fill Home before anything is played or starred. Reciters is the whole catalog with riwayah and recording filters, More for the rest, and Verse Sync. "
                 "Cards carry calligraphic artwork: the family name in Tilawa Ruqaa Ink, gold leaf over obsidian with an accent glow.\n\n"
                 "The reciter page holds everything one click from listening: the calligraphic cover, the favorite star, Start and a round Download icon (dimmed until downloads exist), then one "
                 "tab per riwayah (Ḥafṣ ʿan ʿĀṣim first) with recording chips when a riwayah has more than one. The open recording lists every surah inline. "
                 "There is no separate recording page.\n\n"
                 "The player bar is the same on every screen: the time rule on top, Play and the surah pager (previous, current and next surah in calligraphy) "
                 "in the middle, and the āyah lens along the bottom for a timed recording.")
SHARED_LIBRARY = ("Queue: Listening Now, then Up Next with handles, a count and Clear. History: Continue listening resumes the surah in the player "
                  "(āyah and time left, Pause or Resume); sessions below group by day with listened time over duration and a remove button. "
                  "Favorites keeps reciters above the recitations; collections reorder by handle. Rows carry the star, an accent number tile "
                  "(three bars while playing), English and Arabic names, recording details and the row menu.")
NOTES = {
    "macos": {
        "browse": "macOS is the reference. Liquid Glass sidebar and toolbar controls; the selected sidebar item fills with the accent; capsule buttons; "
                  "12pt cards with a soft shadow. Turn off Liquid Glass to see the flat fallbacks.\n\n" + SHARED_BROWSE,
        "library": SHARED_LIBRARY + "\n\nThe queue opens from the toolbar’s far-right button as a pane beside the page. History’s Clear History "
                   "and a collection’s ⋯ live in the toolbar.",
        "settings": "Settings (⌘,) is one General pane: Language, Appearance, Accent color, Updates when Sparkle is configured and Privacy when this build "
                    "can send crash reports.\n\nMenus are NSMenus; Add to Collection opens beside. Alerts put the default button on the right.\n\n"
                    "Reciter card: a star appears on hover and stays filled while the reciter is a favorite.",
        "states": "Required states: content region only, one panel per state PRODUCT.md names as mandatory.\n\nPlayer bar states follow the engine’s "
                  "reported state, never the last button pressed.\n\nTokens: design/tokens.json; Theme.swift is checked against it by "
                  "Tilawa/scripts/generate_tokens.py.",
    },
    "windows": {
        "browse": "Windows translates macOS behavior into Fluent 2 without copying macOS chrome: an integrated TitleBar with the pane toggle, Back "
                  "(Alt+Left), the page’s search box (Ctrl+F), the queue toggle and caption buttons; NavigationView on Mica with a 3px accent bar and "
                  "Settings in the footer; 4px controls, 8px cards, ListView rows of 44px (52px with a subtitle).\n\n" + SHARED_BROWSE,
        "library": SHARED_LIBRARY + "\n\nThe titlebar toggle opens a 330px queue pane. History’s heading carries Clear History, and its rows add a "
                   "riwayah tag and ⋯.",
        "settings": "Settings is a NavigationView page (Ctrl+,) of SettingsCards: App theme, Accent color, Language, Updates and Privacy.\n\nMenus are "
                    "MenuFlyouts with accelerators; Add to Collection is a MenuFlyoutSubItem. ContentDialogs put the primary button on the left.\n\n"
                    "Reciter card: a star appears on hover and stays filled while the reciter is a favorite.",
        "states": "Required states: content region only. Offline uses an InfoBar; History and collections stay readable.\n\nPlayer bar states follow "
                  "MediaPlayer’s reported state.\n\nTokens: TilawaTokens.xaml (Light, Dark, HighContrast) from Tilawa/scripts/generate_tokens.py.",
    },
    "linux": {
        "browse": "Linux translates macOS behavior into libadwaita and the GNOME HIG, without blur: opaque luminance steps, Adw.NavigationSplitView with "
                  "split headerbars (☰ main menu on the sidebar; back, title, search, queue and window controls on the content), neutral sidebar "
                  "selection and .boxed-list rows of 50px (56px with a subtitle).\n\n" + SHARED_BROWSE,
        "library": SHARED_LIBRARY + "\n\nThe headerbar toggle shows the queue as an end pane. Collection rows in the sidebar carry ⋮, and a "
                   "collection’s menu button sits in the headerbar.",
        "settings": "Preferences is an Adw.PreferencesDialog from the ☰ main menu (Ctrl+,): Style and Accent Color combo rows, Language and Privacy.\n\n"
                    "Menus are Gtk.PopoverMenus; Add to Collection slides in as a submenu. Adw.AlertDialogs put the suggested response on the right.\n\n"
                    "Reciter card: a star appears on hover and stays filled while the reciter is a favorite.",
        "states": "Required states: content region only. Empty and no-results states are Adw.StatusPages; offline is an Adw.Banner.\n\nPlayer bar states "
                  "follow GStreamer’s reported state.\n\nStyles: style.css from Tilawa/scripts/generate_tokens.py; GTK media queries handle dark mode and "
                  "high contrast.",
    },
}
KITS = {"windows": "Windows UI Kit — WinUI 3 / Fluent 2", "linux": "GNOME UI Kit — GTK 4 + libadwaita"}
PAGES = {"macos": "App — as built", "windows": "Windows — WinUI 3 / Fluent 2", "linux": "GNOME — GTK 4 + libadwaita"}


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

    by = {b[0]: b for b in boards}
    art = []

    def place(name, x, y, title=None):
        f, t, w, h = by[name] if name in by else (name, title, 1280, 860)
        art.append({"file": f"{f}.dc.html", "x": x, "y": y, "w": w, "h": h, "title": title or f"{t} ({P.short})", "page": "app", "radius": P.WIN_R})

    for i, n in enumerate(["Home", "Reciters", "Reciter-detail", "Queue"]):
        place(n, i * 1360, 300)
    for i, n in enumerate(["Recently-played", "Favorites", "Collection-Night-recitation"]):
        place(n, i * 1360, 1520)
    x = 0
    for n in ["Settings-General", "Overflow-menus", "Reciter-card-Favorite"]:
        place(n, x, 2740)
        x += by[n][2] + 80
    settings_end = x
    x = 0
    if P.key in KITS:
        place("UI-Kit", 0, 3860, KITS[P.key])
        x = 1360
    place("Required-states", x, 3860)
    place("Player-bar-states", x + 1360, 3860)

    notes = NOTES[P.key]
    pre = P.key[0]
    ann = [
        {"id": f"{pre}t1", "x": 0, "y": 0, "w": 240, "maxW": 5360, "text": "1 · Browse and listen", "kind": "title1", "page": "app"},
        {"id": f"{pre}s1", "x": 5440, "y": 300, "w": 400, "text": notes["browse"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t2", "x": 0, "y": 1220, "w": 240, "maxW": 4000, "text": "2 · History and collections", "kind": "title1", "page": "app"},
        {"id": f"{pre}s2", "x": 4080, "y": 1520, "w": 400, "text": notes["library"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t3", "x": 0, "y": 2440, "w": 240, "maxW": settings_end, "text": "3 · Settings, menus, reciter card", "kind": "title1", "page": "app"},
        {"id": f"{pre}s3", "x": settings_end, "y": 2740, "w": 400, "text": notes["settings"], "fill": "gray", "page": "app"},
        {"id": f"{pre}t4", "x": 0, "y": 3560, "w": 240, "maxW": x + 2640, "text": "4 · Required states and player", "kind": "title1", "page": "app"},
        {"id": f"{pre}s4", "x": x + 2720, "y": 3860, "w": 400, "text": notes["states"], "fill": "gray", "page": "app"},
    ]
    pages = [{"id": "app", "name": PAGES[P.key]}]
    canvas_path = out_dir / "canvas.json"
    if P.key == "macos":  # keep the hand-made "later" page
        old = json.loads(canvas_path.read_text(encoding="utf-8"))
        generated = {f"{b[0]}.dc.html" for b in boards}
        art += [a for a in old["artboards"] if a["page"] == "later" and a["file"] not in generated]
        ann += [dict(a, text=a["text"].replace(", required states", "")) for a in old["annotations"] if a["page"] == "later"]
        pages += [p for p in old["pages"] if p["id"] == "later"]
    canvas = {"artboards": art, "annotations": ann, "launch": {"view": "canvas", "page": "app"}, "pages": pages}
    canvas_path.write_text(json.dumps(canvas, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    missing = [a["file"] for a in art if not (out_dir / a["file"]).exists()]
    assert not missing, f"canvas.json in {P.folder} names missing boards: {missing}"
    return boards


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    for P in (Mac(), Win(), Gnome()):
        for b in build(P):
            print(P.folder, *b)
