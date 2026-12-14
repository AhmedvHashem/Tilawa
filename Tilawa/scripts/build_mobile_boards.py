"""Builds the Tilawa phone design boards for iOS 26 and Android (Material 3).

Usage, from the repository root: python3 Tilawa/scripts/build_mobile_boards.py
Writes the .dc.html boards and canvas.json into design/ios and design/android. Icons, sample data and the board shell
come from build_boards.py, so the phones share the desktop boards' calligraphy, accents and catalog.
Journey chosen 2026-12-14: Home · Reciters · Library tabs with the compact player above them, a Home of Continue
listening, Recently played, Favorites (surahs, then reciters) and Featured reciters, and Now Playing with the surah's
calligraphy as its stage. Edit this script, not the generated boards.
"""
import json
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_boards as bb  # noqa: E402
from build_boards import (BASIT, BASIT_TIMES, COLLECTIONS, DESIGN, FAVORITES, GHAMDI, GHAMDI_TIMES, HISTORY, LENS, NIGHT,  # noqa: E402
                          RECITERS, SURAHS, reciter_ink, surah_ink, svg)

bb.ICONS.update({
    "books": ("0 0 16 16", "s", '<rect x="2.2" y="2.4" width="3" height="11.2" rx=".8"></rect><rect x="6.2" y="2.4" width="3" height="11.2" rx=".8"></rect>'
              '<path d="m10.4 3.4 2.6-.6 1.9 10.2-2.6.6Z"></path>'),
    "airplay": ("0 0 16 16", "s", '<path d="M4.4 11.4H3a1.2 1.2 0 0 1-1.2-1.2V3.6A1.2 1.2 0 0 1 3 2.4h10a1.2 1.2 0 0 1 1.2 1.2v6.6a1.2 1.2 0 0 1-1.2 1.2h-1.4"></path>'
                '<path d="M8 9.6 11 13.6H5Z" fill="currentColor"></path>'),
    "queue_list": ("0 0 16 16", "s", '<path d="M2.4 4h11.2M2.4 8h6.4M2.4 12h6.4"></path><path d="M11 8.4v4.4l3-2.2Z" fill="currentColor"></path>'),
    "back_arrow": ("0 0 16 16", "s", '<path d="M13 8H3.4M7.4 3.8 3.2 8l4.2 4.2"></path>'),
    "filter": ("0 0 16 16", "s", '<path d="M2.4 4.2h11.2M4.6 8h6.8M6.8 11.8h2.4"></path>'),
    "play_next": ("0 0 16 16", "s", '<path d="M6.6 4h7M6.6 8h7M2.4 12h11.2"></path><path d="M2.2 2.4v4.4L5.2 4.6Z" fill="currentColor"></path>'),
    "add_queue": ("0 0 16 16", "s", '<path d="M2.4 4h11.2M2.4 8h11.2M2.4 12h6"></path><path d="M12 9.8v4.4M9.8 12h4.4"></path>'),
    "trash": ("0 0 16 16", "s", '<path d="M2.8 4.2h10.4M6.2 4.2V2.8h3.6v1.4M4.2 4.2l.7 9h6.2l.7-9"></path>'),
    "pencil": ("0 0 16 16", "s", '<path d="m10.6 2.6 2.8 2.8-7.6 7.6H3v-2.8Z"></path>'),
    "phone": ("0 0 16 16", "s", '<rect x="4.4" y="1.8" width="7.2" height="12.4" rx="1.6"></rect><path d="M7.2 12h1.6"></path>'),
    "external": ("0 0 12 12", "s", '<path d="M5 2.5H2.5v7h7V7M7 2.5h2.5V5M9.5 2.5 5.5 6.5"></path>'),
    "stack_plus": ("0 0 16 16", "s", '<rect x="2.4" y="5.2" width="8.4" height="8.4" rx="1.6"></rect><path d="M5.2 2.4h7a1.4 1.4 0 0 1 1.4 1.4v7"></path>'
                   '<path d="M6.6 7.4v4M4.6 9.4h4"></path>'),
})

NP_BG = "radial-gradient(120% 55% at 50% 24%, var(--np-glow), rgba(0,0,0,0) 72%), linear-gradient(#121315, #070708)"
NP_TEXT2 = "rgba(255,255,255,0.62)"
GREEN_NP = {"--np-acc": "#3FBF8F", "--np-glow": "rgba(63,191,143,0.30)"}
PRIVACY = "Crash reports and anonymous launch counts, with your {} version. Never what you listen to or search for."
OCTAGRAM = ('<g><rect x="5" y="5" width="14" height="14"></rect><rect x="5" y="5" width="14" height="14" transform="rotate(45 12 12)"></rect></g>')


def ink_fs(name, box):
    """Fit a reciter's family name to its artwork: one word reads larger than two."""
    return round(box * (0.3 if len(name) < 9 else 0.22))


def clip(text, size, color="var(--label2)", weight=400):
    return (f'<div style="font-size:{size}px; font-weight:{weight}; color:{color}; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">'
            f'{text}</div>')


# ---------------------------------------------------------------- phone base

