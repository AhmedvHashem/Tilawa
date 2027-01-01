"""Check the actual bundled bytes and every generated verse; run from any directory."""
import hashlib
import json
import re
from pathlib import Path

# The King Fahd Complex font, unmodified. Its text is encoded for this exact file, so every copy is pinned.
FONT_SHA256 = "d560bbbc7a90a4f4d416d206a5ac48bd8a1ad00273d64d232f16ca54941bd041"

root = Path(__file__).resolve().parents[1]
local = root / "shared/src/com/hashem/tilawa/data/local"
resource = root / "shared/resources/quran_text.json"
manifest = (local / "LocalQuranTextSource.kt").read_text(encoding="utf-8")
expected = re.search(r'checksumSha256 = "([a-f0-9]{64})"', manifest)[1]
raw_bytes = resource.read_bytes().replace(b"\r\n", b"\n")
assert hashlib.sha256(raw_bytes).hexdigest() == expected, "Bundled checksum changed"
payload = json.loads(raw_bytes.decode("utf-8"))
code = (local / "QuranTextData.kt").read_text(encoding="utf-8")
assert [c["id"] for c in payload["chapters"]] == list(range(1, 115))
assert set(payload["surahs"]) == {str(i) for i in range(1, 115)}
assert sum(len(v) for v in payload["surahs"].values()) == 6236
for chapter in payload["chapters"]:
    number = chapter["id"]
    verses = payload["surahs"][str(number)]
    assert [v["number"] for v in verses] == list(range(1, chapter["versesCount"] + 1))
    body = re.search(rf'private fun surah{number}\(\).*?listOf\((.*?)\n    \)', code, re.S)[1]
    generated = [{"number": int(n), "text": json.loads(text), "plain": json.loads(plain)} for n, text, plain in
                 re.findall(r'Verse\((\d+), ("(?:[^"\\]|\\.)*"), ("(?:[^"\\]|\\.)*")\)', body)]
    assert generated == verses, f"Compiled text differs in surah {number}"
    assert f"{number} -> surah{number}()" in code
    metadata = re.search(rf'Chapter\({number}, (.*)\),', code)[1]
    fields = re.findall(r'"(?:[^"\\]|\\.)*"', metadata)
    assert [json.loads(v) for v in fields] == [chapter[k] for k in ("name", "translatedName", "arabicName")]
    assert metadata.endswith(f'{chapter["versesCount"]}, RevelationPlace.{chapter["revelationPlace"]}')
# The copies the five apps bundle, each with its notice.
FONTS = {
    "Tilawa/macosApp/Sources/TilawaMac/Resources": "Tilawa/macosApp/Sources/TilawaMac/Resources",
    "Tilawa/iosApp/iosApp": "Tilawa/iosApp/iosApp",
    "Tilawa/androidApp/res/font": "Tilawa/androidApp/assets/fonts",
    "Tilawa/windowsApp/Assets/Fonts": "Tilawa/windowsApp/Assets/Fonts",
    "Tilawa/linuxApp/fonts": "Tilawa/linuxApp/fonts",
}
for folder, notice in FONTS.items():
    font = root.parent / folder / "uthmanic_hafs_v20.ttf"
    assert font.is_file(), f"Quran font missing: {font}"
    assert hashlib.sha256(font.read_bytes()).hexdigest() == FONT_SHA256, f"Quran font changed: {font}"
    assert (root.parent / notice / "uthmanic_hafs_v20-NOTICE.txt").is_file(), f"Quran font notice missing: {notice}"
print(f"Content integrity passed: pinned JSON, 114 chapters, 6,236 identical compiled verses, {len(FONTS)} pinned font copies.")
