"""Native MCP live regressions for diagnostics, conditions, control input and lifecycle evidence.
Run in a fresh CladTestScene Play session, without an active CLAD session.
Add --watch [--fps N] [--pause S] to slow the run down for a human (see clad_stage.py).
"""
from __future__ import annotations

import json
from pathlib import Path
import time
from typing import Callable

from clad_stage import Stage
from mrtkclad_client import Client, UnityCommands, RESULTS


def main() -> None:
	client = Client()
	commands = UnityCommands()
	stage = Stage(commands, "Reliability")
	report = {"state": "running", "checks": [], "verified": {}, "jobs": []}
	created = False
	measured: dict = {}

	def evaluate(code: str):
		return commands.evaluate(code)

	def check(name: str) -> None:
		report["checks"].append(name)
		report["verified"][name] = stage.passed()

	def v(x, y, z):
		return {"x": x, "y": y, "z": z}

	def run(name: str, *steps: dict, focus: tuple[str, ...] | None = None, purpose: str = "", checks: tuple[str, ...] = (),
			setup: Callable[[], None] | None = None, verify: Callable[[dict], None] | None = None):
		"""Runs one test as a CLAD job: setup() prepares the scene while the card shows, verify(job) checks what the job cannot."""
		stage.show(name, focus, purpose=purpose, checks=checks)
		if setup:
			setup()
		job = client.job("clad_run", {"sequence": {"name": name, "steps": steps}})
		report["jobs"].append(job)
		if verify:
			verify(job)
		check(name)
		return job

	try:
		status = client.call("clad_status")
		assert status["playing"] and not status["active"], "Use a fresh CladTestScene Play session."
		created = True
		base = evaluate("return LocalJoost.MRTKCLAD.Tests.CladInteractionFixtures.Create();")
		targets = evaluate("return LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Create();")
		label_focus = (targets["label"],)
		stage.start()
		stage.show("Read-only doctor checks actual APIs, package versions and runtime readiness",
			purpose="clad_doctor inspects the setup (MRTK APIs, package versions, Play Mode) without changing anything.",
			checks=("The doctor reports ready", "It did not start a CLAD session"))
		doctor = client.call("clad_doctor")
		assert doctor["ready"], doctor
		report["doctor"] = doctor
		assert not client.call("clad_status")["active"]
		check("Read-only doctor checks actual APIs, package versions and runtime readiness")
		stage.show("Label and capability discovery resolves the owning button and contact geometry", label_focus,
			purpose="Finding a button by its visible text must return the button itself, not its label, plus where a hand can touch it.",
			checks=("Searching label 'CLAD Confirm' that can be poked finds exactly one object",
				"text:CLAD Confirm resolves to that same button", "The button reports a grab contact point",
				"Searching label 'CLAD Confirm' alone returns only the button and its own text, not the containers above it"))
		found = client.call("clad_inspect", {"label": "CLAD Confirm", "capability": "poke"})
		assert found["total"] == 1, found
		button = found["objects"][0]["path"]
		everything = client.call("clad_inspect", {"label": "CLAD Confirm"})
		# The test card itself shows the text in its check list
		assert all(o["path"] == button or o["path"].startswith((button + "/", "CLAD Test Panel/")) for o in everything["objects"]), everything
		label = client.call("clad_inspect", {"target": "text:CLAD Confirm"})
		assert label["target"] == found["objects"][0]["target"] and label["geometry"]["grabContact"], label
		check("Label and capability discovery resolves the owning button and contact geometry")
		client.call("clad_start_session")

		def report_file(job: dict) -> None:
			assert Path(job["ReportPath"]).is_file(), job

		first = run("Real poke by visible label",
			{"action": "Camera", "position": v(0, 0, 0), "rotation": v(0, 0, 0)},
			{"action": "Poke", "target": "text:CLAD Confirm"},
			{"action": "Assert", "target": "text:CLAD Confirm", "clicks": 1}, focus=label_focus,
			purpose="The index finger pushes the button found by its label: one click, and the job leaves a JSON report.",
			checks=("The job's JSON report file exists",), verify=report_file)
		run("Condition wait handles delayed disappearance and stability",
			{"action": "WaitUntil", "target": targets["label"], "active": False, "stableSeconds": .1, "timeoutSeconds": 3}, focus=label_focus,
			purpose="The button hides itself after 0.6 s. WaitUntil must wait for that, not fail at once, and see it stay hidden.",
			setup=lambda: evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.DelayedVisibility("CLAD Labelled Fixture", false, .6); return true;'))
		run("Condition wait handles delayed activation",
			{"action": "WaitUntil", "target": targets["label"], "active": True, "timeoutSeconds": 3}, focus=label_focus,
			purpose="The button comes back after 0.6 s; WaitUntil must notice it.",
			setup=lambda: evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.DelayedVisibility("CLAD Labelled Fixture", true, .6); return true;'))
		stage.show("Completed jobs remain queryable after later submissions", label_focus,
			purpose="The poke job from earlier must still be retrievable by its id after other jobs ran.",
			checks=("clad_job returns that first job, in state succeeded",))
		assert client.call("clad_job", {"id": first["Id"]})["State"] == "succeeded"
		check("Completed jobs remain queryable after later submissions")
		occluded = (targets["label"], "CLAD Gaze Occluder")
		stage.show("Inspect reports the collider blocking the line of sight", occluded,
			purpose="A panel now stands between the eyes and the button. Inspect must say the view is blocked, and by what.",
			checks=("Line of sight to the button is reported as not clear", "The blocker is named: CLAD Gaze Occluder"))
		evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.OccludeLabel(true); return true;')
		sight = client.call("clad_inspect", {"target": "text:CLAD Confirm"})["geometry"]["lineOfSight"]
		assert sight["clear"] is False and sight["blocker"].endswith("CLAD Gaze Occluder"), sight
		check("Inspect reports the collider blocking the line of sight")
		run("A real occluder blocks gaze hover",
			{"action": "Gaze", "target": "text:CLAD Confirm"},
			{"action": "WaitUntil", "target": "text:CLAD Confirm", "gazeHovered": False, "stableSeconds": .1}, focus=occluded,
			purpose="The eyes look at the hidden button: the gaze ray must stop at the panel, so the button is not gaze-hovered.")

		def remove_occluder() -> None:
			evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.OccludeLabel(false); return true;')
			assert client.call("clad_inspect", {"target": "text:CLAD Confirm"})["geometry"]["lineOfSight"]["clear"] is True

		run("Removing occlusion restores gaze hover",
			{"action": "WaitUntil", "target": "text:CLAD Confirm", "gazeHovered": True}, focus=label_focus,
			purpose="The panel is removed while the eyes keep looking: the button must become gaze-hovered.",
			checks=("Inspect reports a clear line of sight again",), setup=remove_occluder)
		card_focus = ("CLAD Card Button A",)

		def caption_discovery(job: dict) -> None:
			caption = client.call("clad_inspect", {"target": "text:CLAD Card Caption"})
			assert caption["visible"] is True and caption["path"].endswith("CLAD Card A/Caption"), caption
			clipped = client.call("clad_inspect", {"label": "CLAD Card Caption", "visible": False})
			assert clipped["total"] == 1 and clipped["objects"][0]["path"].endswith("CLAD Card B/Caption"), clipped
			buttons = client.call("clad_inspect", {"filter": "CLAD Card List", "component": "StatefulInteractable"})
			assert buttons["total"] == 2, buttons

		run("A caption beside its button presses that button; a clipped duplicate is skipped",
			{"action": "Camera", "position": v(0, 0, 0), "rotation": v(0, 0, 0)},
			{"action": "Poke", "target": "text:CLAD Card Caption", "description": "Pressing the caption presses the button beside it, once"},
			{"action": "Assert", "target": "CLAD Card Button A", "clicks": 1},
			{"action": "Assert", "target": "CLAD Card Button B", "clicks": 0},
			# Descriptions keep the caption off the test card, where text~: would match it too
			{"action": "Poke", "target": "text~:card capt", "description": "Pressing again by part of the caption, ignoring case, finds the same button"},
			{"action": "Assert", "target": "CLAD Card Button A", "clicks": 2}, focus=card_focus,
			purpose="Two cards show the same caption next to (not on) their button; the second card is scrolled out of view. "
				"text:Caption and text~:part must both press the visible card's button.",
			checks=("Inspect reports the visible caption as visible", "The label filter finds the clipped caption with visible=false",
				"The component filter matches the buttons through their StatefulInteractable base class"), verify=caption_discovery)
		label_position = client.call("clad_inspect", {"target": targets["label"]})["position"]

		def head_pose() -> tuple[dict, dict]:
			camera = client.call("clad_status")["camera"]
			return camera["position"], camera["rotation"]

		def walked_up(job: dict) -> None:
			position, _ = head_pose()
			ahead = ((position["x"] - label_position["x"]) ** 2 + (position["z"] - label_position["z"]) ** 2) ** .5
			assert abs(ahead - .3) < .005 and abs(position["y"] - label_position["y"] - .05) < .005, position

		run("LookAt walks up to a target",
			{"action": "Camera", "position": v(0, 0, 0), "rotation": v(0, 0, 0)},
			{"action": "LookAt", "target": targets["label"], "viewDistance": .3, "viewHeight": .05}, focus=label_focus,
			purpose="The head walks to 30 cm in front of the button, 5 cm above it, and faces it.",
			checks=("The head stands 30 cm in front of the button and 5 cm above it",), verify=walked_up)
		_, before = head_pose()

		def turned(job: dict) -> None:
			_, after = head_pose()
			assert abs((after["y"] - before["y"] + 180) % 360 - 180 - 30) < .5, (before, after)

		run("MoveCamera turns the head relative to where it looks",
			{"action": "MoveCamera", "rotation": v(0, 30, 0)}, focus=label_focus,
			purpose="The head turns 30 degrees to the right from where it was looking.",
			checks=("The yaw grew by 30 degrees",), verify=turned)
		client.call("clad_perform", {"step": {"action": "Camera", "position": v(0, 0, 0), "rotation": v(0, 0, 0)}, "wait": 10})
		handle_focus = (targets["handle"],)

		def smoothing(job: dict) -> None:
			assert client.call("clad_inspect", {"target": targets["handle"]})["manipulation"]["smoothingNear"] is True

		run("Smoothed Drag respects separate host and off-centre contact",
			{"action": "Drag", "target": targets["handle"], "position": v(-.15, -.10, .65), "rotation": v(0, 0, 15),
			 "frames": 60, "settleFrames": 20, "tolerance": .01, "angleTolerance": 3, "stableSeconds": .1, "timeoutSeconds": 5},
			{"action": "Assert", "target": targets["host"], "position": v(-.15, -.10, .65), "rotation": v(0, 0, 15), "tolerance": .01, "angleTolerance": 3},
			{"action": "HideHand"}, focus=handle_focus,
			purpose="This object moves through a separate handle, with smoothing. Dragging the handle must put the host object at the requested pose.",
			checks=("The handle really uses near smoothing (smoothingNear)",), verify=smoothing)
		before = client.call("clad_inspect", {"target": targets["host"]})["rotation"]
		report["preservedDragRotation"] = before
		run("Drag without rotation preserves the pre-grab host orientation",
			{"action": "Drag", "target": targets["handle"], "position": v(-.12, -.10, .65),
			 "frames": 60, "settleFrames": 20, "tolerance": .01, "angleTolerance": 3, "stableSeconds": .1, "timeoutSeconds": 5},
			{"action": "Assert", "target": targets["host"], "position": v(-.12, -.10, .65), "rotation": before, "tolerance": .01, "angleTolerance": 3},
			{"action": "HideHand"}, focus=handle_focus,
			purpose="A Drag that only asks for a new position must keep the orientation the object had before the grab.")
		slider_focus = (targets["slider"],)
		run("Slider fixture becomes ready", {"action": "Wait", "seconds": .15}, focus=slider_focus,
			purpose="Swaps the cubes for a slider panel and lets it settle.",
			setup=lambda: evaluate('UnityEngine.GameObject.Find("CLAD Manipulation Fixture").SetActive(false); LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Activate("CLAD Offset Host", false); LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Activate("CLAD Slider Canvas", true); return true;'))
		slider = evaluate("return LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.SliderPose();")
		run("Slider changes to measured 0.8 through real near-hand input",
			{"action": "Hand", "anchor": "Grab", "position": slider["start"], "rotation": v(0, 0, 0), "shape": "Open", "frames": 60},
			{"action": "Wait", "seconds": .1},
			{"action": "Hand", "anchor": "Grab", "position": slider["start"], "shape": "Grab", "frames": 30},
			{"action": "WaitUntil", "target": targets["slider"], "selected": True},
			{"action": "Hand", "anchor": "Grab", "position": slider["destination"], "shape": "Grab", "frames": 60},
			{"action": "Release"},
			{"action": "WaitUntil", "target": targets["slider"], "sliderValue": .8, "selected": False, "tolerance": .025, "timeoutSeconds": 3},
			{"action": "HideHand"}, focus=slider_focus,
			purpose="Low-level hand moves: grab the slider handle, slide it to the 0.8 mark and let go. The slider must read 0.8.")
		run("SetSlider drives the real slider handle to 0.3",
			{"action": "SetSlider", "target": targets["slider"], "sliderValue": .3, "tolerance": .025},
			{"action": "Assert", "target": targets["slider"], "sliderValue": .3, "selected": False, "tolerance": .025}, focus=slider_focus,
			purpose="The one-line SetSlider command does the same with the real handle, now to 0.3.")
		scroll_focus = (targets["scroll"],)
		run("Scroll fixture becomes ready", {"action": "Wait", "seconds": .2}, focus=scroll_focus,
			purpose="Swaps the slider for a scrolling list and lets it settle.",
			setup=lambda: evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Activate("CLAD Slider Canvas", false); LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Activate("CLAD Scroll Canvas", true); UnityEngine.GameObject.Find("ToggleButton").SetActive(false); UnityEngine.GameObject.Find("RotatedButton").SetActive(false); return true;'))
		scroll = evaluate("return LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.ScrollPose();")
		d = scroll["destination"]
		rotation = evaluate(f'var r=UnityEngine.Quaternion.LookRotation(new UnityEngine.Vector3({d["x"]}f,{d["y"]}f,{d["z"]}f)-new UnityEngine.Vector3(.08f,-.03f,.3f)).eulerAngles; return new {{x=r.x,y=r.y,z=r.z}};')

		def scrolled(job: dict) -> None:
			actual = client.call("clad_inspect", {"target": targets["scroll"]})["scrollPosition"]
			distance = sum((actual[a] - scroll["initial"][a]) ** 2 for a in ("x", "y")) ** .5
			assert distance > .02, (actual, scroll)
			measured["scroll"] = actual

		run("Scroll panel receives real far-hand selection and movement",
			{"action": "Gaze", "target": scroll["target"]},
			{"action": "Hand", "anchor": "Device", "position": v(.08, -.03, .3)},
			{"action": "AimHand", "target": scroll["target"]},
			{"action": "PinchAmount", "amount": 1},
			{"action": "WaitUntil", "target": scroll["target"], "selected": True},
			{"action": "Wait", "seconds": .1},
			{"action": "Hand", "anchor": "Device", "shape": "Pinch", "rotation": rotation, "position": v(.08, -.03, .3), "frames": 60},
			{"action": "Release"},
			{"action": "Wait", "seconds": .2},
			{"action": "HideHand"}, focus=scroll_focus,
			purpose="The hand ray pinches on a list item and turns while pinched: the list must scroll.",
			checks=("The list moved more than 2% of its scroll range",), verify=scrolled)
		actual = measured["scroll"]
		run("Scroll position assertion checks measured normalized coordinates",
			{"action": "Assert", "target": targets["scroll"], "scrollPosition": actual, "tolerance": .01}, focus=scroll_focus,
			purpose="Asserts the scroll position just measured by inspect, so the scrollPosition check provably reads the real list.")
		axes = evaluate('var r = UnityEngine.GameObject.Find("CLAD Scroll Fixture").GetComponent<MixedReality.Toolkit.UX.Experimental.Scrollable>().ScrollRect; return new { h = r.horizontal, v = r.vertical };')
		goal = {a: (.2 if actual[a] > .5 else .8) if axes[s] else actual[a] for a, s in (("x", "h"), ("y", "v"))}
		goal["z"] = 0
		report["scrollGoal"] = goal
		run("Scroll command reaches a normalized position through real far-hand input",
			{"action": "Scroll", "target": targets["scroll"], "scrollPosition": goal, "tolerance": .05},
			{"action": "Assert", "target": targets["scroll"], "scrollPosition": goal, "tolerance": .05}, focus=scroll_focus,
			purpose="The one-line Scroll command drags the list with the hand ray to a requested position, without clicking an item.")
		constrained_focus = (targets["constrained"],)
		run("Tracking loss releases a real near grab",
			{"action": "Grab", "target": targets["constrained"], "frames": 30, "settleFrames": 10},
			{"action": "HideHand"},
			{"action": "WaitUntil", "target": targets["constrained"], "selected": False, "selectionCount": 0, "timeoutSeconds": 3}, focus=constrained_focus,
			purpose="The hand grabs the cube and then loses tracking (leaves the view): MRTK must drop the grab.",
			setup=lambda: evaluate('UnityEngine.GameObject.Find("CLAD Scroll Canvas").SetActive(false); return true;'))
		run("Gaze dwell follows a moving target",
			{"action": "Dwell", "target": base["dwell"], "seconds": 1.5},
			{"action": "Assert", "target": base["dwell"], "clicks": 1},
			{"action": "Gaze", "position": v(0, 1, 1)}, focus=(base["dwell"],),
			purpose="The dwell button moves while it is looked at: the eyes follow it and it must still click exactly once.",
			setup=lambda: evaluate('LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.MoveGazeTarget("CLAD Dwell Fixture"); return true;'))
		run("Gaze dwell clicks when the eyes already rest on the target",
			{"action": "Gaze", "target": base["dwell"]},
			{"action": "Wait", "seconds": 1},
			{"action": "Dwell", "target": base["dwell"], "seconds": 1.5},
			{"action": "Gaze", "position": v(0, 1, 1)}, focus=(base["dwell"],),
			purpose="MRTK dwells once per gaze hover. The eyes already rest on the button and it has clicked; Dwell must look away "
				"and back so it clicks exactly once more.")
		stage.show("Constraint failure retains expected/actual, failed step, pre-cleanup input, logs, native PNG and JSON report", constrained_focus, True,
			purpose="Drags a cube that a constraint stops at x = 0.25 towards x = 0.35. The job must fail and keep everything needed to diagnose it.",
			checks=("The job fails and ends the session", "Evidence names the failed step and its target",
				"Evidence lists expected versus actual values", "The input state was captured before cleanup",
				"A JSON report and a PNG screenshot were written", "The constraint kept the cube at x = 0.25"))
		failed = client.job("clad_perform", {"step": {"action": "Drag", "target": targets["constrained"],
			"position": v(.35, -.2, .65), "frames": 30, "settleFrames": 10, "timeoutSeconds": .5}}, "failed")
		assert not client.call("clad_status")["active"]
		assert failed["Step"]["Target"] == targets["constrained"] and failed["Evidence"]["Mismatches"], failed
		assert failed["Evidence"]["InputState"]["active"] is True, failed
		assert Path(failed["ReportPath"]).is_file() and failed["Evidence"]["Screenshot"], failed
		assert Path(failed["Evidence"]["Screenshot"]).read_bytes().startswith(b"\x89PNG\r\n\x1a\n")
		report["failureEvidence"] = failed
		constrained = client.call("clad_inspect", {"target": targets["constrained"]})
		assert abs(constrained["position"]["x"] - .25) < .01, constrained
		check("Constraint failure retains expected/actual, failed step, pre-cleanup input, logs, native PNG and JSON report")
		client.call("clad_start_session")
		stage.show("WaitUntil timeout is explicit and releases devices", label_focus, True,
			purpose="Waits 0.15 s for the button to hide, which never happens. It must fail with a timeout that names the property.",
			checks=("The failure lists a mismatch on 'active'",))
		failed_wait = client.job("clad_perform", {"step": {"action": "WaitUntil", "target": targets["label"], "active": False, "timeoutSeconds": .15}}, "failed")
		assert failed_wait["Evidence"]["Mismatches"][0]["Property"] == "active", failed_wait
		check("WaitUntil timeout is explicit and releases devices")
		client.call("clad_start_session")
		stage.show("Unloading the scene containing the rig releases input and persists failed job", None, True,
			purpose="While a 30 s wait runs, the scene holding the camera rig is unloaded (the card disappears with the camera). "
				"CLAD must end the session and record the job as failed instead of hanging.",
			checks=("Within 10 s the session is no longer active", "The job is recorded as failed"))
		client.call("clad_run", {"sequence": {"name": "Scene-unload cleanup", "steps": [{"action": "Wait", "seconds": 30}]}})
		evaluate('var camera = UnityEngine.Camera.main; var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("CLAD ephemeral rig scene"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camera.transform.root.gameObject, scene); UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene); return true;')
		deadline = time.monotonic() + 10
		while time.monotonic() < deadline:
			status = client.call("clad_status")
			if not status["active"]:
				break
			time.sleep(.1)
		assert not status["active"] and status["job"]["State"] == "failed", status
		check("Unloading the scene containing the rig releases input and persists failed job")
		stage.finish(f"All {len(report['checks'])} tests passed")
		report["state"] = "succeeded"
	except Exception as error:
		report["state"] = "failed"
		report["error"] = str(error)
		stage.failed(error)
		stage.finish(f"Stopped: '{stage.name}' failed")
		raise
	finally:
		try:
			if client.call("clad_status")["active"]:
				client.call("clad_end_session")
		finally:
			client.close()
			stage.close()
			if created:
				evaluate("LocalJoost.MRTKCLAD.Tests.CladAdvancedFixtures.Cleanup(); LocalJoost.MRTKCLAD.Tests.CladInteractionFixtures.Cleanup(); return true;")
			RESULTS.mkdir(parents=True, exist_ok=True)
			(RESULTS / "reliability.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
	print("Reliability regression passed.", flush=True)


if __name__ == "__main__":
	main()