class Phone(bb.Platform):
    CARD_EXTRA = ""
    FW, FW_TITLE, FW_ROW = 600, 700, 400
    MENU_HOT = ""

    def page(self, title, inner, w, h):
        return super().page(title, inner, w, h).replace(bb.FONTS, self.FONTS)

    def script(self):
        extra = ('    vars["--np-acc"] = pick.dark;\n'
                 '    vars["--np-glow"] = RGBA(pick.dark, 0.30);\n'
                 '    if (pick.cLight) {\n'
                 '      vars["--acc-c"] = dark ? pick.cDark : pick.cLight;\n'
                 '      vars["--on-acc-c"] = dark ? pick.oncDark : pick.oncLight;\n'
                 '    }\n')
        return super().script().replace('    vars["--quran"]', extra + '    vars["--quran"]', 1)

    # -- frame
    def screen(self, label, body, chrome="", light_top=False, light_bottom=False, h=None, bg="var(--bg)"):
        return (f'<div data-screen-label="{label}" style="position:relative; width:{self.W}px; height:{h or self.H}px; overflow:hidden; '
                f'background:{bg}; color:var(--label); font-family:{self.FONT};">{body}{chrome}{self.status_bar(light_top)}'
                f'{self.indicator(light_bottom)}</div>')

    def board(self, label, w, h, inner):
        return (f'<div data-screen-label="{label}" style="width:{w}px; height:{h}px; overflow:hidden; box-sizing:border-box; padding:40px; '
                f'border-radius:{self.WIN_R}px; background:var(--board); color:var(--label); font-family:{self.FONT};">{inner}</div>')

    def framed(self, caption, phone, width=None):
        return (f'<div style="display:flex; flex-direction:column; gap:12px; flex-shrink:0; width:{width or self.W}px;">'
                f'<div style="font-size:13px; font-weight:600; color:var(--label2); line-height:1.35;">{caption}</div>'
                f'<div style="border-radius:{self.R}px; overflow:hidden; box-shadow:0 0 0 1px var(--hairline), 0 18px 40px rgba(0,0,0,0.16);">{phone}</div></div>')

    def spacer(self, h):
        return f'<div style="height:{h}px; flex-shrink:0;"></div>'

    # -- small parts
    def names(self, n, on=False, dim=False, size=None):
        en, ar, _ = SURAHS[n]
        size = size or self.ROW_FS
        color = "var(--accent-fg)" if on else ("var(--label2)" if dim else "var(--label)")
        return (f'<div style="display:flex; align-items:baseline; gap:6px; min-width:0; overflow:hidden; white-space:nowrap;">'
                f'<span style="font-size:{size}px; font-weight:{self.FW_ROW}; color:{color};">{en}</span>{self.arabic(ar, size - 2)}</div>')

    def text_title(self, text, size=None, weight=None):
        return clip(text, size or self.ROW_FS, "var(--label)", weight or self.FW_ROW)

    def star(self, on=True, size=15):
        return (svg("star_fill", size, "var(--accent-fg)") if on else svg("star", size, "var(--label3)", 1.3))

    def when(self, text):
        return f'<div style="font-size:12.5px; color:var(--label2); white-space:nowrap; flex-shrink:0;">{text}</div>'

    def surah_row(self, n, sub, trail="", on=False, dim=False, last=False, lead_extra=""):
        return self.row(lead_extra + self.tile(n, on), self.names(n, on, dim), sub, trail, on=on, last=last)

    def reciter_tile(self, r, size):
        first = r.en if len(r.en) <= 15 else " ".join(r.en.split(" ")[:2])
        return (f'<div style="width:{size}px; flex-shrink:0; display:flex; flex-direction:column; align-items:center; gap:7px;">'
                f'{self.art(reciter_ink(r.art, ink_fs(r.art, size)), f"{size}px", f"{size}px", 18 if self.key == "ios" else 20)}'
                f'<div style="width:100%; text-align:center; font-size:13px; font-weight:500; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">'
                f'{first}</div></div>')

    def featured_card(self, r, w=150, h=112):
        return (f'<div style="width:{w}px; flex-shrink:0; display:flex; flex-direction:column; gap:3px;">'
                f'{self.art(reciter_ink(r.art, ink_fs(r.art, h) + 4), "100%", f"{h}px", 16)}'
                f'<div style="height:5px;"></div>{clip(r.en, 14, "var(--label)", 600)}{clip(r.styles, 12)}</div>')

    def strip(self, items):
        return f'<div style="display:flex; gap:12px; padding:0 {self.PAD}px; overflow:hidden; flex-shrink:0;">{"".join(items)}</div>'

    def grid_card(self, r):
        badge = (f'<div title="Remove from Favorites" style="position:absolute; top:8px; right:8px; width:26px; height:26px; border-radius:999px; '
                 f'background:rgba(0,0,0,0.4); display:flex; align-items:center; justify-content:center;">{svg("star_fill", 13, "var(--np-acc)")}</div>'
                 if r.fav else "")
        sync = self.tag("Sync", icon="sync") if r.sync else ""
        return (f'<div style="border-radius:{self.CARD_R}px; overflow:hidden; background:var(--card); display:flex; flex-direction:column;{self.GRID_EXTRA}">'
                f'{self.art(reciter_ink(r.art, ink_fs(r.art, 150)), "100%", "auto; aspect-ratio:4/3", 0, badge)}'
                f'<div style="padding:9px 11px 11px; display:flex; flex-direction:column; gap:4px; min-width:0;">{clip(r.en, 14, "var(--label)", 600)}'
                f'<div style="display:flex; align-items:center; gap:6px; min-width:0;">{clip(r.styles, 12)}{sync}</div></div></div>')

    def grid(self, cards, cols=2):
        return (f'<div style="display:grid; grid-template-columns:repeat({cols}, minmax(0,1fr)); gap:12px; padding:0 {self.PAD}px; flex-shrink:0;">'
                f'{"".join(cards)}</div>')

    def hero(self, playing=False, home=True):
        sub = "Saad Al-Ghamdi · Āyah 172" if home else "Saad Al-Ghamdi · Murattal"
        line3 = ('<div style="display:flex; align-items:center; gap:8px; margin-top:7px;"><div style="flex:1; height:3px; border-radius:2px; '
                 'background:var(--seg);"><div style="width:51%; height:3px; border-radius:2px; background:var(--accent);"></div></div>'
                 '<div style="font-size:11.5px; color:var(--label2); white-space:nowrap;">57:50 left</div></div>') if home else (
            '<div style="font-size:13px; font-weight:600; color:var(--accent-fg); margin-top:2px;">Āyah 172 of 286 · 57:50 left</div>')
        title = "Pause" if playing else "Resume"
        btn = (f'<div title="{title}" style="width:46px; height:46px; border-radius:50%; flex-shrink:0; background:var(--accent); color:var(--on-accent); '
               f'display:flex; align-items:center; justify-content:center;">{svg("pause" if playing else "play", 15)}</div>')
        inner = (f'<div style="display:flex; align-items:center; gap:14px; padding:12px 14px 12px 12px;">{self.surah_art(2, 68, 14)}'
                 f'<div style="flex:1; min-width:0; line-height:1.3;">{self.kicker("Continue listening")}<div style="height:2px;"></div>'
                 f'{self.names(2, size=17).replace("font-weight:" + str(self.FW_ROW), "font-weight:600", 1)}{clip(sub, 13)}{line3}</div>{btn}</div>')
        return f'<div style="margin:0 {self.PAD}px; border-radius:{self.HERO_R}px; background:var(--{self.HERO_BG}); flex-shrink:0;{self.GRID_EXTRA}">{inner}</div>'

    def lead_icon(self, icon, kind="accent"):
        surface = {"accent": f"background:{self.LEAD_BG}; color:{self.LEAD_FG};",
                   "ornament": "background:var(--orn-s); color:var(--orn-b); box-shadow:inset 0 0 0 1px var(--hairline);",
                   "neutral": "background:var(--seg); color:var(--accent-fg);"}[kind]
        return (f'<div style="width:{self.LEAD}px; height:{self.LEAD}px; border-radius:{self.LEAD_R}px; flex-shrink:0; {surface} display:flex; '
                f'align-items:center; justify-content:center;">{svg(icon, round(self.LEAD * 0.5), sw=1.4)}</div>')

    def round_btn(self, icon, title, color=None, disabled=False):
        """A round icon button as tall as a medium button: a glass circle on iOS, an outlined one on Android."""
        html = (self.circle(icon, title, color=color, size=46) if self.key == "ios" else
                f'<div title="{title}" style="width:44px; height:44px; border-radius:50%; flex-shrink:0; box-shadow:inset 0 0 0 1px var(--outline); '
                f'display:flex; align-items:center; justify-content:center; color:{color or "var(--label)"};">{svg(icon, 20)}</div>')
        return bb.dimmed(html) if disabled else html

    def collection_hero(self, tile, kicker, title, meta):
        return (f'<div style="display:flex; flex-direction:column; align-items:center; gap:6px; padding:6px {self.PAD}px 0; text-align:center; flex-shrink:0;">'
                f'{tile}<div style="height:6px;"></div>{self.kicker(kicker)}<div style="font-size:28px; font-weight:{self.FW_TITLE};">{title}</div>'
                f'<div style="font-size:13px; color:var(--label2);">{meta}</div><div style="display:flex; gap:10px; margin-top:10px;">'
                f'{self.btn("Play All", "play", "pri")}{self.round_btn("download", "Download", disabled=True)}</div></div>')

    def status_page(self, icon, title, desc, action=None, h=None):
        act = f'<div style="margin-top:12px;">{self.btn(action, kind="pri", size="sm")}</div>' if action else ""
        return (f'<div style="height:{h or 300}px; display:flex; flex-direction:column; align-items:center; justify-content:center; text-align:center; '
                f'gap:6px; padding:0 34px;">{svg(icon, 46, "var(--label3)", 1.1)}<div style="font-size:20px; font-weight:{self.FW_TITLE}; margin-top:8px;">'
                f'{title}</div><div style="font-size:14px; color:var(--label2); line-height:1.45;">{desc}</div>{act}</div>')

    def skeleton_cards(self):
        card = (f'<div style="border-radius:{self.CARD_R}px; overflow:hidden; background:var(--card);"><div style="aspect-ratio:4/3; background:var(--seg);"></div>'
                '<div style="padding:10px 11px 12px; display:flex; flex-direction:column; gap:7px;"><div style="width:72%; height:10px; border-radius:5px; '
                'background:var(--seg);"></div><div style="width:44%; height:8px; border-radius:4px; background:var(--seg);"></div></div></div>')
        return self.grid([card] * 4)

    # -- Now Playing: the obsidian stage in light and dark, so the calligraphy reads as gold leaf
    def np_lens(self):
        marks, last = [], -99
        for n, x in LENS:
            if not 6 < x < 94:
                continue
            label = abs(x - 50) >= 8 and x - last >= 8
            last = x if label else last
            c = "var(--np-acc)" if x < 50 else "rgba(255,255,255,0.55)"
            marks.append(f'<div style="position:absolute; left:{x}%; top:8px; transform:translateX(-50%); display:flex; flex-direction:column; '
                         f'align-items:center; gap:4px; color:{c};"><div style="height:11px; font-size:9px; line-height:11px; '
                         f'font-variant-numeric:tabular-nums;">{n if label else ""}</div><div style="width:3px; height:3px; border-radius:50%; '
                         f'background:currentColor;"></div></div>')
        line = ('<div style="position:absolute; left:0; right:0; top:25px; height:1px; background:rgba(255,255,255,0.2);"></div>'
                '<div style="position:absolute; left:0; width:50%; top:24.5px; height:2px; border-radius:1px; background:var(--np-acc);"></div>')
        medallion = (f'<div title="Āyah 172 of 286" style="position:absolute; left:50%; top:12px; margin-left:-14px; width:28px; height:28px;">'
                     f'<svg width="28" height="28" viewBox="0 0 24 24" style="position:absolute; inset:0;" fill="#101113" stroke="var(--np-acc)" '
                     f'stroke-width="1.1">{OCTAGRAM}</svg><div style="position:absolute; inset:0; display:flex; align-items:center; justify-content:center; '
                     f'font-size:8.5px; font-weight:700; color:var(--np-acc);">172</div></div>')
        chev = lambda icon, title: (f'<div title="{title}" style="width:26px; height:26px; display:flex; align-items:center; justify-content:center;">'
                                    f'{svg(icon, 14, sw=1.8)}</div>')
        return (f'<div style="text-align:center; font-size:12px; font-weight:600; color:var(--np-acc); margin-top:8px; flex-shrink:0;">Āyah 172 of 286</div>'
                f'<div style="display:flex; align-items:center; gap:2px; height:46px; padding:0 12px; color:rgba(255,255,255,0.6); flex-shrink:0;">'
                f'{chev("chev_left", "Previous Āyah")}<div title="Āyah lens: drag to seek by āyah" style="position:relative; flex:1; height:100%;">'
                f'{line}{"".join(marks)}{medallion}</div>{chev("chev_right", "Next Āyah")}</div>')

    def now_playing(self, state="playing"):
        s = dict(n=2, reciter="Saad Al-Ghamdi", el="59:49", rem="−57:47", frac=51, lens=True, main="pause", err=False)
        if state == "untimed":
            s.update(n=67, reciter="Maher Al Muaiqly", el="1:41", rem="−3:45", frac=31, lens=False)
        elif state == "failed":
            s.update(main="play", err=True)
        elif state == "buffering":
            s.update(main="spinner")
        en, ar, _ = SURAHS[s["n"]]
        size = self.NP_ART
        art = (f'<div style="width:{size}px; height:{size}px; display:flex; align-items:center; justify-content:center;">'
               f'{surah_ink(s["n"], round(size * 0.62))}</div>')
        title = (f'<div style="display:flex; align-items:center; gap:12px; padding:0 28px; flex-shrink:0;"><div style="flex:1; min-width:0;">'
                 f'<div style="display:flex; align-items:baseline; gap:8px;"><span style="font-size:22px; font-weight:700;">{en}</span>'
                 f'{self.arabic(ar, 18, NP_TEXT2)}</div><div style="font-size:15px; color:{NP_TEXT2}; margin-top:1px;">{s["reciter"]} · Murattal · Ḥafṣ</div>'
                 f'</div><div title="Remove from Favorites" style="display:flex;">{svg("star_fill", 22, "var(--np-acc)")}</div></div>')
        err = (f'<div style="margin:14px 24px 0; padding:10px 10px 10px 14px; border-radius:16px; background:rgba(255,105,97,0.16); color:#FFB0AA; '
               f'display:flex; align-items:center; gap:10px; font-size:13.5px; flex-shrink:0;">{svg("warn", 16, sw=1.4)}'
               f'<div style="flex:1;">Couldn’t play. Check your connection.</div><div style="height:30px; padding:0 14px; border-radius:999px; '
               f'background:#FFFFFF; color:#121315; font-size:13px; font-weight:600; display:flex; align-items:center;">Retry</div></div>') if s["err"] else ""
        if s["main"] == "spinner":
            main_icon = self.spinner(28, self.NP_PLAY_FG, "rgba(0,0,0,0.12)")
        else:
            main_icon = svg("pause_big" if s["main"] == "pause" else "play_big", 30)
        transport = (f'<div style="display:flex; align-items:center; justify-content:center; gap:46px; padding:{"10" if s["err"] else "14"}px 0 4px; '
                     f'flex-shrink:0;"><div title="Previous" style="display:flex;">{svg("prev", 32)}</div>'
                     f'<div title="{"Pause" if s["main"] == "pause" else "Play"}" style="{self.NP_PLAY} color:{self.NP_PLAY_FG}; display:flex; '
                     f'align-items:center; justify-content:center; flex-shrink:0;">{main_icon}</div><div title="Next" style="display:flex;">{svg("next", 32)}</div></div>')
        lens = self.np_lens() if s["lens"] else '<div style="height:20px;"></div>'
        return (f'<div style="position:absolute; inset:0; display:flex; flex-direction:column; color:#FFFFFF; background:{NP_BG};">'
                f'{self.np_top()}<div style="flex:1; min-height:0; display:flex; align-items:center; justify-content:center;">{art}</div>'
                f'{title}{self.np_scrub(s["el"], s["rem"], s["frac"])}{err}{transport}{lens}{self.np_bottom()}</div>')

    # -- queue
    def queue_body(self, empty=False):
        sub = "Saad Al-Ghamdi · Murattal"
        now = self.group([self.surah_row(2, f"{sub} · {GHAMDI_TIMES[1]}", on=True, last=True)], "var(--sheet-card)")
        rows = [self.row(self.queue_lead() + self.tile(n), self.names(n), f"{sub} · {GHAMDI_TIMES[n - 1]}", self.queue_trail(), last=n == 9)
                for n in range(3, 10)]
        listened = (f'<div style="display:flex; align-items:center; justify-content:center; gap:6px; font-size:12.5px; color:var(--label2); '
                    f'padding:2px 0 4px;">{svg("chev_up", 11, sw=1.6)}Listened · 1 surah</div>')
        up_next = (self.status_page("queue", "Nothing up next", f"Choose Play Next or Add to Queue from any surah’s {self.MORE_GLYPH} menu.", h=250)
                   if empty else self.group(rows, "var(--sheet-card)"))
        return (f'{self.queue_head()}{listened}{self.sub_label("Listening Now")}{now}'
                f'{self.sub_label("Up Next" + ("" if empty else " <span style=\"font-weight:400; color:var(--label2);\">112</span>"), None if empty else "Clear")}{up_next}')


bb.ICONS["wifi"] = ("0 0 16 16", "s", '<path d="M1.8 6a9 9 0 0 1 12.4 0M4 8.4a5.8 5.8 0 0 1 8 0M6.2 10.8a2.6 2.6 0 0 1 3.6 0"></path>'
                    '<circle cx="8" cy="13" r=".6" fill="currentColor"></circle>')
bb.ICONS["chev_up"] = ("0 0 16 16", "s", '<path d="M4 10l4-4 4 4"></path>')


# ---------------------------------------------------------------- iOS 26 (SwiftUI, Liquid Glass)

IOS_STATUS_ICONS = (
    '<svg width="18" height="12" viewBox="0 0 18 12" fill="currentColor"><rect x="0" y="8" width="3" height="4" rx="1"></rect>'
    '<rect x="5" y="5.5" width="3" height="6.5" rx="1"></rect><rect x="10" y="3" width="3" height="9" rx="1"></rect>'
    '<rect x="15" y="0" width="3" height="12" rx="1"></rect></svg>'
    '<svg width="16" height="12" viewBox="0 0 16 12" fill="currentColor"><path d="M8 2.2c2.3 0 4.4.9 6 2.4l1.2-1.3A10.4 10.4 0 0 0 8 .4 10.4 10.4 0 0 0 '
    '.8 3.3L2 4.6a8.6 8.6 0 0 1 6-2.4Zm0 3.6c1.3 0 2.5.5 3.4 1.3l1.2-1.3A6.6 6.6 0 0 0 8 4a6.6 6.6 0 0 0-4.6 1.8l1.2 1.3c.9-.8 2.1-1.3 3.4-1.3Zm0 '
    '3.6c.4 0 .8.1 1.1.4L8 11.8 6.9 9.8c.3-.3.7-.4 1.1-.4Z"></path></svg>'
    '<svg width="27" height="13" viewBox="0 0 27 13" fill="none"><rect x=".5" y=".5" width="23" height="12" rx="3.5" stroke="currentColor" '
    'opacity=".4"></rect><rect x="2" y="2" width="19" height="9" rx="2" fill="currentColor"></rect><path d="M25 4.5v4c.8-.3 1.4-1.1 1.4-2s-.6-1.7-1.4-2Z" '
    'fill="currentColor" opacity=".45"></path></svg>')


