"""Score an independently labelled JSONL sample against observed workbench results.
No original texts, translations or configuration values are needed or emitted.
"""
import argparse
import json
from pathlib import Path


def read_rows(path, observed):
    rows = {}
    for line, raw in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        if not raw.strip():
            continue
        row = json.loads(raw)
        key = (row["scope"], row["id"])
        if not all(isinstance(x, str) and x.strip() for x in key) or key in rows:
            raise ValueError(f"Invalid or duplicate position at line {line}")
        if observed:
            if any(type(row.get(k)) is not bool for k in ("found", "sent", "changed", "correct")):
                raise ValueError(f"Missing boolean result at line {line}")
            if row["sent"] and not row["found"]:
                raise ValueError(f"Cannot send an undiscovered position at line {line}")
        elif row.get("expected") not in ("translate", "native", "preserve", "exclude"):
            raise ValueError(f"Invalid expected disposition at line {line}")
        rows[key] = row
    return rows


def evaluate(labels, observations):
    if not labels or observations.keys() - labels.keys():
        raise ValueError("Use a nonempty independent sample and label every observed position")

    def score(keys):
        required = {k for k in keys if labels[k]["expected"] == "translate"}
        protected = set(keys) - required
        native = {k for k in protected if labels[k]["expected"] == "native"}
        excluded = {k for k in protected if labels[k]["expected"] == "exclude"}
        checked = observations.keys() & set(keys)
        found = {k for k in checked if observations[k]["found"]}
        correct = {k for k in found if observations[k]["correct"]}
        sent = {k for k in checked if observations[k]["sent"]}
        changed = {k for k in checked if observations[k]["changed"]}

        def ratio(parts, total):
            return {"hits": len(parts), "total": len(total),
                    "fraction": len(parts) / len(total) if total else None}

        return {
            "positions": len(keys), "unverified": len(keys) - len(checked),
            "discovery": ratio(required & found, required),
            "correct_display": ratio(required & correct, required),
            "selection_precision": ratio(sent & required, sent),
            "native_overwrites": ratio(native & changed, native & checked),
            "unnecessary_changes": len(protected & changed),
            "excluded_sent": len(excluded & sent),
            "missed_position_numbers": [i for i, k in enumerate(labels, 1) if k in required - found],
        }

    return {"all": score(labels),
            "by_scope": {group: score([key for key in labels if key[0] == group])
                         for group in sorted({key[0] for key in labels})}}


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("labels", type=Path)
    cli.add_argument("observations", type=Path)
    args = cli.parse_args()
    print(json.dumps(evaluate(read_rows(args.labels, False), read_rows(args.observations, True)),
                     indent=2, ensure_ascii=False))
