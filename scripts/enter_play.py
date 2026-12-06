#!/usr/bin/env python3
"""Recompiles a Unity project that is open in the Editor, opens a scene and enters Play mode.

Development helper for the live test suites. Stops Play mode if it is running, refreshes the asset database, waits for
compilation, fails on compile errors, opens the scene and enters Play mode with background execution on for this Play
session only. Needs the Unity CLI (`unity`) and the Editor open on the project.

	python scripts/enter_play.py --scene Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity
	python scripts/enter_play.py --project MRTKCLAD-MRTK3 --scene Assets/MRTKCLAD/Scenes/CladTestScene.unity
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import time
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]


def run(project: Path, *args: str, timeout: float = 600) -> tuple[int, str, str]:
	"""Runs `unity command <args>` against the project and returns the exit code, stdout and stderr."""
	response = subprocess.run(["unity", "command", *args, "--project-path", str(project)], capture_output=True, text=True,
		encoding="utf-8", errors="replace", timeout=timeout)
	return response.returncode, response.stdout, response.stderr


def unity(project: Path, *args: str, timeout: float = 600) -> str:
	code, output, errors = run(project, *args, "--result-only", timeout=timeout)
	if code:
		raise RuntimeError(f"unity command {' '.join(args)} failed: {output}{errors}".strip())
	return output.strip()


def evaluate(project: Path, code: str) -> Any:
	"""Runs C# in the Editor and returns the value of its return statement."""
	return json.loads(unity(project, "eval", "--code", code))


def status(project: Path) -> str:
	code, output, errors = run(project, "editor.status", timeout=60)
	return output + errors


def wait_editor(project: Path, play_mode: str, seconds: float) -> None:
	deadline = time.monotonic() + seconds
	while True:
		time.sleep(2)
		text = status(project)
		# The status line reads "ready" in Edit mode and "playing" in Play mode.
		if (re.search(r"status: (ready|playing)", text) and "compiling: false" in text
				and "domainReloadInProgress: false" in text and f"playMode: {play_mode}" in text):
			return
		if time.monotonic() > deadline:
			raise RuntimeError(f"The Editor did not reach playMode={play_mode} within {seconds:.0f} seconds: {text}")


def wait_compiled(project: Path) -> None:
	# A refresh or import that starts a compile reloads the scripting domain; give it a moment to begin before polling.
	time.sleep(5)
	wait_editor(project, "stopped", 300)


def stop_play(project: Path) -> None:
	if "playMode: stopped" not in status(project):
		unity(project, "editor.playmode", "stop")
		wait_editor(project, "stopped", 60)


def enter_play(project: Path, scene: str) -> None:
	stop_play(project)
	evaluate(project, "UnityEditor.AssetDatabase.Refresh(); return true;")
	wait_compiled(project)
	if evaluate(project, "return UnityEditor.EditorUtility.scriptCompilationFailed;") is not False:
		raise RuntimeError("The project has compile errors; see the Unity console.")
	literal = scene.replace("\\", "/").replace('"', "")
	opened = evaluate(project, "var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); "
		'if (active.isDirty && !string.IsNullOrEmpty(active.path)) return "dirty"; '
		f'UnityEditor.SceneManagement.EditorSceneManager.OpenScene("{literal}"); return "opened";')
	if opened != "opened":
		raise RuntimeError("The open scene has unsaved changes; save or discard them first.")
	unity(project, "editor.playmode", "start")
	wait_editor(project, "playing", 120)
	time.sleep(2)
	evaluate(project, "UnityEngine.Application.runInBackground = true; return true;")
	print(f"Play mode: {literal} in {project}", flush=True)


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
	parser.add_argument("--project", default=str(ROOT), help="folder of the Unity project (default: this repository's main project)")
	parser.add_argument("--scene", required=True, help="asset path of the scene to open")
	arguments = parser.parse_args()
	try:
		enter_play(Path(arguments.project).resolve(), arguments.scene)
	except (RuntimeError, OSError, subprocess.TimeoutExpired) as error:
		print(f"error: {error}", file=sys.stderr)
		return 1
	return 0


if __name__ == "__main__":
	sys.exit(main())