class Ios(Phone):
    key, folder, short, suffix = "ios", "ios", "iOS", "iOS 26"
    W, H, R = 393, 852, 55
    H_HOME = 1350
    FONT = '-apple-system, "SF Pro Text", system-ui, "Helvetica Neue", Arial, sans-serif'
    FONTS = bb.FONTS
    BODY_BG = "#E9E8EC"
    SHEET_BG = "var(--board)"
    WIN_R, CARD_R, CTRL_R = 28, 20, 10
    HERO_R, HERO_BG = 22, "card"
    ROW_FS, PAD = 16, 16
    LEAD, LEAD_R, LEAD_BG, LEAD_FG = 30, 8, "var(--accent)", "var(--on-accent)"
    GRID_EXTRA = ""
    SWITCH = (51, 31)
    NP_ART = 300
    NP_PLAY = "width:72px; height:72px; border-radius:50%; background:#FFFFFF;"
    NP_PLAY_FG = "#121315"
    MORE_GLYPH = "⋯"
    GLASS_PROP = "liquidGlass"
    PROPS = bb.Mac.PROPS
    ACCENTS = bb.Mac.ACCENTS
    GLASS = "background:var(--glass); backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur); box-shadow:var(--glass-edge), var(--glass-shadow);"
    LIGHT = {
        "--bg": "#F2F2F7", "--card": "#FFFFFF", "--sheet": "#F2F2F7", "--sheet-card": "#FFFFFF", "--board": "#DCDCE1",
        "--label": "#000000", "--label2": "rgba(60,60,67,0.6)", "--label3": "rgba(60,60,67,0.3)", "--hairline": "rgba(60,60,67,0.18)",
        "--seg": "rgba(118,118,128,0.12)", "--seg-on": "#FFFFFF", "--subtle": "rgba(0,0,0,0.04)", "--danger": "#FF3B30",
        "--glass": ("rgba(255,255,255,0.62)", "#FFFFFF"),
        "--glass-edge": ("inset 0 0 0 0.5px rgba(0,0,0,0.06), inset 0 1px 1px rgba(255,255,255,0.9)", "inset 0 0 0 0.5px rgba(0,0,0,0.1)"),
        "--glass-shadow": "0 6px 22px rgba(0,0,0,0.12)",
        "--blur": ("saturate(180%) blur(18px)", "none"),
        "--menu": ("rgba(247,247,249,0.86)", "#F7F7F9"), "--menu-sep": "rgba(0,0,0,0.07)",
        "--num-font": "ui-serif, 'New York', 'Times New Roman', serif",
        **GREEN_NP,
    }
    DARK = {
        "--bg": "#000000", "--card": "#1C1C1E", "--sheet": "#1C1C1E", "--sheet-card": "#2C2C2E", "--board": "#2A2A2E",
        "--label": "#FFFFFF", "--label2": "rgba(235,235,245,0.6)", "--label3": "rgba(235,235,245,0.3)", "--hairline": "rgba(84,84,88,0.65)",
        "--seg": "rgba(118,118,128,0.24)", "--seg-on": "#636366", "--subtle": "rgba(255,255,255,0.05)", "--danger": "#FF453A",
        "--glass": ("rgba(44,44,46,0.62)", "#2C2C2E"),
        "--glass-edge": ("inset 0 0 0 0.5px rgba(255,255,255,0.14), inset 0 1px 1px rgba(255,255,255,0.08)", "inset 0 0 0 0.5px rgba(255,255,255,0.12)"),
        "--glass-shadow": "0 6px 22px rgba(0,0,0,0.5)",
        "--blur": ("saturate(180%) blur(18px)", "none"),
        "--menu": ("rgba(37,37,40,0.88)", "#252528"), "--menu-sep": "rgba(0,0,0,0.35)",
        "--num-font": "ui-serif, 'New York', 'Times New Roman', serif",
        **GREEN_NP,
    }

    # -- device
    def status_bar(self, light=False):
        c = "#FFFFFF" if light else "var(--label)"
        return (f'<div style="position:absolute; z-index:40; top:0; left:0; right:0; height:54px; display:flex; align-items:center; '
                f'justify-content:space-between; padding:2px 32px 0 52px; box-sizing:border-box; color:{c}; pointer-events:none;">'
                f'<div style="font-size:17px; font-weight:600;">9:41</div><div style="display:flex; gap:6px; align-items:center;">{IOS_STATUS_ICONS}</div></div>'
                '<div style="position:absolute; z-index:41; top:11px; left:50%; margin-left:-63px; width:126px; height:37px; border-radius:20px; '
                'background:#000000;"></div>')

    def indicator(self, light=False):
        return (f'<div style="position:absolute; z-index:40; bottom:8px; left:50%; margin-left:-70px; width:140px; height:5px; border-radius:3px; '
                f'background:{"#FFFFFF" if light else "var(--label)"};"></div>')

    # -- chrome: Liquid Glass tab bar with the search tab, and the playback accessory above it
    def tabbar(self, active):
        tabs = "".join(
            f'<div style="flex:1; height:54px; border-radius:27px; display:flex; flex-direction:column; align-items:center; justify-content:center; gap:2px; '
            f'font-size:10px; font-weight:600;{" color:var(--accent-fg); background:var(--seg);" if label == active else ""}">{svg(icon, 22, sw=1.5)}'
            f'<div>{label}</div></div>' for icon, label in (("home", "Home"), ("person", "Reciters"), ("books", "Library")))
        return (f'<div style="position:absolute; z-index:20; left:16px; right:16px; bottom:21px; height:62px; display:flex; gap:10px;">'
                f'<div role="tablist" style="flex:1; border-radius:31px; display:flex; align-items:center; padding:4px; {self.GLASS}">{tabs}</div>'
                f'<div title="Search" style="width:62px; height:62px; border-radius:50%; display:flex; align-items:center; justify-content:center; {self.GLASS}">'
                f'{svg("search", 20, sw=1.6)}</div></div>')

    def mini(self, state="playing", bottom=91):
        n, sub = 2, "Saad Al-Ghamdi · Āyah 172"
        main = svg("pause_big", 18)
        if state == "paused":
            main = svg("play_big", 18)
        elif state == "buffering":
            main = self.spinner(18, "var(--label)", "var(--seg)")
        elif state == "failed":
            sub, main = '<span style="color:var(--danger);">Couldn’t play · Tap to retry</span>', svg("refresh", 18, sw=1.5)
        elif state == "untimed":
            n, sub = 67, "Maher Al Muaiqly · 1:41 of 5:26"
        return (f'<div title="Now Playing" style="position:absolute; z-index:20; left:16px; right:16px; bottom:{bottom}px; height:50px; border-radius:25px; '
                f'display:flex; align-items:center; gap:11px; padding:0 18px 0 8px; {self.GLASS}">{self.surah_art(n, 34, 9)}'
                f'<div style="flex:1; min-width:0; line-height:1.25;">{clip(SURAHS[n][0], 14, "var(--label)", 600)}{clip(sub, 12)}</div>'
                f'<div style="display:flex; width:22px; justify-content:center;">{main}</div><div style="display:flex; margin-left:6px;">{svg("next", 20)}</div></div>')

    def chrome(self, active, state="playing"):
        return self.mini(state) + self.tabbar(active)

    # -- bars
    def circle(self, icon, title, on_dark=False, color=None, size=44):
        surface = ("background:rgba(0,0,0,0.28); backdrop-filter:blur(14px); -webkit-backdrop-filter:blur(14px); box-shadow:inset 0 0 0 0.5px "
                   "rgba(255,255,255,0.22); color:#FFFFFF;" if on_dark else f"{self.GLASS} color:{color or 'var(--label)'};")
        return (f'<div title="{title}" style="width:{size}px; height:{size}px; border-radius:50%; flex-shrink:0; display:flex; align-items:center; '
                f'justify-content:center; {surface}">{svg(icon, 18 if icon not in ("more_h", "star_fill") else 17, sw=1.6)}</div>')

    def capsule(self, label, title=None, bold=False, color="var(--label)"):
        return (f'<div title="{title or label}" style="height:44px; padding:0 18px; border-radius:22px; display:flex; align-items:center; font-size:16px; '
                f'font-weight:{600 if bold else 500}; color:{color}; {self.GLASS}">{label}</div>')

    def top(self, title, back=False, actions=(), large=True, overlay=False):
        left = self.circle("chev_left", "Back", on_dark=overlay) if back else ""
        bar = (f'<div style="height:54px; display:flex; align-items:center; gap:10px; padding:0 16px; flex-shrink:0;">{left}'
               f'<div style="flex:1;"></div>{"".join(actions)}</div>')
        if overlay:
            return f'<div style="position:absolute; z-index:12; top:54px; left:0; right:0;">{bar}</div>'
        big = (f'<div style="padding:0 20px 8px; font-size:34px; font-weight:700; letter-spacing:0.01em; flex-shrink:0;">{title}</div>'
               if large and title else "")
        return f'<div style="height:54px; flex-shrink:0;"></div>{bar}{big}'

    def column(self, inner, extra=""):
        return f'<div style="position:absolute; inset:0; display:flex; flex-direction:column; overflow:hidden;{extra}">{inner}</div>'

    def sec(self, title, link=None, count=None):
        cnt = f'<div style="font-size:15px; color:var(--label2);">{count}</div>' if count else ""
        ln = f'<div style="margin-left:auto; font-size:15px; color:var(--accent-fg);">{link}</div>' if link else ""
        return (f'<div style="display:flex; align-items:baseline; gap:8px; padding:24px 20px 10px; flex-shrink:0;">'
                f'<div style="font-size:22px; font-weight:700;">{title}</div>{cnt}{ln}</div>')

    def sub_label(self, text, link=None):
        ln = f'<div style="margin-left:auto; font-size:15px; font-weight:400; color:var(--accent-fg);">{link}</div>' if link else ""
        return (f'<div style="display:flex; align-items:baseline; padding:14px 20px 7px; font-size:15px; font-weight:600; color:var(--label2); flex-shrink:0;">'
                f'<div>{text}</div>{ln}</div>')

    def group(self, rows, surface="var(--card)"):
        return (f'<div style="margin:0 16px; border-radius:{self.CARD_R}px; background:{surface}; overflow:hidden; flex-shrink:0;">{"".join(rows)}</div>')

    def row(self, lead, title, sub=None, trail="", on=False, last=False, h=None):
        sep = "" if last else '<div style="position:absolute; left:62px; right:0; bottom:0; height:0.5px; background:var(--hairline);"></div>'
        sub_html = f'<div style="margin-top:2px;">{clip(sub, 13)}</div>' if sub else ""
        return (f'<div style="position:relative; display:flex; align-items:center; gap:12px; min-height:{h or (62 if sub else 50)}px; padding:6px 16px 6px 14px; '
                f'box-sizing:border-box;{" background:var(--accent-wash);" if on else ""}">{lead}<div style="flex:1; min-width:0; line-height:1.25;">{title}'
                f'{sub_html}</div>{trail}{sep}</div>')

    def tile(self, n, playing=False):
        return self.number_tile(n, 34, playing)

    def more(self):
        return f'<div title="More actions" style="display:flex; color:var(--label2); flex-shrink:0;">{svg("more_h", 18)}</div>'

    def chevron(self, value=None):
        v = f'<div style="font-size:16px; color:var(--label2);">{value}</div>' if value is not None else ""
        return f'<div style="display:flex; align-items:center; gap:8px; flex-shrink:0;">{v}{svg("chev_right", 13, "var(--label3)", 2)}</div>'

    def btn(self, label, icon=None, kind="pri", size="md"):
        h, fs, pad = (46, 16, 22) if size == "md" else (34, 14, 16)
        style = "background:var(--accent); color:var(--on-accent);" if kind == "pri" else "background:var(--seg); color:var(--label);"
        return (f'<div style="height:{h}px; padding:0 {pad}px; border-radius:999px; display:flex; align-items:center; gap:8px; font-size:{fs}px; '
                f'font-weight:600; white-space:nowrap; flex-shrink:0; {style}">{svg(icon, 13) if icon else ""}{label}</div>')

    def chip(self, label, on=False, menu=False):
        style = "background:var(--accent); color:var(--on-accent);" if on else "background:var(--seg); color:var(--label);"
        return (f'<div style="height:34px; padding:0 15px; border-radius:999px; display:flex; align-items:center; gap:5px; font-size:14px; font-weight:500; '
                f'white-space:nowrap; flex-shrink:0; {style}">{label}{svg("chev_down", 11, sw=1.8) if menu else ""}</div>')

    def riwayah_switch(self, tabs):
        items = "".join(
            f'<div style="flex:1; height:38px; border-radius:999px; display:flex; align-items:center; justify-content:center; gap:5px; font-size:14px; '
            f'font-weight:600;{" background:var(--seg-on); box-shadow:0 2px 8px rgba(0,0,0,0.12);" if on else ""}">{t}'
            f'<span style="font-size:12px; font-weight:400; color:var(--label2);">{sub}</span></div>' for t, sub, on in tabs)
        return (f'<div role="tablist" style="margin:14px 16px 4px; padding:3px; border-radius:999px; background:var(--seg); display:flex; flex-shrink:0;">'
                f'{items}</div>')

    def search(self, text):
        return (f'<div style="margin:0 16px; height:40px; border-radius:20px; background:var(--seg); display:flex; align-items:center; gap:8px; '
                f'padding:0 13px; color:var(--label2); font-size:17px; flex-shrink:0;">{svg("search", 16, sw=1.6)}{text}</div>')

    def kicker(self, text):
        return f'<div style="font-size:11px; font-weight:600; letter-spacing:0.05em; text-transform:uppercase; color:var(--label2);">{text}</div>'

    def queue_lead(self):
        return ""

    def queue_trail(self):
        return f'<div title="Drag to reorder" style="display:flex; color:var(--label3);">{svg("menu", 18, sw=1.4)}</div>'

    def queue_head(self):
        return (f'<div style="display:flex; align-items:center; gap:14px; padding:20px 16px 4px 20px; flex-shrink:0;">'
                f'<div style="font-size:24px; font-weight:700;">Queue</div><div style="flex:1;"></div>{self.circle("close", "Close", size=36)}</div>')

    def sheet(self, inner, top=118):
        return (f'<div style="position:absolute; z-index:30; inset:0; background:rgba(0,0,0,0.4);"></div>'
                f'<div style="position:absolute; z-index:31; left:0; right:0; bottom:0; top:{top}px; border-radius:38px 38px 0 0; background:var(--sheet); '
                f'overflow:hidden; display:flex; flex-direction:column;"><div style="width:36px; height:5px; border-radius:3px; background:var(--label3); '
                f'margin:6px auto 0; flex-shrink:0;"></div>{inner}</div>')

    # -- Now Playing
    def np_top(self):
        return '<div style="width:38px; height:5px; border-radius:3px; background:rgba(255,255,255,0.35); margin:64px auto 0; flex-shrink:0;"></div>'

    def np_scrub(self, el, rem, frac):
        return (f'<div title="Seek" style="padding:18px 28px 0; flex-shrink:0;"><div style="position:relative; height:7px; border-radius:4px; '
                f'background:rgba(255,255,255,0.2);"><div style="position:absolute; left:0; top:0; bottom:0; width:{frac}%; border-radius:4px; '
                f'background:rgba(255,255,255,0.88);"></div></div><div style="display:flex; justify-content:space-between; font-size:12px; '
                f'color:{NP_TEXT2}; margin-top:7px; font-variant-numeric:tabular-nums;"><span>{el}</span><span>{rem}</span></div></div>')

    def np_bottom(self):
        icon = lambda name, title: f'<div title="{title}" style="display:flex;">{svg(name, 22, sw=1.5)}</div>'
        return (f'<div style="display:flex; justify-content:space-between; align-items:center; padding:20px 54px 0; margin-bottom:44px; '
                f'color:rgba(255,255,255,0.78); flex-shrink:0;">{icon("more_h", "More actions")}{icon("airplay", "AirPlay")}{icon("queue_list", "Queue")}</div>')

    # -- menus and alerts
    def menu(self, items, width=250, title=None):
        out = []
        if title:
            out.append(f'<div style="padding:12px 16px 6px; font-size:13px; color:var(--label2);">{title}</div>')
        for it in items:
            if it is None:
                out.append('<div style="height:8px; background:var(--menu-sep);"></div>')
                continue
            label, icon, *flags = it
            color = "var(--danger)" if "danger" in flags else "var(--label)"
            lead = (svg("check", 14, "var(--label)", 1.8) if "check" in flags else "") if any(f in flags for f in ("check", "pad")) else ""
            lead_box = f'<div style="width:16px; display:flex;">{lead}</div>' if any(f in flags for f in ("check", "pad")) else ""
            trail = svg("chev_right", 13, "var(--label2)", 1.8) if "sub" in flags else (svg(icon, 19, color, 1.5) if icon else "")
            out.append(f'<div style="display:flex; align-items:center; gap:10px; height:46px; padding:0 18px 0 16px; font-size:17px; color:{color};'
                       f'{" border-top:0.5px solid var(--hairline);" if out and not out[-1].startswith("<div style=\"height:8px") and "first" not in flags else ""}">'
                       f'{lead_box}<div style="flex:1; white-space:nowrap;">{label}</div>{trail}</div>')
        return (f'<div style="width:{width}px; border-radius:20px; overflow:hidden; flex-shrink:0; background:var(--menu); backdrop-filter:var(--blur); '
                f'-webkit-backdrop-filter:var(--blur); box-shadow:0 18px 50px rgba(0,0,0,0.22);">{"".join(out)}</div>')

    def alert(self, title, message, buttons, field=None):
        fld = (f'<div style="margin-top:14px; height:40px; border-radius:12px; background:var(--seg); display:flex; align-items:center; padding:0 12px; '
               f'font-size:16px; color:{"var(--label)" if field[1] else "var(--label2)"};">{field[1] or field[0]}'
               f'{"<div style=\"width:2px; height:20px; margin-left:1px; background:var(--accent);\"></div>" if field[1] else ""}</div>') if field else ""
        btns = "".join(
            f'<div style="flex:1; height:48px; border-radius:24px; display:flex; align-items:center; justify-content:center; font-size:17px; font-weight:600; '
            f'{"background:var(--accent); color:var(--on-accent);" if kind == "pri" else ("background:var(--seg); color:var(--danger);" if kind == "danger" else "background:var(--seg); color:var(--label);")}">'
            f'{label}</div>' for label, kind in buttons)
        return (f'<div style="width:300px; border-radius:34px; padding:22px 18px 18px; box-sizing:border-box; text-align:center; background:var(--menu); '
                f'backdrop-filter:var(--blur); -webkit-backdrop-filter:var(--blur); box-shadow:0 18px 50px rgba(0,0,0,0.25);">'
                f'<div style="font-size:17px; font-weight:600;">{title}</div><div style="font-size:14px; color:var(--label2); margin-top:5px; line-height:1.4;">'
                f'{message}</div>{fld}<div style="display:flex; gap:10px; margin-top:18px;">{btns}</div></div>')

    # -- settings
    def settings(self):
        def group(rows, header=None, footer=None):
            inner = "".join(self.row("", f'<div style="font-size:17px;">{t}</div>', None, c, last=i == len(rows) - 1, h=52).replace("left:62px", "left:16px")
                            for i, (t, c) in enumerate(rows))
            head = f'<div style="padding:22px 36px 7px; font-size:13px; color:var(--label2); text-transform:uppercase;">{header}</div>' if header else ""
            foot = f'<div style="padding:7px 36px 0; font-size:13px; color:var(--label2); line-height:1.4;">{footer}</div>' if footer else ""
            return head + self.group([inner], "var(--sheet-card)") + foot
        menu_value = f'<div style="display:flex; align-items:center; gap:5px; font-size:17px; color:var(--label2);">Automatic{svg("updown", 12, sw=1.5)}</div>'
        body = (f'<div style="display:flex; align-items:center; height:56px; padding:0 16px; margin-top:12px; position:relative; flex-shrink:0;">'
                f'<div style="position:absolute; left:0; right:0; text-align:center; font-size:17px; font-weight:600;">Settings</div><div style="flex:1;"></div>'
                f'{self.circle("check", "Done", color="var(--on-accent)").replace("background:var(--glass)", "background:var(--accent)", 1)}</div>'
                + group([("Appearance", menu_value), ("Accent color", swatches(self))], "Appearance")
                + group([("Language", f'<div style="display:flex; align-items:center; gap:6px; font-size:17px; color:var(--label2);">English'
                                      f'{svg("external", 12, sw=1.5)}</div>')], "Language", "Opens iOS Settings, where Tilawa’s language is set.")
                + group([("Share crash reports", self.switch(False))], "Privacy", PRIVACY.format("iPhone’s model and iOS"))
                + group([("Version", '<div style="font-size:17px; color:var(--label2);">0.2.0</div>'), ("Acknowledgements", self.chevron())], "About"))
        return (f'<div style="position:absolute; z-index:30; inset:0; background:rgba(0,0,0,0.4);"></div><div style="position:absolute; z-index:31; left:0; right:0; top:62px; bottom:0; '
                f'border-radius:38px 38px 0 0; background:var(--sheet); display:flex; flex-direction:column; overflow:hidden;">{body}</div>')

    def swatch_size(self):
        return 28


