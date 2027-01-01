import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("resave_cross", ROOT / "eng/office-resave-cross.py")
resave = importlib.util.module_from_spec(spec)
spec.loader.exec_module(resave)


def result(**values):
    return {"passed": 8, "failed": 2, "skipped": 1, "newFailures": [], "nowPassing": [], "commonDifferences": [], **values}


class ConversionTests(unittest.TestCase):
    def test_both_directions_or_one(self):
        self.assertEqual([("odt", "docx"), ("docx", "odt"), ("odt", "xlsx")],
                         resave.conversions(" odt<>docx, ODT>xlsx\n odt>docx"))

    def test_spreadsheets_come_from_calc_samples(self):
        self.assertEqual({"include": [{"from": "odt", "to": "xlsx", "corpus": "sw/qa/extras"},
                                      {"from": "xlsx", "to": "odt", "corpus": "sc/qa/unit/data"}]},
                         resave.matrix("odt<>xlsx"))

    def test_what_cannot_run_is_refused(self):
        for text, reason in {"odt-docx": "not a conversion", "odt<>": "not a conversion", "odt>odt": "names one format",
                             "odt>pdf": "not a target", "doc>docx": "not a source", "odt>$(id)": "not a conversion"}.items():
            with self.subTest(text), self.assertRaisesRegex(ValueError, reason):
                resave.conversions(text)

    def test_every_nightly_conversion_has_a_committed_list(self):
        # Without one, every known failure would be a new one.
        lists = {path.stem for path in (ROOT / "tests/office/resave-cross").glob("*.txt")}
        self.assertEqual(set(), {f"{source}-to-{target}" for source, target in resave.conversions("")} - lists)
        # And every list names a conversion that can be asked for.
        for name in lists:
            resave.conversions(name.replace("-to-", ">"))

    def test_matrix_is_a_step_output(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory, "output")
            with patch.dict(os.environ, {"GITHUB_OUTPUT": str(path)}), contextlib.redirect_stdout(io.StringIO()):
                resave.main(["matrix", "--pairs", "ods>xlsx"])
            key, value = path.read_text(encoding="utf-8").strip().split("=", 1)
            self.assertEqual("matrix", key)
            self.assertEqual([{"from": "ods", "to": "xlsx", "corpus": "sc/qa/unit/data"}], json.loads(value)["include"])


class ReportTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.jobs = resave.matrix("odt<>docx")

    def write(self, name, value):
        directory = self.root / name
        directory.mkdir()
        (directory / "office-results.json").write_text(value if isinstance(value, str) else json.dumps(value), encoding="utf-8")

    def test_known_failures_are_counted_and_only_new_ones_decide(self):
        self.write("odt-to-docx", result(commonDifferences=[
            {"text": "a | b", "samples": 2, "silent": 1, "example": "x/data/y.odt"}]))
        self.write("docx-to-odt", result(failed=0))
        text, verdict = resave.report(self.jobs, self.root)
        self.assertEqual("no new failures", verdict)
        self.assertIn("| ODT → DOCX | 11 | 8 | 2 | 0 | 0 | 1 |", text)
        self.assertIn("| 2 | 1 | a \\| b | `x/data/y.odt` |", text)
        self.assertNotIn("## DOCX → ODT", text)  # Nothing failed, so nothing to say.

    def test_new_failures_are_named_and_counted_in_the_verdict(self):
        self.write("odt-to-docx", result(newFailures=[f"{i}.odt" for i in range(12)]))
        self.write("docx-to-odt", result(newFailures=["one.docx"], nowPassing=["two.docx"]))
        text, verdict = resave.report(self.jobs, self.root)
        self.assertEqual("13 new failures", verdict)
        self.assertIn("| ODT → DOCX | 11 | 8 | 2 | **12** | 0 | 1 |", text)
        self.assertIn("`9.odt` and 2 more", text)
        self.assertIn("Listed and passing now: `two.docx`", text)

    def test_a_job_without_results_is_never_a_clean_run(self):
        self.write("odt-to-docx", "{ truncated")
        text, verdict = resave.report(self.jobs, self.root)
        self.assertEqual("results incomplete", verdict)
        self.assertEqual(2, text.count("no results, see the job's log"))

    def test_report_fits_an_issue(self):
        jobs = resave.matrix("")
        for job in jobs["include"]:
            self.write(f"{job['from']}-to-{job['to']}", result(
                newFailures=[f"ooxmlexport/data/tdf{i:06}_a_rather_long_name.docx" for i in range(400)],
                commonDifferences=[{"text": "formatting differs from character #: " + "x" * 120, "samples": 9, "silent": 9,
                                    "example": "ooxmlexport/data/tdf000000_a_rather_long_name.docx"}] * 50))
        text, _ = resave.report(jobs, self.root)
        self.assertLess(len(text), 55000)

    def test_command_writes_the_report_and_the_verdict(self):
        self.write("odt-to-docx", result())
        self.write("docx-to-odt", result())
        out = self.root / "report.md"
        with contextlib.redirect_stdout(io.StringIO()) as printed, patch.dict(os.environ, {"GITHUB_OUTPUT": ""}):
            resave.main(["report", "--matrix", json.dumps(self.jobs), "--results", str(self.root), "--out", str(out)])
        self.assertEqual("verdict=no new failures\n", printed.getvalue())
        self.assertIn("| ODT → DOCX |", out.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
