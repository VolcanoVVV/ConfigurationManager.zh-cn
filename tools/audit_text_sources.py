"""Read-only inventory of F12 snapshots and stock SPT locale tables. No text export."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re


HAN = re.compile(r"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\U00020000-\U000323af]")
LATIN = re.compile("[A-Za-z]")
CYRILLIC = re.compile(r"[\u0400-\u04ff]")
TAGS = re.compile(r"</?[a-zA-Z][^<>\r\n]*>|\{[^{}\r\n]*\}")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def clean(value):
    return (value or "").strip()


def script(text):
    # Diagnostic buckets, deliberately not language detection or publication rules.
    text = TAGS.sub("", text)
    if HAN.search(text):
        return "han_mixed" if LATIN.search(text) or CYRILLIC.search(text) else "han_only"
    if LATIN.search(text):
        return "latin"
    if CYRILLIC.search(text):
        return "cyrillic"
    return "other"


def f12(snapshot):
    rows = snapshot["rows"]
    fields = {}
    empty_layers = Counter()
    for row in rows:
        kind = script(row["source"])
        fields.setdefault(row["field"], Counter())[kind] += 1
        if not any(clean(row.get(layer)) for layer in ("manual", "machine", "ai")):
            empty_layers[kind] += 1
    return {
        "captured_at": snapshot.get("capturedAt"),
        "plugins": len({row["group"] for row in rows}),
        "rows": len(rows),
        "scripts": Counter(script(row["source"]) for row in rows),
        "no_layer_text": empty_layers,
        "keycode_enum_rows": sum(row["id"].startswith("enum|UnityEngine.KeyCode|") for row in rows),
        "by_field": fields,
    }


def quest_inventory(quests, en, ch):
    embedded = 0
    occurrences = Counter()
    keys = Counter()
    for quest in quests.values():
        loc = quest.get("localization") or {}
        if not loc:
            continue
        embedded += 1
        chinese = loc.get("ch") or {}
        for key, source in (loc.get("en") or {}).items():
            if not clean(source):
                continue
            keys[key] += 1
            target = clean(chinese.get(key))
            occurrences["nonblank_en"] += 1
            if not clean(en.get(key)):
                occurrences["no_global_en"] += 1
            elif clean(en[key]) != clean(source):
                occurrences["different_global_en"] += 1
            if not target:
                occurrences["empty_ch"] += 1
            elif target == clean(source):
                occurrences["same_ch"] += 1
            elif HAN.search(target):
                occurrences["different_ch_with_han"] += 1
            else:
                occurrences["different_ch_without_han"] += 1
            if (not target or target == clean(source)) and not clean(en.get(key)):
                occurrences["empty_or_same_ch_and_no_global_en"] += 1
                if CYRILLIC.search(source):
                    occurrences["of_these_with_cyrillic"] += 1
                if not LATIN.search(source):
                    occurrences["of_these_without_ascii_letters"] += 1
            if target and clean(ch.get(key)) and target != clean(ch[key]):
                occurrences["conflicting_ch"] += 1
    return {"quests": len(quests), "with_locale": embedded, "unique_en_keys": len(keys),
            "keys_in_multiple_quests": sum(count > 1 for count in keys.values()),
            "occurrences": occurrences}


def item_inventory(items, en, ch):
    totals = Counter()
    for item in items:
        for field in ("Name", "ShortName", "Description"):
            key = f"{item} {field}"
            source, target = clean(en.get(key)), clean(ch.get(key))
            if not source:
                continue
            totals["nonblank_en"] += 1
            if not LATIN.search(source):
                totals["no_ascii_letters"] += 1
            elif not target or target == source:
                totals["empty_or_same_" + field] += 1
                if HAN.search(source):
                    totals["also_contains_han"] += 1
            elif not HAN.search(target) and LATIN.search(target):
                totals["different_latin_without_han"] += 1
    return totals


def inspect(root):
    result = {"game": root.name}
    snapshot = root / "BepInEx/plugins/zh-cn/web-workbench/f12.snapshot.json"
    result["f12"] = f12(read(snapshot)) if snapshot.is_file() else None
    tables = [root / folder / "SPT_Data/database" for folder in ("SPT", "SPT_Runtime")]
    result["databases"] = {}
    for db in tables:
        if not db.is_dir():
            continue
        en, ch = (read(db / "locales/global" / (lang + ".json")) for lang in ("en", "ch"))
        result["databases"][db.parents[1].name] = {
            "quests": quest_inventory(read(db / "templates/quests.json"), en, ch),
            "items": item_inventory(read(db / "templates/items.json"), en, ch),
        }
    if result["f12"] is None and not result["databases"]:
        raise ValueError(f"No F12 snapshot or SPT database in {root}")
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("roots", nargs="+", type=Path)
    args = parser.parse_args()
    print(json.dumps([inspect(root) for root in args.roots], indent=2, ensure_ascii=False))