# ---------------------------------------------------------------- Android (Jetpack Compose, Material 3)

class Android(Phone):
    key, folder, short, suffix = "android", "android", "Android", "Android · Material 3"
    W, H, R = 412, 915, 44
    H_HOME = 1390
    FONT = '"Roboto Flex", Roboto, system-ui, sans-serif'
    FONTS = bb.FONTS.replace("family=Amiri+Quran", "family=Roboto+Flex:opsz,wght@8..144,300..800&amp;family=Noto+Serif:wght@500&amp;family=Amiri+Quran", 1)
    BODY_BG = "#E4E9E6"
    SHEET_BG = "var(--board)"
    WIN_R, CARD_R, CTRL_R = 28, 16, 12
    HERO_R, HERO_BG = 24, "card"
    ROW_FS, PAD = 16, 16
    LEAD, LEAD_R, LEAD_BG, LEAD_FG = 40, 20, "var(--acc-c)", "var(--on-acc-c)"
    GRID_EXTRA = ""
    SWITCH = (52, 32)
    NP_ART = 316
    NP_PLAY = "width:88px; height:68px; border-radius:26px; background:var(--np-acc);"
    NP_PLAY_FG = "#06100C"
    MORE_GLYPH = "⋮"
    GLASS_PROP = None
    PROPS = {k: v for k, v in bb.Mac.PROPS.items() if k != "liquidGlass"}
    ACCENTS = {"System": {"light": "#3F5F90", "dark": "#A8C8FF", "onLight": "#FFFFFF", "onDark": "#0A305F",
                          "cLight": "#D6E3FF", "cDark": "#3A4760", "oncLight": "#0F1C2E", "oncDark": "#D6E3FF"},
               "Green": {"light": "#1B7A5A", "dark": "#8AD8B5", "onLight": "#FFFFFF", "onDark": "#003826",
                         "cLight": "#CDE9DB", "cDark": "#2F4A3F", "oncLight": "#0B3A2B", "oncDark": "#CDE9DB"},
               "Gold": {"light": "#97762B", "dark": "#E8C46E", "onLight": "#FFFFFF", "onDark": "#3D2E00",
                        "cLight": "#F6E3BA", "cDark": "#56451A", "oncLight": "#2A1F04", "oncDark": "#F6E3BA"}}
    LIGHT = {
        "--bg": "#F8FAF8", "--card": "#ECEFEC", "--card-hi": "#E6E9E6", "--card-low": "#F2F4F2", "--board": "#DCE2DE",
        "--label": "#191C1B", "--label2": "#414846", "--label3": "#717876", "--outline": "#717876", "--hairline": "#C1C8C5",
        "--seg": "#E1E3E1", "--subtle": "rgba(25,28,27,0.06)", "--danger": "#BA1A1A",
        "--acc-c": "#CDE9DB", "--on-acc-c": "#0B3A2B", "--num-font": "'Noto Serif', Georgia, serif",
        **GREEN_NP,
    }
    DARK = {
        "--bg": "#111413", "--card": "#1D201F", "--card-hi": "#272B29", "--card-low": "#191C1B", "--board": "#232826",
        "--label": "#E1E3E1", "--label2": "#C1C8C5", "--label3": "#8B9290", "--outline": "#8B9290", "--hairline": "#414846",
        "--seg": "#323634", "--subtle": "rgba(225,227,225,0.08)", "--danger": "#FFB4AB",
        "--acc-c": "#2F4A3F", "--on-acc-c": "#CDE9DB", "--num-font": "'Noto Serif', Georgia, serif",
        **GREEN_NP,
    }

    # -- device
    def status_bar(self, light=False):
        c = "#FFFFFF" if light else "var(--label)"
        icons = ('<svg width="16" height="16" viewBox="0 0 16 16" fill="currentColor"><path d="M8 3.2c2.6 0 5 1 6.8 2.6L8 13.4 1.2 5.8A10.2 10.2 0 0 1 '
                 '8 3.2Z"></path></svg><svg width="16" height="16" viewBox="0 0 16 16" fill="currentColor"><path d="M14.4 2.4v11.2H3.2Z"></path></svg>'
                 '<svg width="10" height="16" viewBox="0 0 10 16" fill="currentColor"><rect x="1" y="2.4" width="8" height="12.4" rx="1.6"></rect>'
                 '<rect x="3.4" y="1" width="3.2" height="2" rx=".6"></rect></svg>')
        return (f'<div style="position:absolute; z-index:40; top:0; left:0; right:0; height:40px; display:flex; align-items:center; justify-content:space-between; '
                f'padding:0 22px 0 26px; box-sizing:border-box; color:{c}; font-size:14px; font-weight:500; pointer-events:none;"><div>9:41</div>'
                f'<div style="display:flex; gap:6px; align-items:center;">{icons}</div></div><div style="position:absolute; z-index:41; top:14px; left:50%; '
                f'margin-left:-6px; width:12px; height:12px; border-radius:50%; background:#000000;"></div>')

    def indicator(self, light=False):
        return (f'<div style="position:absolute; z-index:40; bottom:9px; left:50%; margin-left:-54px; width:108px; height:4px; border-radius:2px; '
                f'background:{"#FFFFFF" if light else "var(--label)"}; opacity:0.6;"></div>')

    # -- chrome: navigation bar with the compact player above it
    def tabbar(self, active):
        items = "".join(
            f'<div style="flex:1; display:flex; flex-direction:column; align-items:center; gap:4px; font-size:12px; font-weight:{700 if label == active else 500}; '
            f'color:{"var(--label)" if label == active else "var(--label2)"};"><div style="width:64px; height:32px; border-radius:16px; display:flex; '
            f'align-items:center; justify-content:center;{" background:var(--acc-c); color:var(--on-acc-c);" if label == active else ""}">{svg(icon, 22, sw=1.5)}</div>'
            f'<div>{label}</div></div>' for icon, label in (("home", "Home"), ("person", "Reciters"), ("books", "Library")))
        return (f'<div role="tablist" style="position:absolute; z-index:20; left:0; right:0; bottom:0; height:104px; padding:12px 0 24px; box-sizing:border-box; '
                f'background:var(--card); display:flex;">{items}</div>')

    def mini(self, state="playing", bottom=112):
        n, sub, frac = 2, "Saad Al-Ghamdi · Āyah 172 of 286", 51
        main = svg("pause_big", 18)
        if state == "paused":
            main = svg("play_big", 18)
        elif state == "buffering":
            main = self.spinner(18, "var(--on-acc-c)", "rgba(0,0,0,0.08)")
        elif state == "failed":
            sub, main = '<span style="color:var(--danger);">Couldn’t play · Tap to retry</span>', svg("refresh", 18, sw=1.5)
        elif state == "untimed":
            n, sub, frac = 67, "Maher Al Muaiqly · 1:41 of 5:26", 31
        return (f'<div title="Now Playing" style="position:absolute; z-index:20; left:8px; right:8px; bottom:{bottom}px; height:66px; border-radius:18px; '
                f'background:var(--card-hi); display:flex; align-items:center; gap:12px; padding:0 14px 0 9px; overflow:hidden; '
                f'box-shadow:0 2px 6px rgba(0,0,0,0.12);">{self.surah_art(n, 48, 12)}<div style="flex:1; min-width:0; line-height:1.3;">'
                f'{clip(SURAHS[n][0], 14, "var(--label)", 600)}{clip(sub, 12.5)}</div><div style="width:48px; height:42px; border-radius:14px; '
                f'background:var(--acc-c); color:var(--on-acc-c); display:flex; align-items:center; justify-content:center;">{main}</div>'
                f'<div style="display:flex;">{svg("next", 22)}</div><div style="position:absolute; left:0; bottom:0; height:3px; width:{frac}%; '
                f'background:var(--accent);"></div></div>')

    def chrome(self, active, state="playing"):
        return self.mini(state) + self.tabbar(active)

    # -- bars
    def circle(self, icon, title, on_dark=False, color=None, size=48):
        return (f'<div title="{title}" style="width:{size}px; height:{size}px; flex-shrink:0; display:flex; align-items:center; justify-content:center; '
                f'color:{"#FFFFFF" if on_dark else (color or "var(--label2)")};">{svg(icon, 22, sw=1.5)}</div>')

    def capsule(self, label, title=None, bold=False, color="var(--accent-fg)"):
        return (f'<div title="{title or label}" style="height:40px; padding:0 12px; display:flex; align-items:center; font-size:14px; font-weight:500; '
                f'color:{color};">{label}</div>')

    def top(self, title, back=False, actions=(), large=True, overlay=False):
        left = self.circle("back_arrow", "Back", on_dark=overlay) if back else ""
        shown = "" if overlay else (title if title else "")
        name = (f'<div style="flex:1; min-width:0; padding-left:{4 if back else 12}px; font-size:22px; font-weight:400; white-space:nowrap; '
                f'overflow:hidden; text-overflow:ellipsis;">{shown}</div>')
        bar = (f'<div style="display:flex; align-items:center; height:64px; padding:0 4px; flex-shrink:0;">{left}{name}{"".join(actions)}</div>')
        if overlay:
            return f'<div style="position:absolute; z-index:12; top:40px; left:0; right:0;">{bar}</div>'
        return f'<div style="height:40px; flex-shrink:0;"></div>{bar}'

    def column(self, inner, extra=""):
        return f'<div style="position:absolute; inset:0; display:flex; flex-direction:column; overflow:hidden;{extra}">{inner}</div>'

    def sec(self, title, link=None, count=None):
        cnt = f'<div style="font-size:14px; color:var(--label2);">{count}</div>' if count else ""
        ln = f'<div style="margin-left:auto; font-size:14px; font-weight:500; color:var(--accent-fg);">{link}</div>' if link else ""
        return (f'<div style="display:flex; align-items:baseline; gap:8px; padding:24px 20px 8px; flex-shrink:0;">'
                f'<div style="font-size:20px; font-weight:500;">{title}</div>{cnt}{ln}</div>')

    def sub_label(self, text, link=None):
        ln = f'<div style="margin-left:auto; font-size:14px; font-weight:500; color:var(--accent-fg);">{link}</div>' if link else ""
        return (f'<div style="display:flex; align-items:baseline; padding:14px 20px 6px; font-size:14px; font-weight:600; color:var(--accent-fg); '
                f'flex-shrink:0;"><div>{text}</div>{ln}</div>')

    def group(self, rows, surface=None):
        return f'<div style="display:flex; flex-direction:column; flex-shrink:0;">{"".join(rows)}</div>'

    def row(self, lead, title, sub=None, trail="", on=False, last=False, h=None):
        sub_html = f'<div style="margin-top:2px;">{clip(sub, 14)}</div>' if sub else ""
        style = " background:var(--acc-c); border-radius:16px; margin:0 8px; padding-left:8px; padding-right:8px;" if on else ""
        return (f'<div style="position:relative; display:flex; align-items:center; gap:16px; min-height:{h or (72 if sub else 56)}px; padding:8px 16px; '
                f'box-sizing:border-box; flex-shrink:0;{style}">{lead}<div style="flex:1; min-width:0; line-height:1.3;">{title}{sub_html}</div>{trail}</div>')

    def tile(self, n, playing=False):
        return self.number_tile(n, 40, playing)

    def number_tile(self, n, size=40, playing=False):
        inner = self.eq().replace("var(--accent-fg)", "var(--on-accent)") if playing else n
        fill = "background:var(--accent); color:var(--on-accent);" if playing else "background:var(--acc-c); color:var(--on-acc-c);"
        return (f'<div style="width:{size}px; height:{size}px; border-radius:12px; flex-shrink:0; {fill} '
                f'display:flex; align-items:center; justify-content:center; font-family:var(--num-font); font-size:{round(size * 0.4)}px; '
                f'font-variant-numeric:tabular-nums lining-nums;">{inner}</div>')

    def tag(self, text, kind="accent", icon=None):
        style = "background:var(--acc-c); color:var(--on-acc-c);" if kind == "accent" else "background:var(--seg); color:var(--label2);"
        ic = svg(icon, 9, sw=1.3) if icon else ""
        return (f'<div style="display:flex; align-items:center; gap:4px; padding:2px 7px; border-radius:6px; {style} font-size:11px; font-weight:600; '
                f'white-space:nowrap; flex-shrink:0;">{ic}{text}</div>')

    def more(self):
        return f'<div title="More actions" style="display:flex; color:var(--label2); flex-shrink:0;">{svg("more_v", 20)}</div>'

    def chevron(self, value=None):
        return f'<div style="font-size:14px; color:var(--label2);">{value or ""}</div>'

    def btn(self, label, icon=None, kind="pri", size="md"):
        h, fs, pad = (44, 15, 22) if size == "md" else (36, 14, 16)
        style = {"pri": "background:var(--accent); color:var(--on-accent);", "tonal": "background:var(--acc-c); color:var(--on-acc-c);"}.get(
            kind, "box-shadow:inset 0 0 0 1px var(--outline); color:var(--accent-fg);")
        return (f'<div style="height:{h}px; padding:0 {pad}px; border-radius:999px; display:flex; align-items:center; gap:8px; font-size:{fs}px; '
                f'font-weight:500; white-space:nowrap; flex-shrink:0; {style}">{svg(icon, 14) if icon else ""}{label}</div>')

    def chip(self, label, on=False, menu=False):
        style = ("background:var(--acc-c); color:var(--on-acc-c);" if on else "box-shadow:inset 0 0 0 1px var(--outline); color:var(--label2);")
        lead = svg("check", 14, sw=1.8) if on else ""
        return (f'<div style="height:32px; padding:0 {12 if on else 16}px; border-radius:8px; display:flex; align-items:center; gap:7px; font-size:14px; '
                f'font-weight:500; white-space:nowrap; flex-shrink:0; {style}">{lead}{label}{svg("chev_down", 12, sw=1.8) if menu else ""}</div>')

    def riwayah_switch(self, tabs):
        items = "".join(
            f'<div style="display:flex; flex-direction:column; align-items:center; padding:12px 18px 0; color:{"var(--accent-fg)" if on else "var(--label2)"};">'
            f'<div style="display:flex; align-items:baseline; gap:5px; font-size:14px; font-weight:{600 if on else 500};">{t}<span style="font-size:12px; '
            f'font-weight:400;">{sub}</span></div><div style="height:3px; width:100%; margin-top:12px; border-radius:3px 3px 0 0; '
            f'background:{"var(--accent)" if on else "transparent"};"></div></div>' for t, sub, on in tabs)
        return (f'<div role="tablist" style="display:flex; margin-top:10px; padding:0 4px; border-bottom:1px solid var(--hairline); flex-shrink:0;">'
                f'{items}</div>')

    def search(self, text, trailing=""):
        return (f'<div style="margin:6px 16px 4px; height:56px; border-radius:28px; background:var(--card-hi); display:flex; align-items:center; gap:14px; '
                f'padding:0 6px 0 18px; color:var(--label2); font-size:16px; flex-shrink:0;">{svg("search", 20, sw=1.6)}<div style="flex:1;">{text}</div>'
                f'{trailing}</div>')

    def kicker(self, text):
        return f'<div style="font-size:12px; font-weight:500; letter-spacing:0.02em; color:var(--label2);">{text}</div>'

    def switch(self, on=True):
        track = "background:var(--accent);" if on else "background:var(--seg); box-shadow:inset 0 0 0 2px var(--outline);"
        knob = ("right:4px; width:24px; height:24px; top:4px; background:var(--on-accent);" if on else
                "left:8px; width:16px; height:16px; top:8px; background:var(--outline);")
        return (f'<div role="switch" style="width:52px; height:32px; border-radius:16px; flex-shrink:0; position:relative; {track}">'
                f'<div style="position:absolute; border-radius:50%; {knob}"></div></div>')

    def queue_lead(self):
        return f'<div title="Drag to reorder" style="display:flex; color:var(--label3); margin-right:-6px;">{svg("grip", 16)}</div>'

    def queue_trail(self):
        return self.more()

    def queue_head(self):
        return (f'<div style="display:flex; align-items:center; gap:14px; padding:12px 20px 4px 24px; flex-shrink:0;">'
                f'<div style="font-size:22px; font-weight:400;">Queue</div></div>')

    def sheet(self, inner, top=96):
        return (f'<div style="position:absolute; z-index:30; inset:0; background:rgba(0,0,0,0.32);"></div>'
                f'<div style="position:absolute; z-index:31; left:0; right:0; bottom:0; top:{top}px; border-radius:28px 28px 0 0; background:var(--card-low); '
                f'overflow:hidden; display:flex; flex-direction:column;"><div style="width:32px; height:4px; border-radius:2px; background:var(--outline); '
                f'opacity:0.5; margin:16px auto 6px; flex-shrink:0;"></div>{inner}</div>')

    # -- Now Playing
    def np_top(self):
        return (f'<div style="display:flex; align-items:center; gap:8px; padding:48px 12px 0; text-align:center; flex-shrink:0;">'
                f'{self.circle("chev_down", "Collapse", on_dark=True)}<div style="flex:1; line-height:1.35;"><div style="font-size:11px; '
                f'letter-spacing:0.06em; text-transform:uppercase; color:{NP_TEXT2};">Playing from</div><div style="font-size:14px; font-weight:500;">'
                f'Saad Al-Ghamdi · Ḥafṣ</div></div>{self.circle("more_v", "More actions", on_dark=True)}</div>')

    def np_scrub(self, el, rem, frac):
        return (f'<div title="Seek" style="padding:18px 28px 0; flex-shrink:0;"><div style="position:relative; height:16px; display:flex; align-items:center;">'
                f'<div style="position:absolute; left:0; right:0; height:5px; border-radius:3px; background:rgba(255,255,255,0.2);"></div>'
                f'<div style="position:absolute; left:0; width:{frac}%; height:5px; border-radius:3px; background:var(--np-acc);"></div>'
                f'<div style="position:absolute; left:{frac}%; margin-left:-9px; width:18px; height:18px; border-radius:50%; background:var(--np-acc);"></div>'
                f'</div><div style="display:flex; justify-content:space-between; font-size:12px; color:{NP_TEXT2}; margin-top:6px; '
                f'font-variant-numeric:tabular-nums;"><span>{el}</span><span>{rem}</span></div></div>')

    def np_bottom(self):
        return (f'<div style="display:flex; justify-content:space-between; align-items:center; padding:18px 24px 0; margin-bottom:40px; '
                f'color:rgba(255,255,255,0.85); flex-shrink:0;"><div title="Output" style="display:flex; align-items:center; gap:7px; height:36px; '
                f'padding:0 14px; border-radius:18px; background:rgba(255,255,255,0.1); font-size:13.5px;">{svg("phone", 16, sw=1.5)}This phone</div>'
                f'<div title="Queue" style="display:flex; align-items:center; gap:8px; height:36px; padding:0 12px; font-size:14px; font-weight:500;">'
                f'{svg("queue_list", 20, sw=1.5)}Up next</div></div>')

    # -- menus and dialogs
    def menu(self, items, width=240, title=None):
        out = []
        for it in items:
            if it is None:
                out.append('<div style="height:1px; margin:8px 0; background:var(--hairline);"></div>')
                continue
            label, icon, *flags = it
            color = "var(--danger)" if "danger" in flags else "var(--label)"
            lead = svg("check", 16, "var(--label)", 1.8) if "check" in flags else ""
            lead_box = f'<div style="width:20px; display:flex;">{lead}</div>' if any(f in flags for f in ("check", "pad")) else (
                f'<div style="display:flex; color:var(--label2);">{svg(icon, 20, sw=1.5)}</div>' if icon else "")
            trail = svg("chev_right", 14, "var(--label2)", 1.8) if "sub" in flags else ""
            out.append(f'<div style="display:flex; align-items:center; gap:14px; height:48px; padding:0 16px; font-size:15px; color:{color};">'
                       f'{lead_box}<div style="flex:1; white-space:nowrap;">{label}</div>{trail}</div>')
        return (f'<div style="width:{width}px; padding:8px 0; border-radius:16px; flex-shrink:0; background:var(--card-hi); '
                f'box-shadow:0 4px 16px rgba(0,0,0,0.18);">{"".join(out)}</div>')

    def action_sheet(self, header, items):
        rows = "".join(
            f'<div style="display:flex; align-items:center; gap:18px; height:56px; padding:0 24px; font-size:16px;">'
            f'<div style="display:flex; color:var(--label2);">{svg(icon, 22, sw=1.5)}</div>{label}</div>' for label, icon in items)
        return header + f'<div style="height:1px; margin:6px 0; background:var(--hairline); flex-shrink:0;"></div>' + rows

    def alert(self, title, message, buttons, field=None):
        fld = (f'<div style="position:relative; margin-top:18px; height:56px; border-radius:6px; box-shadow:inset 0 0 0 2px var(--accent); display:flex; '
               f'align-items:center; padding:0 16px; font-size:16px;">{field[1]}<div style="width:2px; height:22px; margin-left:1px; background:var(--accent);"></div>'
               f'<div style="position:absolute; left:12px; top:-8px; padding:0 4px; background:var(--card-hi); font-size:12px; color:var(--accent-fg);">{field[0]}'
               f'</div></div>') if field else ""
        btns = "".join(f'<div style="height:40px; padding:0 12px; display:flex; align-items:center; font-size:14px; font-weight:500; '
                       f'color:{"var(--danger)" if kind == "danger" else "var(--accent-fg)"};">{label}</div>' for label, kind in buttons)
        return (f'<div style="width:312px; border-radius:28px; padding:24px 24px 18px; box-sizing:border-box; background:var(--card-hi); '
                f'box-shadow:0 8px 28px rgba(0,0,0,0.22);"><div style="font-size:24px; font-weight:400;">{title}</div><div style="font-size:14px; '
                f'color:var(--label2); margin-top:14px; line-height:1.45;">{message}</div>{fld}<div style="display:flex; justify-content:flex-end; gap:4px; '
                f'margin-top:22px;">{btns}</div></div>')

    # -- settings
    def settings(self):
        def item(title, sub=None, control=""):
            return self.row("", f'<div style="font-size:16px;">{title}</div>', sub, control)
        body = (self.top("Settings", back=True)
                + self.sub_label("Appearance") + item("Theme", "System default")
                + self.row("", '<div style="font-size:16px;">Accent color</div>', None, swatches(self))
                + self.sub_label("Language") + item("App language", "English")
                + self.sub_label("Privacy") + item("Share crash reports", PRIVACY.format("phone’s model and Android"), self.switch(False))
                .replace("white-space:nowrap; overflow:hidden; text-overflow:ellipsis;", "line-height:1.4;", 1)
                + self.sub_label("About") + item("Version", "0.2.0"))
        return self.column(body)

    def swatch_size(self):
        return 30


