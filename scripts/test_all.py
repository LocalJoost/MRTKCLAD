#!/usr/bin/env python3
"""Runs every MRTKCLAD check on the development projects: one per supported MRTK line.

For each project: the EditMode tests, the three live suites (each in a fresh Play session of the test scene) and the six
Interaction Demos sequences. The projects must be open in the Unity Editor, out of Play mode, with saved scenes.

The main project (MRTK 4) develops the sample in Assets. Other projects get it the way a user does: imported from the
package's Samples~ through Package Manager, so run scripts/sync_sample.py first when the sample changed.

	python scripts/test_all.py
	python scripts/test_all.py --projects MRTKCLAD-MRTK3 --skip Live
"""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path

from enter_play import enter_play, evaluate, run, stop_play, wait_compiled

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "Packages" / "com.localjoost.mrtkclad"
TOOLS = PACKAGE / "Tools~"
PARTS = ("EditMode", "Live", "Demos")
SUITES = (("test_mcp.py", "--live"), ("test_interactions.py",), ("test_reliability.py",))
DEMOS = ("buttons", "hands", "buttons-far", "hands-far", "hand-menu", "hand-gestures")


def python(*args: str) -> tuple[int, str]:
	"""Runs a Python client from Tools~ with this interpreter; returns the exit code and the combined output."""
	response = subprocess.run([sys.executable, "-B", *args], capture_output=True, text=True, encoding="utf-8",
		errors="replace", env={**os.environ, "PYTHONIOENCODING": "utf-8"})
	return response.returncode, response.stdout + response.stderr


def last_lines(output: str, pattern: str, count: int) -> str:
	return "\n".join([line for line in output.splitlines() if re.search(pattern, line, re.IGNORECASE)][-count:])


class Results:
	def __init__(self) -> None:
		self.rows: list[tuple[str, str, bool]] = []

	def add(self, line: str, name: str, passed: bool, detail: str = "") -> None:
		self.rows.append((line, name, passed))
		print(f"  {'PASS' if passed else 'FAIL'}  {name} {detail}", flush=True)

	def summary(self) -> int:
		rows = [("MRTK", "Check", "Result"), *((line, name, "PASS" if passed else "FAIL") for line, name, passed in self.rows)]
		widths = [max(len(row[column]) for row in rows) for column in range(3)]
		print()
		for row in rows:
			print("  ".join(value.ljust(width) for value, width in zip(row, widths)).rstrip())
		failures = sum(1 for row in self.rows if not row[2])
		print()
		print(f"{failures} check(s) failed." if failures else f"All {len(self.rows)} checks passed.")
		return 1 if failures else 0


def test_project(project: Path, skip: set[str], sample: str, results: Results) -> None:
	manifest = (project / "Packages" / "manifest.json").read_text(encoding="utf-8")
	match = re.search(r"org\.mixedrealitytoolkit\.input-(\d+)\.([\w.-]+?)\.tgz", manifest, re.IGNORECASE)
	if not match:
		raise RuntimeError(f"No MRTK input tarball in the manifest of {project}.")
	line = f"MRTK {match[1]}.{match[2]}"
	mrtk3 = match[1] == "3"
	print(f"\n=== {line}  ({project})", flush=True)
	stop_play(project)
	# The package's own test scene holds the MRTK 4 rig, and Unity refuses to open a scene from a read-only (Git, registry,
	# tarball) install. Otherwise the package creates a copy in Assets with the rig that is installed.
	test_scene = "Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity"
	embedded = (project / "Packages" / "com.localjoost.mrtkclad" / "package.json").is_file()
	if mrtk3 or not embedded:
		test_scene = "Assets/MRTKCLAD/Scenes/CladTestScene.unity"
		if not (project / test_scene).is_file() and run(project, "clad", "clad_create_test_scene")[0]:
			raise RuntimeError(f"Could not create the test scene in {project}.")
	demo_scene = f"{sample}/Scenes/InteractionDemos{'-MRTK3' if mrtk3 else ''}.unity"
	if project != ROOT and "Demos" not in skip:
		imported = evaluate(project, "var s = System.Linq.Enumerable.First(UnityEditor.PackageManager.UI.Sample.FindByPackage("
			'"com.localjoost.mrtkclad", null)); return s.Import(UnityEditor.PackageManager.UI.Sample.ImportOptions.OverridePreviousImports'
			" | UnityEditor.PackageManager.UI.Sample.ImportOptions.HideImportWindow);")
		if imported is not True:
			raise RuntimeError(f"Could not import the sample into {project}.")
		wait_compiled(project)

	if "EditMode" not in skip:
		code, output, errors = run(project, "test", "run", "--mode", "editor", "--filter", "LocalJoost.MRTKCLAD.Editor.Tests",
			"--filter-type", "assembly", timeout=1800)
		passed = len(re.findall(r"\sPassed\s", output + errors))
		failed = len(re.findall(r"\sFailed\s", output + errors))
		results.add(line, "EditMode tests", failed == 0 and passed > 0, f"({passed} passed, {failed} failed)")
	if "Live" not in skip:
		for suite in SUITES:
			enter_play(project, test_scene)
			code, output = python(str(TOOLS / suite[0]), *suite[1:])
			detail = "" if code == 0 else "\n" + last_lines(output, r"FAILED|^\s+FAIL  |Error|assert", 6)
			results.add(line, "Live suite " + " ".join(suite), code == 0, detail)
		stop_play(project)
		wait_compiled(project)
	if "Demos" not in skip:
		sequences = [f"{sample}/Sequences/{name}.json" for name in DEMOS]
		code, output = python(str(TOOLS / "run_sequences.py"), "--scene", demo_scene, "--stop", *sequences)
		for name, sequence in zip(DEMOS, sequences):
			passed = re.search(rf"^PASS\s+{re.escape(sequence)}", output, re.IGNORECASE | re.MULTILINE) is not None
			results.add(line, "Demo " + name, passed)
		if code:
			print(last_lines(output, r"FAIL |^\s{7}\S", 8), flush=True)


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
	parser.add_argument("--projects", nargs="+", help="project folders (default: the main project and MRTKCLAD-MRTK3)")
	parser.add_argument("--skip", nargs="+", default=[], choices=PARTS, help="parts to leave out")
	arguments = parser.parse_args()
	projects = arguments.projects or [str(ROOT), str(ROOT / "MRTKCLAD-MRTK3")]
	version = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8"))["version"]
	sample = f"Assets/Samples/MRTKCLAD/{version}/Interaction Demos"
	results = Results()
	for folder in projects:
		project = Path(folder).resolve()
		# The Python clients in Tools~ find the project through this variable.
		os.environ["MRTKCLAD_PROJECT"] = str(project)
		try:
			test_project(project, set(arguments.skip), sample, results)
		except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
			print(f"error: {error}", file=sys.stderr)
			return 1
		finally:
			os.environ.pop("MRTKCLAD_PROJECT", None)
	return results.summary()


if __name__ == "__main__":
	sys.exit(main())
