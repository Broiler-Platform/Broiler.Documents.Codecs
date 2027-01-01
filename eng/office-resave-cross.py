#!/usr/bin/env python3
"""Plan the cross-format re-save workflow's conversions and report them as one.

Each conversion runs as a job of its own (.github/workflows/office-resave-cross.yml).
`matrix` turns "odt<>docx, docx>xlsx" into those jobs, and `report` joins the results
they upload into the text of a single issue.
"""
import argparse
import json
import os
from pathlib import Path
import re
import sys

SPREADSHEETS = ("xlsx", "ods", "csv", "tsv")
SOURCES = ("docx", "odt", "rtf", "html", "md", "pdf") + SPREADSHEETS
TARGETS = ("docx", "odt", "rtf", "html", "md", "doc", "xls") + SPREADSHEETS

# Every conversion between the five formats an office suite saves by default, except
# RTF and spreadsheets, which nobody exchanges. <> is both directions.
DEFAULT_PAIRS = "odt<>docx odt<>rtf docx<>rtf odt<>xlsx docx<>xlsx odt<>ods docx<>ods ods<>xlsx"


def conversions(text):
    """The (from, to) pairs a list names, in order and each once. Empty is the default set."""
    found = []
    for item in re.split(r"[\s,]+", text.strip() or DEFAULT_PAIRS):
        match = re.fullmatch(r"([a-z]+)(<>|>)([a-z]+)", item.lower())
        if not match:
            raise ValueError(f"'{item}' is not a conversion. Write odt>docx, or odt<>docx for both directions.")
        left, arrow, right = match.groups()
        for source, target in [(left, right)] + ([(right, left)] if arrow == "<>" else []):
            if source == target:
                raise ValueError(f"'{item}' names one format. office-resave.yml saves documents in their own.")
            if source not in SOURCES:
                raise ValueError(f"'{source}' is not a source format. Choose from: {', '.join(SOURCES)}.")
            if target not in TARGETS:
                raise ValueError(f"'{target}' is not a target format. Choose from: {', '.join(TARGETS)}.")
            if (source, target) not in found:
                found.append((source, target))
    return found


def matrix(text):
    """The workflow's job matrix. Writer's samples hold almost no spreadsheets, so those come from Calc's."""
    return {"include": [
        {"from": source, "to": target, "corpus": "sc/qa/unit/data" if source in SPREADSHEETS else "sw/qa/extras"}
        for source, target in conversions(text)]}


def report(jobs, results):
    """One Markdown report and a verdict for the title, from every job's office-results.json."""
    rows, sections, new, missing = [], [], 0, 0
    for job in jobs["include"]:
        name = f"{job['from'].upper()} → {job['to'].upper()}"
        path = Path(results) / f"{job['from']}-to-{job['to']}" / "office-results.json"
        try:
            result = json.loads(path.read_text(encoding="utf-8"))
            counts = [result[key] for key in ("passed", "failed", "skipped")]
            fresh, gone = result["newFailures"], result["nowPassing"]
        except (OSError, ValueError, KeyError, TypeError):
            missing += 1
            rows.append(f"| {name} | no results, see the job's log | | | | | |")
            continue
        new += len(fresh)
        rows.append(f"| {name} | {sum(counts)} | {counts[0]} | {counts[1]} | {bold(len(fresh))} | {len(gone)} | {counts[2]} |")
        if counts[1] or gone:
            sections.append(section(name, result, fresh, gone))

    verdict = ("results incomplete" if missing else
               f"{new} new failure{'' if new == 1 else 's'}" if new else "no new failures")
    text = [
        "| Conversion | Documents | Passed | Failed | New | Now passing | Skipped |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: |", *rows, "",
        "**Failed** is every document a conversion changed beyond the target's rounding. **New** are those "
        "not in the conversion's list under `tests/office/resave-cross/`, and only they fail a job. "
        "The lists as this run leaves them are in its `resave-cross-lists` artifact.", "", *sections]
    return "\n".join(text).rstrip() + "\n", verdict


def section(name, result, fresh, gone):
    lines = [f"## {name}", ""]
    if fresh:
        lines += [f"New failures: {ids(fresh)}", ""]
    if gone:
        lines += [f"Listed and passing now: {ids(gone)}", ""]
    common = result.get("commonDifferences") or []
    if common:
        lines += ["| Documents | Silent | Difference | Example |", "| ---: | ---: | --- | --- |"]
        for row in common[:6]:
            difference = row["text"].replace("|", "\\|")
            lines.append(f"| {row['samples']} | {row['silent']} | {difference} | `{row['example']}` |")
        lines.append("")
    return "\n".join(lines)


def ids(values, limit=10):
    return ", ".join(f"`{value}`" for value in values[:limit]) + (f" and {len(values) - limit} more" if len(values) > limit else "")


def bold(count):
    return f"**{count}**" if count else "0"


def output(**values):
    """Step outputs on GitHub, standard output everywhere."""
    lines = "".join(f"{key}={value}\n" for key, value in values.items())
    if os.environ.get("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as stream:
            stream.write(lines)
    print(lines, end="")


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    plan = commands.add_parser("matrix", help="write the job matrix as the step output 'matrix'")
    plan.add_argument("--pairs", default="", help=f"conversions; empty is {DEFAULT_PAIRS}")
    join = commands.add_parser("report", help="write the joined report, and the step output 'verdict'")
    join.add_argument("--matrix", required=True, help="the matrix the jobs were started from, as JSON")
    join.add_argument("--results", required=True, help="directory holding one <from>-to-<to> directory per job")
    join.add_argument("--out", required=True, help="Markdown file to write")
    options = parser.parse_args(arguments)
    if options.command == "matrix":
        output(matrix=json.dumps(matrix(options.pairs)))
    else:
        text, verdict = report(json.loads(options.matrix), options.results)
        Path(options.out).write_text(text, encoding="utf-8")
        output(verdict=verdict)


if __name__ == "__main__":
    try:
        main()
    except ValueError as error:
        sys.exit("error: " + str(error))