def swatches(P):
    size = P.swatch_size()
    colors = {"System": P.ACCENTS["System"]["light"], "Green": "#1B7A5A", "Gold": "#97762B"}
    out = []
    for name, c in colors.items():
        fill = ("conic-gradient(#3F5F90 0 25%, #1B7A5A 0 50%, #97762B 0 75%, #8C4A60 0)" if P.key == "android" and name == "System" else c)
        ring = " box-shadow:0 0 0 2px var(--bg), 0 0 0 4px var(--label3);" if name == "Green" else ""
        out.append(f'<div title="{name}" style="width:{size}px; height:{size}px; border-radius:50%; background:{fill};{ring}"></div>')
    return f'<div style="display:flex; gap:14px; align-items:center; padding-right:4px;">{"".join(out)}</div>'


# ---------------------------------------------------------------- screens

def home_body(P):
    recent = [P.surah_row(n, sub.split(" · ")[0], P.when(when), last=i == 2) for i, (n, sub, _, _, _, when, _) in enumerate(HISTORY[0][1])]
    surahs = [P.surah_row(n, f"{rec} · {style}", P.when(time), last=i == 2) for i, (n, rec, style, time, _) in enumerate(FAVORITES[:3])]
    reciters = P.strip(P.reciter_tile(r, 104) for r in (BASIT, GHAMDI))
    if P.key == "ios":
        top = P.top("Home", actions=[P.circle("gear", "Settings")])
    else:
        top = '<div style="height:44px; flex-shrink:0;"></div>' + P.search("Search reciters and surahs", P.circle("gear", "Settings"))
    return (top + P.spacer(6) + P.hero(False) + P.sec("Recently played", "History") + P.group(recent)
            + P.sec("Favorites", "See all") + P.sub_label("Surahs") + P.group(surahs) + P.sub_label("Reciters") + reciters
            + P.sec("Featured reciters", "See all") + P.strip(P.featured_card(r) for r in RECITERS[:4]))


