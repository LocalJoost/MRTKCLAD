"""MR interaction regression for MRTKCLAD, as 8 scenarios in a fresh CladTestScene Play session.

Every scenario starts from the same clean state: the CLAD session is restarted (click counters at 0, hands untracked,
eyes following the head), the fixtures are reset (cube at its start pose and size, a fresh dwell button) and the camera
is back at the origin. Every step carries a plain-language description, which the live test card shows as a timeline.
Add --watch [--fps N] [--pause S] to slow the run down for a human (see clad_stage.py).
"""
from __future__ import annotations

import json
from pathlib import Path
from clad_stage import Stage
from mrtkclad_client import Client, UnityCommands, RESULTS

FIXTURES = "LocalJoost.MRTKCLAD.Tests.CladInteractionFixtures"
SCENARIOS = 8


def v(x: float, y: float, z: float) -> dict:
	return {"x": x, "y": y, "z": z}


def s(action: str, description: str, **fields) -> dict:
	"""One CLAD step with the sentence the test card shows for it."""
	return {"action": action, "description": description, **fields}


def hands(description: str, left: dict, right: dict, rotation: dict | None = None, shape: str = "Pinch") -> dict:
	pose = rotation or v(0, 0, 0)
	return s("Hands", description, frames=60, settleFrames=20,
		left={"position": left, "shape": shape, "anchor": "Grab", "rotation": pose},
		right={"position": right, "shape": shape, "anchor": "Grab", "rotation": pose})


