"""Audit live MP3Quran ayat_timing maps against Tilawa's bundled chapter verse counts and validation rules."""
import argparse
import concurrent.futures
import json
import urllib.request
from pathlib import Path

BASE = "https://www.mp3quran.net/api/v3"
FEATURED_TIMED_READS = [123, 54, 31, 118, 112, 51, 30, 74, 92]
EXCLUDED_TIMED_EDITION_IDS = {74}
BENCHMARK_SURAHS = [1, 2, 9, 18, 36, 67, 114]


def fetch_json(url: str):
    with urllib.request.urlopen(url, timeout=15) as response:
        return json.loads(response.read().decode("utf-8"))


def load_verse_counts() -> dict[int, int]:
    root = Path(__file__).resolve().parents[1]
    payload = json.loads((root / "shared/src/commonMain/resources/quran_text.json").read_text(encoding="utf-8"))
    return {int(chapter["id"]): int(chapter["versesCount"]) for chapter in payload["chapters"]}


def validate_map(entries: list[dict], verse_count: int) -> tuple[bool, str]:
    if not entries:
        return False, "empty"
    normalized = []
    for item in entries:
        ayah = item["ayah"]
        if ayah > verse_count and not item.get("polygon") and not item.get("page"):
            ayah = 0
        normalized.append((ayah, item["start_time"], item["end_time"]))
    normalized.sort(key=lambda row: row[1])
    if any(ayah < 0 or ayah > verse_count or start < 0 or end <= start for ayah, start, end in normalized):
        return False, "invalid_bounds_or_ayah"
    if any(normalized[i][2] > normalized[i + 1][1] for i in range(len(normalized) - 1)):
        return False, "overlap"
    positive = {ayah for ayah, _, _ in normalized if ayah > 0}
    expected = set(range(1, verse_count + 1))
    if positive != expected:
        missing = sorted(expected - positive)
        return False, f"missing_ayahs:{missing[:4]}{'...' if len(missing) > 4 else ''}"
    return True, "ok"


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--all-hafs", action="store_true", help="Audit all folder-matched Hafs timed editions")
    parser.add_argument("--full-mushaf", action="store_true", help="Check all 114 surahs instead of benchmark surahs")
    args = parser.parse_args()

    verse_counts = load_verse_counts()
    surahs = list(range(1, 115)) if args.full_mushaf else BENCHMARK_SURAHS

    if args.all_hafs:
        timed_reads = fetch_json(f"{BASE}/ayat_timing/reads")
        reciters = fetch_json(f"{BASE}/reciters?language=eng")["reciters"]
        editions = [
            (m["id"], r["name"])
            for r in reciters
            for m in r.get("moshaf", [])
            if m.get("rewaya_id") == 1
            and m["id"] not in EXCLUDED_TIMED_EDITION_IDS
            and any(
                t["id"] == m["id"] and (t.get("folder_url") or "").rstrip("/") == m["server"].rstrip("/")
                for t in timed_reads
            )
        ]
    else:
        editions = [(eid, f"featured:{eid}") for eid in FEATURED_TIMED_READS if eid not in EXCLUDED_TIMED_EDITION_IDS]

    tasks = [(eid, name, surah) for eid, name in editions for surah in surahs]

    def check_one(task):
        eid, name, surah = task
        data = fetch_json(f"{BASE}/ayat_timing?surah={surah}&read={eid}")
        ok, reason = validate_map(data, verse_counts[surah])
        return eid, name, surah, ok, reason

    with concurrent.futures.ThreadPoolExecutor(max_workers=24) as pool:
        results = list(pool.map(check_one, tasks))

    passed = sum(1 for _, _, _, ok, _ in results if ok)
    print(f"Audited {len(editions)} editions x {len(surahs)} surahs = {len(results)} maps: {passed} passed ({passed * 100.0 / max(len(results), 1):.1f}%).")
    for eid, name, surah, ok, reason in results:
        if not ok:
            print(f"  [REJECTED] edition={eid} ({name}) surah={surah}: {reason}")


if __name__ == "__main__":
    main()