def s_home(P):
    return P.screen("Home", P.column(home_body(P)), P.chrome("Home", "paused"), h=P.H_HOME)


def s_reciters(P):
    cards = P.grid(P.grid_card(r) for r in RECITERS[:6])
    head = (P.top("Reciters", actions=[P.circle("filter", "Filter")]) + P.search("Search 245 reciters")
            + '<div style="display:flex; align-items:center; gap:8px; padding:14px 20px 10px; font-size:13px; color:var(--label2); flex-shrink:0;">'
              'All riwayāt · All recordings<div style="flex:1;"></div>245 reciters</div>')
    return P.screen("Reciters", P.column(head + cards), P.chrome("Reciters"))


def dark_scope(P):
    """Inline CSS that gives one element the dark palette, so a page can sit on Now Playing's background in either appearance."""
    mix = lambda pct: f"color-mix(in srgb, var(--np-acc) {pct}%, transparent)"
    return ("".join(f"{k}:{v[0] if isinstance(v, tuple) else v}; " for k, v in P.dark.items())
            + f"--accent-fg:var(--np-acc); --accent-soft:{mix(18)}; --accent-wash:{mix(12)}; --accent-border:{mix(42)}; color:var(--label);")


def reciter_body(P, starred=(1,)):
    r = BASIT
    cover = (f'<div style="height:{250 if P.key == "ios" else 236}px; display:flex; align-items:center; justify-content:center; flex-shrink:0;">'
             f'{reciter_ink(r.art, 96)}</div>')
    actions = [P.circle("more_h" if P.key == "ios" else "more_v", "More actions", on_dark=True)]
    rows = [P.surah_row(n, f"{SURAHS[n][2]} āyāt · {BASIT_TIMES[n - 1]}", P.star(True, 14) + P.more() if n in starred else P.more(), last=n == 7)
            for n in range(1, 8)]
    summary = (f'<div style="display:flex; align-items:center; gap:8px; padding:8px 18px 8px; font-size:13px; color:var(--label2); flex-shrink:0;">'
               f'{P.tag("Default")}<span>Murattal · 114 surahs</span><div style="flex:1;"></div>{P.tag("Verse Sync", icon="sync")}</div>')
    body = (cover + P.top(r.en, back=True, actions=actions, overlay=True)
            + f'<div style="text-align:center; padding:16px 16px 4px; flex-shrink:0;"><div style="font-size:25px; font-weight:{P.FW_TITLE if P.key == "ios" else 500};">'
              f'{r.en}</div>{P.arabic(r.ar, 16)}<div style="display:flex; gap:10px; justify-content:center; margin-top:12px;">'
              f'{P.round_btn("star_fill", "Remove from Favorites", "var(--accent-fg)")}{P.btn("Start", "play", "pri")}'
              f'{P.round_btn("download", "Download", disabled=True)}</div></div>'
            + P.riwayah_switch([("Ḥafṣ", "ʿan ʿĀṣim", True), ("Warsh", "ʿan Nāfiʿ", False)])
            + f'<div style="display:flex; gap:8px; padding:10px 16px 2px; flex-shrink:0;">{P.chip("Murattal", True)}{P.chip("Mujawwad")}</div>'
            + summary + (P.group(rows) if P.key == "android" else
                         f'<div style="margin-top:2px; background:var(--card); flex-shrink:0;">{"".join(rows)}</div>'))
    return body


def reciter_page(P):
    """The reciter page on Now Playing's background, dark in either appearance."""
    return P.column(reciter_body(P), f" background:{NP_BG}; {dark_scope(P)}")


def s_reciter(P):
    return P.screen("Reciter", reciter_page(P), P.chrome("Reciters"), light_top=True)


def s_now_playing(P):
    return P.screen("Now Playing", P.now_playing(), light_top=True, light_bottom=True)


def s_queue(P):
    return P.screen("Queue", P.now_playing(), P.sheet(P.queue_body()), light_top=True)


def s_library(P):
    top = P.top("Library", actions=[P.circle("plus", "New Collection")])
    main = [P.row(P.lead_icon("clock"), P.text_title("History"), None, P.chevron("10")),
            P.row(P.lead_icon("star_fill"), P.text_title("Favorites"), None, P.chevron("11"), last=True)]
    cols = [P.row(P.lead_icon("stack", "ornament"), P.text_title(name), None, P.chevron(str(count))) for name, count in COLLECTIONS]
    cols.append(P.row(P.lead_icon("plus", "neutral"), clip("New Collection", P.ROW_FS, "var(--accent-fg)"), last=True))
    body = top + P.spacer(4) + P.group(main) + P.sub_label("Collections") + P.group(cols)
    return P.screen("Library", P.column(body), P.chrome("Library"))


def history_rows(P, items, swipe=None):
    rows = []
    for i, (n, sub, heard, dur, _, when, star) in enumerate(items):
        trail = (P.star(True, 13) if star else "") + P.when(when) + (P.more() if P.key == "android" else "")
        row = P.surah_row(n, f"{sub.split(' · ')[0]} · {heard} / {dur}", trail, last=i == len(items) - 1)
        if i == swipe:
            row = (f'<div style="position:relative; overflow:hidden; background:var(--danger);"><div style="position:absolute; right:0; top:0; bottom:0; width:86px; '
                   f'display:flex; flex-direction:column; align-items:center; justify-content:center; gap:3px; color:#FFFFFF; font-size:12px; font-weight:600;">'
                   f'{svg("trash", 18, sw=1.6)}Remove</div><div style="position:relative; transform:translateX(-86px); background:var(--card);">{row}</div></div>')
        rows.append(row)
    return P.group(rows)


def s_history(P):
    actions = ([P.capsule("Clear", "Clear History")] if P.key == "ios" else [P.circle("more_v", "More actions")])
    body = P.top("History", back=True, actions=actions) + P.spacer(4) + P.hero(True, home=False)
    for day, items in HISTORY[:2]:
        body += P.sub_label(day) + history_rows(P, items, 1 if (P.key == "ios" and day == "Today") else None)
    return P.screen("History", P.column(body), P.chrome("Library"))


def s_favorites(P):
    tile = P.ornament_tile(svg("star_fill", 40, "var(--accent-fg)"), 96, "var(--accent-soft)", "var(--accent-fg)")
    rows = [P.surah_row(n, f"{rec} · {style} · {time}", P.more(), on=i == 0, last=i == 5) for i, (n, rec, style, time, _) in enumerate(FAVORITES[:6])]
    more = P.circle("more_h" if P.key == "ios" else "more_v", "More actions")
    body = (P.top("", back=True, actions=[more], large=False) + P.collection_hero(tile, "Pinned collection", "Favorites", "9 surahs · 2 reciters")
            + P.sub_label("Reciters") + P.strip(P.reciter_tile(r, 104) for r in (GHAMDI, BASIT)) + P.sub_label("Surahs") + P.group(rows))
    return P.screen("Favorites", P.column(body), P.chrome("Library"))