def main() -> None:
	client = Client()
	commands = UnityCommands()
	stage = Stage(commands, "MR interactions", unit="Scenario", total=SCENARIOS)
	created = False
	report = {"state": "running", "checks": [], "verified": {}, "jobs": []}

	def evaluate(code: str):
		return commands.evaluate(code)

	def fresh() -> None:
		if client.call("clad_status")["active"]:
			client.call("clad_end_session")
		evaluate(f"return {FIXTURES}.Reset();")
		client.call("clad_start_session")
		client.job("clad_perform", {"step": {"action": "Camera", "position": v(0, 0, 0), "rotation": v(0, 0, 0)}})

	def scenario(title: str, purpose: str, focus: tuple[str, ...], checks: tuple[str, ...] = (), expected_failure: bool = False) -> None:
		fresh()
		stage.show(title, focus, expected_failure, purpose=purpose, checks=checks)

	def run(name: str, *steps: dict, expected: str = "succeeded", on_failure: str | None = None) -> dict:
		sequence = {"name": name, "steps": list(steps)}
		if on_failure:
			sequence["onFailure"] = on_failure
		job = client.job("clad_run", {"sequence": sequence}, expected)
		report["jobs"].append(job)
		return job

	def done() -> None:
		report["checks"].append(stage.name)
		report["verified"][stage.name] = stage.passed()

	def turned(degrees: float) -> dict:
		# Closing a grab tilts the cube a few degrees, so the expectation starts from the pose it has now.
		return evaluate(f'var q = (UnityEngine.Quaternion.Euler(0,{degrees},0) * UnityEngine.GameObject.Find("CLAD Manipulation Fixture")'
			'.transform.rotation).eulerAngles; return new { x=q.x, y=q.y, z=q.z };')

	try:
		status = client.call("clad_status")
		assert status["playing"] and not status["active"], "Open a fresh CladTestScene Play session without a CLAD session."
		targets = evaluate(f"return {FIXTURES}.Create();")
		created = True
		stage.start()
		cube, voice, dwell, button = targets["manipulation"], targets["voice"], targets["dwell"], "ToggleButton"
		away = v(0, 1, 1)

		scenario("Press a button with the hand ray",
			"A far hand ray must only select a button when the pinch closes far enough, and must click it once on release.",
			(button,), checks=("CLAD's hand status reports the 25% pinch it simulates",))
		run("partial pinch",
			s("Gaze", "The eyes look at the button", target=button),
			s("Hand", "The right hand comes into view in front of the head", anchor="Device", position=v(.08, -.03, .3), rotation=v(0, 0, 0)),
			s("AimHand", "The hand ray points at the button", target=button),
			s("PinchAmount", "The hand closes its pinch to 25%", amount=.25),
			s("Assert", "Button shows 25% press progress but is not selected", target=button, selected=False, selectionProgress=.25, tolerance=.02))
		amount = client.call("clad_status")["hands"][1]["amount"]
		assert abs(amount - .25) < .001, amount
		stage.confirm(0, f"pinch {amount:.2f}")
		run("full pinch",
			s("PinchAmount", "The hand closes its pinch to 90%", amount=.9),
			s("Assert", "Button is selected", target=button, selected=True),
			s("Release", "The hand opens its pinch"),
			s("Assert", "Button is released and clicked exactly once", target=button, selected=False, clicks=1),
			s("HideHand", "The hand leaves the view"))
		done()

		scenario("Voice command needs eye focus",
			"The voice button only listens while you look at it: the same keyword must be ignored when looking away.", (voice,))
		run("speech",
			s("Gaze", "The eyes look away from the button", position=away),
			s("Wait", "Waits half a second", frames=30),
			s("Assert", "Button is not looked at", target=voice, gazeHovered=False),
			s("Speech", "Says the keyword in capitals while looking away", keyword=targets["keyword"].upper()),
			s("Wait", "Waits a second", frames=60),
			s("Assert", "Button ignored the command: 0 clicks", target=voice, clicks=0),
			s("Gaze", "The eyes look at the button", target=voice),
			s("WaitUntil", "Button registers the eye focus", target=voice, gazeHovered=True, timeoutSeconds=3),
			s("Speech", "Says the keyword again", keyword=targets["keyword"]),
			s("Wait", "Waits half a second", seconds=.5),
			s("Assert", "Button clicked exactly once and is released again", target=voice, clicks=1, selected=False))
		done()

		scenario("Click a button by looking at it",
			"Resting the eyes on a dwell button must click it exactly once, also when the click closes the button.", (dwell,))
		run("dwell",
			s("Dwell", "The eyes rest on the button for 1.5 s", target=dwell, seconds=1.5),
			s("Assert", "Button clicked exactly once and is released", target=dwell, clicks=1, selected=False),
			s("Gaze", "The eyes look away", position=away),
			s("Wait", "Waits half a second", frames=30))
		evaluate(f"return {FIXTURES}.CloseOnClick();")
		run("dwell closes",
			s("Dwell", "Now set to close when clicked: the eyes rest on it again", target=dwell, seconds=1.5),
			s("Assert", "Button closed itself after the click", target=dwell, exists=False))
		done()

		scenario("Move and tilt with one hand",
			"One hand must be able to pick up the cube, move and tilt it, and let go so that it stays put.", (cube,))
		run("one hand",
			s("Drag", "Grabs the cube, moves it 6 cm right and 3 cm up, tilts it 20 degrees, lets go", target=cube,
				position=v(.06, -.12, .65), rotation=v(0, 0, 20), frames=60, settleFrames=20, tolerance=.01, angleTolerance=2),
			s("Assert", "Cube stays at the new pose and nothing holds it", target=cube, position=v(.06, -.12, .65),
				rotation=v(0, 0, 20), selected=False, tolerance=.01, angleTolerance=2),
			s("Grab", "The hand grabs the cube where it is now", target=cube),
			s("Assert", "Cube is held by one hand", target=cube, selected=True, selectionCount=1),
			s("Release", "The hand opens"),
			s("Assert", "Cube is free again", target=cube, selected=False))
		done()

		scenario("Scale, rotate and move with two hands",
			"Two hands holding the cube at the same time must scale it, turn it and move it, then free it together.", (cube,))
		# The hands pinch 1.5 cm outside the side faces (half-extent 0.1, growing to 0.15) so they never sink into the cube.
		run("two hands grab and scale",
			s("Grab", "The left hand grabs the left side", target=cube, hand="Left", position=v(-.115, -.15, .65), frames=30, settleFrames=10),
			s("Grab", "The right hand grabs the right side", target=cube, hand="Right", position=v(.115, -.15, .65), frames=30, settleFrames=10),
			s("Assert", "Cube is held by both hands", target=cube, selectionCount=2),
			hands("Both hands move apart by half the cube's size", v(-.1725, -.15, .65), v(.1725, -.15, .65)),
			s("Assert", "Cube grew from 20 to 30 cm and both hands still hold it", target=cube, scale=v(.3, .3, .3), selectionCount=2, tolerance=.01))
		expected = turned(45)
		run("two hands rotate",
			hands("Both hands circle 45 degrees around the cube", v(-.121976, -.15, .771976), v(.121976, -.15, .528024), v(0, 45, 0)),
			s("Assert", "Cube turned 45 degrees and kept its size", target=cube, rotation=expected, scale=v(.3, .3, .3),
				selectionCount=2, angleTolerance=2, tolerance=.01))
		position = client.call("clad_inspect", {"target": cube})["position"]
		run("two hands move and let go",
			hands("Both hands move 5 cm right and 5 cm up", v(-.071976, -.10, .771976), v(.171976, -.10, .528024), v(0, 45, 0)),
			s("Assert", "Cube moved along", target=cube, position=v(position["x"] + .05, position["y"] + .05, position["z"]), tolerance=.01),
			hands("Both hands open", v(-.071976, -.10, .771976), v(.171976, -.10, .528024), v(0, 45, 0), "Open"),
			s("Assert", "Cube is free", target=cube, selectionCount=0, selected=False))
		done()

		scenario("One-line Scale and Rotate commands",
			"The Scale and Rotate shortcuts must perform the whole two-hand gesture in a single step.", (cube,))
		run("scale",
			s("Scale", "Both hands grab the cube and push together to 80%", target=cube, factor=.8, tolerance=.01),
			s("Assert", "Cube is 16 cm and nothing holds it", target=cube, scale=v(.16, .16, .16), selectionCount=0, tolerance=.01))
		expected = turned(30)
		run("rotate",
			s("Rotate", "Both hands grab the cube and turn it 30 degrees", target=cube, degrees=30, angleTolerance=3),
			s("Assert", "Cube turned 30 degrees and kept its size", target=cube, rotation=expected, scale=v(.16, .16, .16),
				selectionCount=0, angleTolerance=3, tolerance=.01))
		done()

		scenario("Eyes, screenshots and waiting",
			"Supporting CLAD tools: the eyes can follow the head again, a screenshot is saved, and a client can wait for a job.",
			(button,), checks=("Eye status says: following the head, tracked", "The screenshot file is a valid PNG",
				"Submitting with wait returns the finished job"))
		run("eyes", s("Gaze", "The eyes look at the button", target=button), s("Gaze", "The eyes follow the head again", followHead=True))
		eyes = client.call("clad_status")["eyes"]
		assert eyes == {"mode": "followHead", "tracked": True}, eyes
		stage.confirm(0, f"{eyes['mode']}, tracked")
		shot = run("screenshot", s("Screenshot", "Saves what the Game view shows"))
		artifact = shot["Results"][-1]["screenshot"]
		assert artifact and Path(artifact).read_bytes().startswith(b"\x89PNG\r\n\x1a\n"), shot
		stage.confirm(1, Path(artifact).name)
		waited = client.call("clad_perform", {"step": s("Wait", "Waits half a second, submitted with wait", seconds=.5), "wait": 10})
		assert waited["State"] == "succeeded", waited
		stage.confirm(2, "state " + waited["State"])
		done()

		scenario("Mistakes are reported, not hidden",
			"Each step below fails on purpose. CLAD must report why, and never leave a hand holding something.",
			(cube, voice, button), expected_failure=True,
			checks=("After the failed check the session runs on with both hands released",
				"An unknown phrase fails with 'registered keyword' and ends the session",
				"Dwell on a button without gaze dwell fails with 'UseGazeDwell' and ends the session"))
		run("release on failure",
			s("Grab", "The hand grabs the cube", target=cube),
			s("Assert", "Impossible check: 99 clicks on the cube", target=cube, clicks=99),
			expected="failed", on_failure="Release")
		status = client.call("clad_status")
		assert status["active"] and all(not hand["tracked"] for hand in status["hands"]), status
		stage.confirm(0, "session active, hands untracked")
		run("cube is free", s("WaitUntil", "Nothing holds the cube any more", target=cube, selected=False, selectionCount=0, timeoutSeconds=3))
		for index, step, error in ((1, s("Speech", "Says a phrase no button listens to", keyword="clad unknown phrase"), "registered keyword"),
				(2, s("Dwell", "The eyes rest on a button without gaze dwell", target=button), "UseGazeDwell")):
			job = run(step["action"].lower(), step, expected="failed")
			assert error.lower() in job["Error"].lower(), job
			assert not client.call("clad_status")["active"], "Failed interaction retained input devices."
			stage.confirm(index, f"'{error}', session ended")
			client.call("clad_start_session")
		done()

		stage.finish(f"All {len(report['checks'])} scenarios passed")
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
				evaluate(f"{FIXTURES}.Cleanup(); return true;")
			RESULTS.mkdir(parents=True, exist_ok=True)
			(RESULTS / "mr-interactions.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
	print("MR interaction scenarios passed.", flush=True)


if __name__ == "__main__":
	main()