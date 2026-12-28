"""Run from the repository root with python -m unittest discover -s tests -p test_translation_coverage.py."""
import json
from pathlib import Path
import tempfile
import unittest

from tools.audit_translation_coverage import evaluate, read_rows


class CoverageTests(unittest.TestCase):
    def test_independent_denominators(self):
        labels = {("A", "1"): {"expected": "translate"}, ("A", "2"): {"expected": "native"},
                  ("B", "3"): {"expected": "translate"}, ("B", "4"): {"expected": "exclude"}}
        result = dict(found=True, sent=True, correct=True, changed=True)
        report = evaluate(labels, {("A", "1"): result, ("A", "2"): result, ("B", "4"): result})
        total = report["all"]
        self.assertEqual(total["discovery"]["fraction"], .5)
        self.assertEqual(total["correct_display"]["fraction"], .5)
        self.assertEqual(total["selection_precision"]["fraction"], 1 / 3)
        self.assertEqual(total["unverified"], 1)
        self.assertEqual(total["missed_position_numbers"], [3])
        self.assertEqual(total["native_overwrites"]["hits"], 1)
        self.assertEqual(total["excluded_sent"], 1)
        self.assertIsNone(report["by_scope"]["B"]["native_overwrites"]["fraction"])

    def test_reject_duplicate_or_invalid_annotation(self):
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "test.jsonl"
            row = json.dumps(dict(scope="test", id="same", expected="translate"))
            file.write_text(row + "\n" + row, encoding="utf8")
            with self.assertRaises(ValueError):
                read_rows(file, False)
            file.write_text(json.dumps(dict(scope="A", id="1", found=False, sent=True,
                                            changed=False, correct=False)), encoding="utf8")
            with self.assertRaises(ValueError):
                read_rows(file, True)
            with self.assertRaises(ValueError):
                evaluate({("A", "1"): {"expected": "translate"}}, {("A", "2"): {}})