def collection_body(P):
    tile = P.ornament_tile(svg("stack", 38, "var(--orn-b)", 1.2), 96)
    rows = [P.surah_row(n, f"{rec} · {style} · {time}", (P.star(True, 13) if star else "") + P.more(), last=i == 6,
                        lead_extra=P.queue_lead() if P.key == "android" else "")
            for i, (n, rec, style, time, star) in enumerate(NIGHT[:7])]
    more = P.circle("more_h" if P.key == "ios" else "more_v", "Collection actions")
    return (P.top("", back=True, actions=[more], large=False)
            + P.collection_hero(tile, "Collection", "Night Recitation", "10 recitations · updated 5 hours ago") + P.spacer(14) + P.group(rows))


def s_collection(P):
    return P.screen("Collection — Night Recitation", P.column(collection_body(P)), P.chrome("Library"))


def s_settings(P):
    if P.key == "ios":  # a sheet from Home's gear
        return P.screen("Settings", P.column(home_body(P)), P.chrome("Home", "paused") + P.settings(), light_top=True)
    return P.screen("Settings", P.settings())


# -- sheet boards

def row_header(P):
    """The row a menu acts on, as the menu shows it."""
    return P.row(P.tile(36), P.names(36), "Abdul Basit Abdul Samad · Mujawwad · 35:09", last=True)


def s_menus(P):
    surah_items = [("Play", "play"), ("Play Next", "play_next"), ("Add to Queue", "add_queue"), None, ("Go to Reciter", "person"),
                   ("Go to Recording", "music"), None, ("Add to Favorites", "star"), ("Add to Collection", "stack_plus", "sub")]
    collection_items = [("New Collection…", "plus"), None, ("Night Recitation", None, "check"), ("Ramadan Time", None, "pad")]
    dim = '<div style="position:absolute; inset:0; z-index:25; background:rgba(0,0,0,0.25); backdrop-filter:blur(6px); -webkit-backdrop-filter:blur(6px);"></div>'
    base = reciter_page(P)
    if P.key == "ios":
        lifted = (f'<div style="position:absolute; z-index:30; left:16px; right:16px; top:330px; border-radius:18px; overflow:hidden; background:var(--card); '
                  f'box-shadow:0 12px 40px rgba(0,0,0,0.25);">{row_header(P)}</div>')
        ctx = lifted + f'<div style="position:absolute; z-index:30; left:16px; top:410px;">{P.menu(surah_items)}</div>'
        sub = lifted + f'<div style="position:absolute; z-index:30; left:16px; top:410px;">{P.menu([("Add to Collection", "chev_left", "first")] + [None] + collection_items)}</div>'
        filt = P.menu([("All riwayāt", None, "check"), ("Ḥafṣ ʿan ʿĀṣim", None, "pad"), ("Warsh ʿan Nāfiʿ", None, "pad"), ("Qālūn ʿan Nāfiʿ", None, "pad"),
                       ("More Riwayāt", None, "pad", "sub"), None, ("All recordings", None, "check"), ("Murattal", None, "pad"), ("Mujawwad", None, "pad"),
                       ("Muʿallim", None, "pad"), None, ("Verse Sync only", "sync", "pad")], 262)
        reciters = s_reciters(P)
        panels = [
            ("Long press a surah: context menu over the lifted row", P.screen("Menu", base, P.chrome("Reciters") + dim + ctx, light_top=True)),
            ("Add to Collection opens in place, with New Collection first", P.screen("Menu", base, P.chrome("Reciters") + dim + sub, light_top=True)),
            ("Reciters: the filter menu from the toolbar", reciters.replace('<div style="position:absolute; z-index:40; top:0;',
                                                                             dim + f'<div style="position:absolute; z-index:30; right:16px; top:104px;">{filt}</div>'
                                                                             '<div style="position:absolute; z-index:40; top:0;', 1)),
            ("New Collection alert", P.screen("Alert", base, P.chrome("Reciters") + dim + '<div style="position:absolute; z-index:30; inset:0; display:flex; align-items:center; '
                                              'justify-content:center;">' + P.alert("New Collection", "Name the collection. You can rename it later.",
                                                                                    [("Cancel", "sec"), ("Create", "pri")], ("Name", "Fajr")) + '</div>', light_top=True)),
            ("Delete confirmation from a collection’s ⋯ menu", P.screen("Alert", P.column(collection_body(P)), P.chrome("Library") + dim + '<div style="position:absolute; z-index:30; inset:0; '
                                                                         'display:flex; align-items:center; justify-content:center;">' + P.alert(
                "Delete “Ramadan Time”?", "Its 12 recitations stay in History and Favorites. This can’t be undone.", [("Cancel", "sec"), ("Delete", "danger")]) + '</div>')),
        ]
    else:
        header = (f'<div style="flex-shrink:0;">{row_header(P)}</div>')
        actions = [("Play next", "play_next"), ("Add to queue", "add_queue"), ("Go to reciter", "person"), ("Go to recording", "music"),
                   ("Add to favorites", "star"), ("Add to collection", "stack_plus")]
        add_rows = ("".join(f'<div style="display:flex; align-items:center; gap:18px; height:56px; padding:0 24px; font-size:16px;">{lead}{label}'
                            f'<div style="flex:1;"></div>{trail}</div>' for lead, label, trail in [
                                (f'<div style="display:flex; color:var(--label2);">{svg("plus", 22, sw=1.6)}</div>', "New collection", ""),
                                (P.lead_icon("stack", "ornament"), "Night Recitation", svg("check", 18, "var(--accent-fg)", 1.8)),
                                (P.lead_icon("stack", "ornament"), "Ramadan Time", "")]))
        filt = P.menu([("All riwayāt", None, "check"), ("Ḥafṣ ʿan ʿĀṣim", None, "pad"), ("Warsh ʿan Nāfiʿ", None, "pad"), ("Qālūn ʿan Nāfiʿ", None, "pad"),
                       ("More riwayāt", None, "pad", "sub"), None, ("All recordings", None, "check"), ("Murattal", None, "pad"), ("Mujawwad", None, "pad"),
                       ("Muʿallim", None, "pad"), None, ("Verse Sync only", "sync", "pad")], 262)
        reciters = s_reciters(P)
        panels = [
            ("Long press a surah: modal bottom sheet of actions", P.screen("Menu", base, P.chrome("Reciters") + P.sheet(P.action_sheet(header, actions), 440), light_top=True)),
            ("Add to collection: a second sheet, New collection first", P.screen("Menu", base, P.chrome("Reciters") + P.sheet(
                '<div style="padding:4px 24px 10px; font-size:22px;">Add to collection</div>' + add_rows, 630), light_top=True)),
            ("Reciters: the filter menu from the top app bar", reciters.replace('<div style="position:absolute; z-index:40; top:0;',
                                                                                 f'<div style="position:absolute; z-index:30; right:12px; top:96px;">{filt}</div>'
                                                                                 '<div style="position:absolute; z-index:40; top:0;', 1)),
            ("New collection dialog", P.screen("Dialog", base, P.chrome("Reciters") + '<div style="position:absolute; z-index:30; inset:0; background:rgba(0,0,0,0.32); display:flex; '
                                               'align-items:center; justify-content:center;">' + P.alert("New collection", "Name the collection. You can rename it later.",
                                                                                                    [("Cancel", "text"), ("Create", "text")], ("Name", "Fajr")) + '</div>',
                                               light_top=True)),
            ("Delete confirmation from a collection’s ⋮ menu", P.screen("Dialog", P.column(collection_body(P)), P.chrome("Library") + '<div style="position:absolute; z-index:30; inset:0; '
                                                                         'background:rgba(0,0,0,0.32); display:flex; align-items:center; justify-content:center;">' + P.alert(
                "Delete Ramadan Time?", "Its 12 recitations stay in History and Favorites. This can’t be undone.", [("Cancel", "text"), ("Delete", "danger")]) + '</div>')),
        ]
    w = 80 + len(panels) * P.W + (len(panels) - 1) * 40
    h = P.H + 120
    inner = f'<div style="display:flex; gap:40px; align-items:flex-start;">{"".join(P.framed(c, s) for c, s in panels)}</div>'
    return "Menus", "Menus and dialogs", w, h, P.board(f"Menus and dialogs — {P.suffix}", w, h, inner)


def lock_screen(P):
    if P.key == "ios":
        widget = (f'<div style="position:absolute; left:14px; right:14px; bottom:118px; border-radius:30px; padding:16px; box-sizing:border-box; '
                  f'background:rgba(40,40,44,0.5); backdrop-filter:blur(24px); -webkit-backdrop-filter:blur(24px); color:#FFFFFF;">'
                  f'<div style="display:flex; align-items:center; gap:12px;">{P.surah_art(2, 54, 12)}<div style="flex:1; min-width:0; line-height:1.3;">'
                  f'<div style="font-size:15px; font-weight:600;">Al-Baqarah</div><div style="font-size:13px; color:{NP_TEXT2};">Saad Al-Ghamdi</div></div>'
                  f'{svg("airplay", 20, NP_TEXT2, 1.5)}</div><div style="margin-top:14px; height:5px; border-radius:3px; background:rgba(255,255,255,0.22);">'
                  f'<div style="width:51%; height:5px; border-radius:3px; background:#FFFFFF;"></div></div><div style="display:flex; justify-content:space-between; '
                  f'font-size:11px; color:{NP_TEXT2}; margin-top:5px;"><span>59:49</span><span>−57:47</span></div><div style="display:flex; justify-content:center; '
                  f'gap:52px; margin-top:6px;">{svg("prev", 28)}{svg("pause_big", 32)}{svg("next", 28)}</div></div>')
        body = (f'<div style="position:absolute; inset:0; background:linear-gradient(170deg, #1E3A33 0%, #0E1716 55%, #07090A 100%); color:#FFFFFF; '
                f'text-align:center;"><div style="margin-top:78px; font-size:17px; font-weight:600; opacity:0.85;">Monday 14 December</div>'
                f'<div style="font-size:92px; font-weight:700; line-height:1; letter-spacing:-0.02em; margin-top:2px;">9:41</div></div>{widget}')
        return P.screen("Lock screen", body, light_top=True, light_bottom=True)
    tiles = "".join(f'<div style="flex:1; height:64px; border-radius:20px; background:{bg}; display:flex; align-items:center; gap:10px; padding:0 14px; '
                    f'color:{fg}; font-size:13px; font-weight:500;">{svg(icon, 18, sw=1.5)}{label}</div>'
                    for icon, label, bg, fg in (("wifi", "Wi-Fi", "#A8C8FF", "#0A305F"), ("phone", "Silent", "#2E3135", "#E2E2E6")))
    chip = (f'<div style="display:flex; align-items:center; gap:5px; padding:4px 10px; border-radius:12px; background:rgba(255,255,255,0.14); '
            f'color:#FFFFFF;">{svg("phone", 13, sw=1.5)}This phone</div>')
    card = (f'<div style="position:relative; margin:14px 12px 0; height:176px; border-radius:24px; overflow:hidden; background:radial-gradient(circle at '
            f'78% 30%, var(--np-glow), rgba(0,0,0,0) 62%), #121214; color:#FFFFFF;"><div style="position:absolute; right:84px; top:40px; opacity:0.3;">'
            f'{surah_ink(2, 104)}</div><div style="position:relative; padding:16px 18px; height:100%; box-sizing:border-box; display:flex; flex-direction:column;">'
            f'<div style="display:flex; align-items:center; gap:8px; font-size:12px; color:{NP_TEXT2};">{P.surah_art(2, 22, 6)}Tilawa<div style="flex:1;"></div>'
            f'{chip}</div><div style="display:flex; align-items:center; gap:12px; margin-top:12px;"><div style="flex:1; min-width:0;"><div style="font-size:17px; '
            f'font-weight:600;">Al-Baqarah</div><div style="font-size:13px; color:{NP_TEXT2};">Saad Al-Ghamdi</div></div><div title="Pause" style="width:56px; '
            f'height:56px; border-radius:20px; background:var(--np-acc); color:#06100C; display:flex; align-items:center; justify-content:center;">'
            f'{svg("pause_big", 22)}</div></div><div style="flex:1;"></div><div style="display:flex; align-items:center; gap:14px;">{svg("prev", 20)}'
            f'<div style="flex:1; height:4px; border-radius:2px; background:rgba(255,255,255,0.25);"><div style="width:51%; height:4px; border-radius:2px; '
            f'background:#FFFFFF;"></div></div>{svg("next", 20)}</div></div></div>')
    note = (f'<div style="margin:10px 12px 0; padding:14px 16px; border-radius:24px; background:#1D2023; color:#E2E2E6; font-size:13px;">'
            f'<div style="font-weight:600;">Messages</div><div style="opacity:0.7; margin-top:2px;">2 new messages</div></div>')
    body = (f'<div style="position:absolute; inset:0; background:linear-gradient(#0B0D0F, #16191C); font-family:{P.FONT};">'
            f'<div style="padding:52px 16px 0; color:#E2E2E6;"><div style="font-size:42px; font-weight:400;">9:41</div>'
            f'<div style="font-size:13px; opacity:0.75;">Mon, 14 Dec</div></div><div style="display:flex; gap:8px; margin:16px 12px 0;">{tiles}</div>'
            f'{card}{note}</div>')
    return P.screen("Notification shade", body, light_top=True, light_bottom=True)


