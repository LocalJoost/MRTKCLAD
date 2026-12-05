"""Run MRTKCLAD sequence files and print each step as it passes.

	python run_sequences.py "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/buttons.json"
	python run_sequences.py --scene "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Scenes/InteractionDemos.unity" --stop <sequences...>

Without --scene the Editor must already be in Play mode. With --scene, a Play session that is already running is reused as it is
(a warning says so when it has a different scene open); stop Play mode first for a freshly loaded scene. A CLAD session is started whenever none is active (a failed sequence ends its
session) and ended again afterwards. Exit code 0 means every sequence passed; reports are in Library/MRTKCLAD/Results.
"""
from __future__ import annotations

import argparse
import json
import sys
import time
from typing import Any

from mrtkclad_client import Client, UnityCommands


def field(item: dict[str, Any] | None, name: str) -> Any:
	"""Read a job/step field whether the server serialized it in PascalCase or camelCase."""
	if not item:
		return None
	return item.get(name, item.get(name[0].lower() + name[1:]))


def describe(step: dict[str, Any] | None) -> str:
	action, target = field(step, "Action"), field(step, "Target")
	return field(step, "Description") or (f"{action} {target}" if target else str(action))


def playing(unity: UnityCommands) -> bool:
	try:
		return unity.evaluate("return UnityEditor.EditorApplication.isPlaying && !UnityEditor.EditorApplication.isCompiling;") is True
	except RuntimeError:
		# Entering Play mode reloads the scripting domain; the Editor drops commands until it is back.
		return False


def enter_play(client: Client, unity: UnityCommands, scene: str) -> None:
	state = unity.evaluate(
		"var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); "
		"if (UnityEditor.EditorApplication.isPlaying) return \"playing:\" + active.path; "
		"if (active.isDirty) return \"dirty:\" + active.path; "
		f"UnityEditor.SceneManagement.EditorSceneManager.OpenScene({json.dumps(scene)}); return \"opened\";")
	if isinstance(state, str) and state.startswith("dirty:"):
		raise SystemExit(f"The open scene {state[6:]} has unsaved changes; save or discard them first.")
	if isinstance(state, str) and state.startswith("playing:"):
		# A running Play session is reused as it is: the scene is not reopened, so it keeps whatever earlier runs changed.
		if state[8:].replace("\\", "/").lower() != scene.replace("\\", "/").lower():
			print(f"WARNING: already in Play mode with {state[8:] or 'an unsaved scene'}; --scene {scene} is ignored. "
				"Stop Play mode first to run in that scene.", flush=True)
		else:
			print("Note: already in Play mode; reusing the running session instead of reloading the scene.", flush=True)
	else:
		client.call("editor_playmode_start")
	deadline = time.monotonic() + 60
	while not playing(unity):
		if time.monotonic() > deadline:
			raise SystemExit("Play mode did not start within 60 seconds.")
		time.sleep(0.5)
	# Keep simulating while the terminal has focus; this changes the running session only, not the project setting.
	unity.evaluate("UnityEngine.Application.runInBackground = true; return true;")
	time.sleep(2)


def run(client: Client, path: str) -> bool:
	print(f"\n=== {path}", flush=True)
	job = client.call("clad_run_file", {"path": path})
	steps = field(field(job, "Sequence"), "Steps") or []
	print(f"    {field(field(job, 'Sequence'), 'Name') or ''}", flush=True)
	shown = 0
	deadline = time.monotonic() + (field(job, "TimeoutSeconds") or 120) + 30
	while True:
		while shown < (field(job, "CompletedSteps") or 0):
			print(f"  ok   {shown + 1:>2}. {describe(steps[shown % len(steps)]) if steps else ''}", flush=True)
			shown += 1
		if field(job, "State") != "running":
			break
		if time.monotonic() > deadline:
			raise TimeoutError(f"Job {field(job, 'Id')} did not finish; inspect clad_job before rerunning.")
		time.sleep(0.2)
		job = client.call("clad_job", {"id": field(job, "Id")})
	passed = field(job, "State") == "succeeded"
	if not passed:
		print(f"  FAIL {shown + 1:>2}. {describe(field(job, 'Step'))}")
		print(f"       {field(job, 'Error')}")
		screenshot = field(field(job, "Evidence"), "Screenshot")
		if screenshot:
			print(f"       screenshot: {screenshot}")
	print(f"  {'PASSED' if passed else 'FAILED'}, report: {field(job, 'ReportPath')}", flush=True)
	return passed


def main() -> int:
	parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
	parser.add_argument("paths", nargs="+", help="Sequence files, as accepted by clad_run_file.")
	parser.add_argument("--scene", help="Open this scene and enter Play mode first.")
	parser.add_argument("--stop", action="store_true", help="Exit Play mode when done.")
	options = parser.parse_args()
	client = Client()
	unity = UnityCommands()
	started = False
	results = []
	try:
		if options.scene:
			enter_play(client, unity, options.scene)
		for path in options.paths:
			# A failed sequence ends its session, so make sure one is active before every file.
			if not client.call("clad_status")["active"]:
				client.call("clad_start_session")
				started = True
			results.append((path, run(client, path)))
	finally:
		if started and client.call("clad_status")["active"]:
			client.call("clad_end_session")
		if options.stop:
			client.call("editor_playmode_stop")
		client.close()
	print()
	for path, passed in results:
		print(f"{'PASS' if passed else 'FAIL'}  {path}")
	return 0 if len(results) == len(options.paths) and all(passed for _, passed in results) else 1


if __name__ == "__main__":
	sys.exit(main())
