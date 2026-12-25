"""Rebuild the bundled Quran text from the King Fahd Complex package. Run once per text update.

    python3 Tilawa/scripts/import_quran_text.py path/to/hafsData_v2-0.json

The file comes from UthmanicHafs_v2-0.zip. Every string is kept exactly as published: nothing is
normalised, trimmed or re-encoded. Afterwards put the printed checksum in LocalQuranTextSource.kt
and run check_content.py.
"""
import hashlib
import json
import re
import sys
from pathlib import Path

PUBLISHED_SHA256 = "d2960b3217962e7e4252abdcece67bea3d6b48271e4cd3af45bbbb2dd5c872ca"

root = Path(__file__).resolve().parents[1]
resource = root / "shared/resources/quran_text.json"
kotlin = root / "shared/src/com/hashem/tilawa/data/local/QuranTextData.kt"

published = Path(sys.argv[1]).read_bytes()
assert hashlib.sha256(published).hexdigest() == PUBLISHED_SHA256, "Not the pinned hafsData_v2-0.json"
rows = {(r["sura_no"], r["aya_no"]): r for r in json.loads(published.decode("utf-8-sig"))}
assert len(rows) == 6236

payload = json.loads(resource.read_text(encoding="utf-8"))
payload["surahs"] = {
    str(c["id"]): [
        {"number": n, "text": rows[c["id"], n]["aya_text"], "plain": rows[c["id"], n]["aya_text_emlaey"]}
        for n in range(1, c["versesCount"] + 1)
    ]
    for c in payload["chapters"]
}
assert sum(len(v) for v in payload["surahs"].values()) == 6236
out = json.dumps(payload, ensure_ascii=False, indent=2).encode("utf-8")
resource.write_bytes(out)


def literal(text):
    assert "$" not in text and "\\" not in text, "Needs Kotlin escaping"
    # The no-break space before each ayah marker is written as an escape so no editor can replace it.
    return json.dumps(text, ensure_ascii=False).replace("\u00a0", "\\u00a0")


code = kotlin.read_text(encoding="utf-8")
head = code[: code.index("    private fun surah1()")]
surahs = "".join(
    f"    private fun surah{number}(): List<Verse> = listOf(\n"
    + "".join(f'        Verse({v["number"]}, {literal(v["text"])}, {literal(v["plain"])}),\n' for v in verses)
    + "    )\n\n"
    for number, verses in payload["surahs"].items()
)
kotlin.write_text(head + surahs + "}\n", encoding="utf-8")
print("quran_text.json sha256:", hashlib.sha256(out).hexdigest())