def s_player_states(P):
    states = [("playing", "Playing — timed: the current āyah as subtitle"), ("paused", "Paused — same position, Play shown"),
              ("buffering", "Buffering — the player’s state, not the tap"), ("untimed", "Full Audio — no timing, so time, not āyah"),
              ("failed", "Failed — a plain reason; a tap retries in place")]
    strip_h = 166 if P.key == "ios" else 198
    strips = "".join(
        f'<div style="display:flex; flex-direction:column; gap:8px;"><div style="font-size:13px; font-weight:600; color:var(--label2);">{label}</div>'
        f'<div style="position:relative; width:{P.W}px; height:{strip_h}px; overflow:hidden; border-radius:24px; background:var(--bg); font-family:{P.FONT}; '
        f'box-shadow:0 0 0 1px var(--hairline);">{P.mini(state)}{P.tabbar("Home")}</div></div>' for state, label in states)
    phones = [("Now Playing — Full Audio recording: no āyah lens", P.screen("Now Playing", P.now_playing("untimed"), light_top=True, light_bottom=True)),
              ("Now Playing — failed: the reason, Retry, and the kept position", P.screen("Now Playing", P.now_playing("failed"), light_top=True, light_bottom=True)),
              ("Lock screen" if P.key == "ios" else "Media notification", lock_screen(P))]
    w = 80 + P.W + 60 + 3 * P.W + 2 * 40
    h = max(5 * (strip_h + 26) + 4 * 14, P.H + 30) + 80
    inner = (f'<div style="display:flex; gap:60px; align-items:flex-start;"><div style="display:flex; flex-direction:column; gap:14px; width:{P.W}px;">{strips}</div>'
             f'<div style="display:flex; gap:40px;">{"".join(P.framed(c, s) for c, s in phones)}</div></div>')
    return "Player-states", "Player states", w, h, P.board(f"Player states — {P.suffix}", w, h, inner)


def s_states(P):
    ph = 420

    def panel(title, inner, bg="var(--bg)"):
        return (f'<div style="display:flex; flex-direction:column; gap:10px; width:{P.W}px;"><div style="font-size:13px; font-weight:600; color:var(--label2);">'
                f'{title}</div><div style="position:relative; height:{ph}px; overflow:hidden; border-radius:28px; background:{bg}; font-family:{P.FONT}; '
                f'box-shadow:0 0 0 1px var(--hairline); display:flex; flex-direction:column;">{inner}</div></div>')
    more = P.MORE_GLYPH
    banner = (f'<div style="margin:16px {P.PAD}px 4px; padding:12px 14px; border-radius:16px; background:var(--{"seg" if P.key == "ios" else "acc-c"}); '
              f'display:flex; align-items:center; gap:12px; font-size:14px; flex-shrink:0;">{svg("offline", 20, sw=1.5)}<div style="flex:1; line-height:1.35;">'
              f'<div style="font-weight:600;">You’re offline</div><div style="color:var(--label2); font-size:13px;">History, Favorites and collections still work.</div>'
              f'</div><div style="font-size:14px; font-weight:600; color:var(--accent-fg);">Retry</div></div>')
    first = P.sec("Featured reciters", None, "10").replace("padding:24px", "padding:20px") + P.grid(P.grid_card(r) for r in RECITERS[:4])
    gone = P.group([P.surah_row(78, "Unavailable · Yasser Al-Dosari", P.more(), dim=True, last=True)])
    gone_session = P.group([P.surah_row(12, "Saud Ash-Shuraym · Unavailable", P.tag("Unavailable", "neutral"), dim=True, last=True)])
    note = lambda t: f'<div style="padding:14px 22px 0; font-size:13px; color:var(--label2); line-height:1.45;">{t}</div>'
    panels = [
        panel("Loading — Reciters", f'<div style="height:22px;"></div>{P.skeleton_cards()}'),
        panel("Catalog failure — Reciters", P.status_page("warn", "Couldn’t reach the catalogue", "Check your connection, then try again. History and "
                                                          "collections still work.", "Try Again", ph)),
        panel("No results — Reciters", P.status_page("search", "No reciters match", "Nothing matches “Qālūn” with Mujawwad. Try another name or clear "
                                                     "the filters.", "Clear Filters", ph)),
        panel("Offline — Home", banner + P.spacer(10) + P.hero(False)),
        panel("First launch — Home is the featured reciters alone", first),
        panel("Empty — History", P.status_page("clock", "No listening history", "Surahs you play appear here, newest first, grouped by day.", h=ph)),
        panel("Empty — Favorites", P.status_page("star", "No favorites yet", "Use the star on a surah or a reciter to keep it here.", h=ph)),
        panel("Empty — Collection", P.status_page("stack", "This collection is empty", f"Add a surah from its {more} menu with Add to Collection.", h=ph)),
        panel("Empty — Up Next", P.queue_body(empty=True), "var(--sheet)" if P.key == "ios" else "var(--card-low)"),
        panel("Unavailable — collection item", P.spacer(18) + gone + note("The recording left the catalog. The item keeps its saved names and its place, "
                                                                          "dimmed; Play is disabled and Remove from Collection stays.")),
        panel("Unavailable — history session", P.spacer(18) + gone_session + note("Resume is disabled and the row can still be removed. A reciter page "
                                                                                  "never lists a surah its recording lacks.")),
        panel("No match — Find surah on a reciter page", P.status_page("search", "No surah matches “Kahf 2”", "Search by name or number in English or Arabic.", h=ph)),
    ]
    cols = 4
    w = 80 + cols * P.W + (cols - 1) * 28
    h = 80 + 3 * (ph + 30) + 2 * 28
    inner = f'<div style="display:grid; grid-template-columns:repeat({cols}, {P.W}px); gap:28px;">{"".join(panels)}</div>'
    return "Required-states", "Required states", w, h, P.board(f"Required states — {P.suffix}", w, h, inner)


PHONE_SCREENS = [  # (file, board title, fn) — one artboard per phone screen
    ("Home", "Home", s_home), ("Reciters", "Reciters", s_reciters), ("Reciter-detail", "Reciter page", s_reciter),
    ("Now-Playing", "Now Playing", s_now_playing), ("Queue", "Queue", s_queue),
    ("Library", "Library", s_library), ("History", "History", s_history), ("Favorites", "Favorites", s_favorites),
    ("Collection-Night-recitation", "Collection — Night Recitation", s_collection), ("Settings", "Settings", s_settings),
]
SHEET_SCREENS = [s_menus, s_player_states, s_states]
ROWS = [["Home", "Reciters", "Reciter-detail", "Now-Playing", "Queue"],
        ["Library", "History", "Favorites", "Collection-Night-recitation", "Settings"],
        ["Menus", "Player-states"], ["Required-states"]]

SHARED_BROWSE = ("Three tabs — Home, Reciters, Library — with the compact player above them on every screen. Home opens on Continue listening, then "
                 "Recently played, Favorites (surahs, then reciters) and the Featured reciters; with nothing played or starred yet, Featured reciters "
                 "lead.\n\nThe reciter page keeps the desktop page whole on Now Playing’s background, dark in either appearance: the calligraphy, the "
                 "favorite star, Start and a round Download icon (dimmed until downloads exist), a tab per riwayah, recording chips, and "
                 "every surah inline. A tap plays a row; a long press opens its menu.\n\nNow Playing is the expanded player: the surah’s calligraphy "
                 "on the background, with no box around it, the time scrubber, the transport and, for a timed recording, the āyah lens. The queue is a sheet over it with the "
                 "desktop’s sections: Listened (a scroll up), Listening Now, Up Next with Clear.")
SHARED_LIBRARY = ("Library holds History, Favorites and the user’s collections. History opens on Continue listening, then sessions by day with "
                  "listened time; a row is removed by swipe or its menu. Favorites lists reciters above the surahs, as on desktop; collections "
                  "reorder by drag.")
NOTES = {
    "ios": {
        "browse": "iOS 26 expresses Tilawa in SwiftUI and Liquid Glass: a floating glass tab bar with the search tab, the player as the tab "
                  "view’s bottom accessory, glass toolbar buttons, large titles, inset grouped lists and a segmented riwayah picker. Turn off "
                  "Liquid Glass to see Reduce Transparency.\n\n" + SHARED_BROWSE,
        "library": SHARED_LIBRARY + "\n\nSettings is a sheet from Home’s gear: Appearance, Accent color, Language (iOS Settings owns it), Privacy, About.",
        "sheets": "Menus are context menus on the lifted row, with SF Symbols on the trailing edge; Add to Collection opens in place. Alerts use "
                  "iOS 26 capsule buttons.\n\nThe player follows AVPlayer’s reported state. The lock screen and Control Center show Now Playing "
                  "through MPNowPlayingInfoCenter and MPRemoteCommandCenter.",
        "states": "Required states, one panel per state PRODUCT.md names as mandatory, in the phone’s content region.",
    },
    "android": {
        "browse": "Android expresses Tilawa in Jetpack Compose and Material 3: a navigation bar with pill indicators, the compact player as a "
                  "tonal card above it, a SearchBar on Home and Reciters, the Reciters filter menu in the top app bar as on iOS, FilterChips for "
                  "recordings, a scrollable tab row for "
                  "riwayāt and LazyColumn rows. Accent System means dynamic color.\n\n" + SHARED_BROWSE,
        "library": SHARED_LIBRARY + "\n\nSettings is a full screen from Home’s gear: Theme, Accent color, App language (per-app language), "
                   "Privacy, About.",
        "sheets": "Row actions are a modal bottom sheet headed by the row; Add to collection is a second sheet. Dialogs are Material 3 "
                  "AlertDialogs with text buttons.\n\nThe player follows Media3’s reported state. The media notification and system "
                  "media controls come from the MediaSession.",
        "states": "Required states, one panel per state PRODUCT.md names as mandatory, in the phone’s content region.",
    },
}
PAGES = {"ios": "iPhone — iOS 26", "android": "Android — Material 3"}
TITLES = ["1 · Listen", "2 · Library and settings", "3 · Menus and player", "4 · Required states"]


def build(P):
    out_dir = DESIGN / P.folder
    out_dir.mkdir(exist_ok=True)
    if not (out_dir / "_runtime").exists():
        shutil.copytree(DESIGN / "macOS" / "_runtime", out_dir / "_runtime")
    boards = {}
    for name, title, fn in PHONE_SCREENS:
        h = P.H_HOME if name == "Home" else P.H
        (out_dir / f"{name}.dc.html").write_text(P.page(f"{title} ({P.short})", fn(P), P.W, h), encoding="utf-8", newline="\n")
        boards[name] = (title, P.W, h, P.R)
    for fn in SHEET_SCREENS:
        name, title, w, h, inner = fn(P)
        (out_dir / f"{name}.dc.html").write_text(P.page(f"{title} ({P.short})", inner, w, h), encoding="utf-8", newline="\n")
        boards[name] = (title, w, h, P.WIN_R)

    art, ann, y = [], [], 300
    notes = NOTES[P.key]
    for i, row in enumerate(ROWS):
        x = 0
        for name in row:
            title, w, h, r = boards[name]
            art.append({"file": f"{name}.dc.html", "x": x, "y": y, "w": w, "h": h, "title": f"{title} ({P.short})", "page": "app", "radius": r})
            x += w + 120
        key = ["browse", "library", "sheets", "states"][i]
        ann.append({"id": f"{P.key[0]}t{i + 1}", "x": 0, "y": y - 300, "w": 240, "maxW": x - 120, "text": TITLES[i], "kind": "title1", "page": "app"})
        ann.append({"id": f"{P.key[0]}s{i + 1}", "x": x, "y": y, "w": 400, "text": notes[key], "fill": "gray", "page": "app"})
        y += max(boards[n][2] for n in row) + 420
    canvas = {"artboards": art, "annotations": ann, "launch": {"view": "canvas", "page": "app"}, "pages": [{"id": "app", "name": PAGES[P.key]}]}
    (out_dir / "canvas.json").write_text(json.dumps(canvas, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    return [(n, *b[:3]) for n, b in boards.items()]


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    for P in (Ios(), Android()):
        for b in build(P):
            print(P.folder, *b)
