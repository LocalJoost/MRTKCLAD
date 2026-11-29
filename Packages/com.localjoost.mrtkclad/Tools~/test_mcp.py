"""Run with python test_mcp.py; add --live for Play Mode in CladTestScene.
With --live, add --watch [--fps N] [--pause S] to slow the run down for a human (see clad_stage.py).
"""
from __future__ import annotations

import base64
import json
import sys
import time
import unittest
from typing import Any
from unittest.mock import Mock, patch

from clad_stage import Stage
from mrtkclad_client import Client, UnityCommands, RESULTS


class ClientTests(unittest.TestCase):
	def test_native_json_result(self) -> None:
		result = {"content": [{"type": "text", "text": '{"active":false}'}]}
		self.assertEqual(Client.tool_value(result), {"active": False})

	def test_tool_failure_is_explicit(self) -> None:
		with self.assertRaises(AssertionError):
			Client.tool_value({"isError": True, "content": [{"type": "text", "text": "failed"}]})

	def test_invalid_json_is_explicit(self) -> None:
		with self.assertRaises(json.JSONDecodeError):
			Client.tool_value({"content": [{"type": "text", "text": "invalid"}]})

	def test_ambiguous_text_is_explicit(self) -> None:
		with self.assertRaises(RuntimeError):
			Client.tool_value({"content": []})

	@patch("mrtkclad_client.subprocess.run")
	def test_native_cli_result(self, run: Mock) -> None:
		run.return_value = Mock(returncode=0, stdout='{"success":true,"command":"command","data":{"result":{"success":true,"result":42}}}')
		self.assertEqual(UnityCommands().evaluate("return 42;"), 42)
		self.assertEqual(run.call_args.args[0][:4], ["unity", "command", "script", "eval"])
		self.assertEqual(run.call_args.args[0][-2:], ["--code", "return 42;"])

	@patch("mrtkclad_client.subprocess.run")
	def test_pipeline_1_bare_result(self, run: Mock) -> None:
		run.return_value = Mock(returncode=0, stdout='{"success":true,"result":42}')
		self.assertEqual(UnityCommands().evaluate("return x;"), {"success": True, "result": 42})
		self.assertEqual(UnityCommands().execute("clad clad_status", {}), {"success": True, "result": {"success": True, "result": 42}})

	@patch("mrtkclad_client.subprocess.run")
	def test_native_cli_failure(self, run: Mock) -> None:
		run.return_value = Mock(returncode=1, stdout="failed", stderr="error")
		with self.assertRaises(RuntimeError):
			UnityCommands().execute("script eval", {"code": "invalid"})


def smoke(live: bool) -> None:
	client = Client()
	stage = Stage(UnityCommands(), "MCP smoke") if live else None
	owns_session = False
	report: dict[str, Any] = {"checks": [], "verified": {}}

	def show(name: str, focus: tuple[str, ...] | None = None, expected_failure: bool = False,
			purpose: str = "", checks: tuple[str, ...] = ()) -> None:
		if stage:
			stage.show(name, focus, expected_failure, purpose=purpose, checks=checks)

	def passed(check: str) -> None:
		report["checks"].append(check)
		if stage:
			report["verified"][check] = stage.passed()

	try:
		initialized = client.request("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
													"clientInfo": {"name": "MRTKCLAD-Smoke", "version": "1.0"}})
		assert "tools" in initialized["capabilities"]
		tools = client.request("tools/list", {})["tools"]
		report["tools"] = [tool["name"] for tool in tools]
		client.tools = set(report["tools"])
		client.parameters = {tool["name"]: set(tool.get("inputSchema", {}).get("properties", {})) for tool in tools}
		assert len(set(report["tools"])) == len(report["tools"])
		for name in ("clad_perform", "clad_run", "clad_run_file", "clad_job", "clad_status", "clad_cancel", "game_view"):
			assert client.tool(name) in report["tools"], name
		assert not any(name in report["tools"] for name in ("run", "status", "cancel", "eval"))
		perform = next(tool for tool in tools if tool["name"] == client.tool("clad_perform"))
		assert perform["inputSchema"]["properties"]["step"]["type"] == "object"
		report["checks"].append("MCP initialization, unique names, structured schema and status tools/call")
		status = client.call("clad_status")
		if live:
			assert status["playing"] and not status["active"], "Open CladTestScene in unpaused Play Mode with no active CLAD session."
			stage.start()
			buttons = ("ToggleButton", "RotatedButton")
			for target in buttons:
				client.call("clad_inspect", {"target": target})
			client.call("clad_start_session")
			owns_session = True
			show("button-regression.json: both hands poke, toggle and click, rotated button, eye/head gaze", buttons,
				purpose="Replays the saved sequence file button-regression.json, exactly as an agent or CI would.")
			report["job"] = client.job("clad_run_file", {"path": "Packages/com.localjoost.mrtkclad/Tests/Sequences/button-regression.json"})
			passed("Both hands; real toggle/click events; rotated button; eye/head gaze")
			show("Native MCP game_view returns the same PNG it saves", buttons,
				purpose="Takes a screenshot through the Unity MCP server, the way an agent looks at the scene.",
				checks=("The reply carries a valid PNG image", "The saved file is byte-identical to that image"))
			screenshot = client.request("tools/call", {"name": client.tool("game_view"), "arguments": client.arguments("game_view", {
				"source": "camera", "width": 960, "height": 540,
				"save_path": "Library/MRTKCLAD/Results/mcp-lab.png", "include_inline_image": True})})
			assert not screenshot.get("isError"), screenshot
			images = [item["data"] for item in screenshot["content"] if item["type"] == "image"]
			png = base64.b64decode(images[0] if images else Client.tool_value(screenshot)["base64"], validate=True)
			assert png.startswith(b"\x89PNG\r\n\x1a\n") and len(png) > 2000
			assert (RESULTS / "mcp-lab.png").read_bytes() == png
			passed(f"Native MCP base64 PNG payload matches saved PNG ({len(png)} bytes)")
			show("Far pinch: hand ray aims at the toggle, pinch selects, release clicks", ("ToggleButton",),
				purpose="Clicks the toggle from a distance: the hand ray points at it and the fingers pinch, as on a HoloLens or Quest.")
			extra = [
				{"action": "Camera", "position": {"x": 0, "y": 0, "z": 0}, "rotation": {"x": 0, "y": 0, "z": 0}},
				{"action": "Gaze", "target": "ToggleButton"},
				{"action": "Hand", "anchor": "Device", "position": {"x": 0.08, "y": -0.03, "z": 0.3}},
				{"action": "AimHand", "target": "ToggleButton"},
				{"action": "Assert", "target": "ToggleButton", "hovered": True},
				{"action": "Hand", "anchor": "Device", "shape": "Pinch", "position": {"x": 0.08, "y": -0.03, "z": 0.3}},
				{"action": "Assert", "target": "ToggleButton", "selected": True},
				{"action": "Hand", "anchor": "Device", "shape": "Open", "position": {"x": 0.08, "y": -0.03, "z": 0.3}},
				{"action": "Assert", "target": "ToggleButton", "toggled": True, "clicks": 3},
				{"action": "Pinch"},
				{"action": "Assert", "target": "ToggleButton", "toggled": False, "clicks": 4},
				{"action": "HideHand"},
			]
			report["pinchJob"] = client.job("clad_run", {"sequence": {"name": "Far pinch", "steps": extra}})
			passed("Real MRTK pinch selection, release and click")
			show("Three repeated poke toggle cycles with an exact click count", ("ToggleButton",),
				purpose="Pokes the toggle on and off three times in one repeating job: no missed or double clicks.",
				checks=("The job reports all 12 steps", "The toggle counted exactly 10 clicks in total"))
			report["repeatedJob"] = client.job("clad_run", {"sequence": {"name": "Repeated toggle", "repeat": 3, "steps": [
				{"action": "Poke", "target": "ToggleButton"},
				{"action": "Assert", "target": "ToggleButton", "toggled": True},
				{"action": "Poke", "target": "ToggleButton"},
				{"action": "Assert", "target": "ToggleButton", "toggled": False},
			]}})
			assert report["repeatedJob"]["CompletedSteps"] == len(report["repeatedJob"]["Results"]) == 12
			client.job("clad_perform", {"step": {"action": "Assert", "target": "ToggleButton", "clicks": 10}})
			passed("Three repeated toggle cycles, exact cumulative click count and complete job snapshots")
			show("Every MRTK hand shape tracks its index tip at the requested position", (),
				purpose="Shows the right hand in all 11 MRTK hand shapes, one after the other, at the same spot.",
				checks=("Every shape is tracked with articulated joints", "The index fingertip is within 1 cm of the requested spot"))
			for shape in ("Flat", "Open", "Pinch", "Grab", "ThumbsUp", "Victory", "PinchSteadyWrist",
						  "OpenSteadyGrabPoint", "TeleportStart", "TeleportEnd", "Poke"):
				client.job("clad_perform", {"step": {"action": "Hand", "shape": shape,
					"position": {"x": 0.3, "y": -0.2, "z": 0.35}, "rotation": {"x": 0, "y": 25, "z": 0}}})
				measured = client.call("clad_status")["hands"][1]["observedIndexTip"]
				assert measured is not None, shape
				assert sum((measured[axis] - value) ** 2 for axis, value in zip(("x", "y", "z"), (0.3, -0.2, 0.35))) < 0.0001, (shape, measured)
			passed("All MRTK hand shapes produce tracked articulated joints at the requested index-tip position")
			show("Camera moves and eye gaze aims at the rotated button", ("RotatedButton",),
				purpose="Moves the head a few centimetres and points the eyes at the rotated button.",
				checks=("The camera ended at the requested position", "The eye ray starts at the camera", "The eye ray points at the button"))
			client.job("clad_run", {"sequence": {"steps": [
				{"action": "HideHand"},
				{"action": "Camera", "position": {"x": 0.03, "y": 0.02, "z": 0.01}, "rotation": {"x": 0, "y": 0, "z": 0}},
				{"action": "MoveCamera", "position": {"x": 0.02, "y": 0, "z": 0.01}},
				{"action": "Gaze", "target": "RotatedButton"}]}})
			measured = client.call("clad_status")
			observed = measured["observedCamera"]["position"]
			assert sum((observed[axis] - value) ** 2 for axis, value in zip(("x", "y", "z"), (0.05, 0.02, 0.02))) < 0.000001, observed
			assert all(abs(measured["gaze"]["position"][axis] - observed[axis]) < 0.001 for axis in ("x", "y", "z"))
			target = client.call("clad_inspect", {"target": "RotatedButton"})["position"]
			delta = [target[axis] - observed[axis] for axis in ("x", "y", "z")]
			length = sum(value * value for value in delta) ** 0.5
			assert sum(measured["gaze"]["forward"][axis] * delta[i] / length for i, axis in enumerate(("x", "y", "z"))) > 0.999
			passed("Observed camera movement and eye-device origin/direction match the world-space target")
			closing_target = UnityCommands().evaluate(
				'var clone = UnityEngine.Object.Instantiate(UnityEngine.GameObject.Find("ToggleButton")); '
				'clone.name = "CLAD Closing Fixture"; clone.transform.position = new UnityEngine.Vector3(0, -0.15f, 0.6f); '
				'clone.GetComponent<MixedReality.Toolkit.UX.PressableButton>().OnClicked.AddListener(() => UnityEngine.Object.Destroy(clone)); '
				'return "#" + clone.GetInstanceID();')
			show("Poking a close button that destroys itself", (closing_target,),
				purpose="Pokes a copy of the toggle that deletes itself when clicked, like a dialog's close button.")
			client.job("clad_run", {"sequence": {"steps": [
				{"action": "Poke", "target": closing_target},
				{"action": "Assert", "target": closing_target, "exists": False}]}})
			passed("Real poke of a self-destroying close-button fixture and exists=false assertion")
			show("Ending the session restores the manual camera pose and input",
				purpose="Ends the CLAD session: you get your own camera and keyboard/mouse simulator back.",
				checks=("The session is no longer active", "The camera is back where it was before the tests"))
			assert client.call("clad_end_session")["active"] is False
			owns_session = False
			time.sleep(0.2)
			restored = client.call("clad_status")["observedCamera"]["position"]
			assert all(abs(restored[axis] - status["observedCamera"]["position"][axis]) < 0.001 for axis in ("x", "y", "z")), restored
			passed("Manual camera pose and input restored after session cleanup")
			show("Concurrent jobs are rejected; cancel, failed assertions and timeouts release devices", None, True,
				purpose="Deliberately misuses CLAD: a second job while one runs, a cancel, an impossible assertion and a timeout.",
				checks=("A second job is refused while one runs", "Cancel stops the job and hides the hands",
					"The impossible assertion (999 clicks) fails and ends the session",
					"A job over its 1 s time limit fails with a timeout and ends the session"))
			client.call("clad_start_session")
			owns_session = True
			client.call("clad_run", {"sequence": {"repeat": 100, "steps": [{"action": "Wait", "frames": 600}]}})
			rejected = client.request("tools/call", {"name": client.tool("clad_perform"), "arguments": {"step": {"action": "Wait"}}})
			assert rejected.get("isError"), "Concurrent job was accepted"
			cancelled = client.call("clad_cancel")
			assert cancelled["active"] and cancelled["job"]["State"] == "cancelled", cancelled
			assert all(not hand["tracked"] for hand in cancelled["hands"]), cancelled
			failed = client.job("clad_perform", {"step": {"action": "Assert", "target": "ToggleButton", "clicks": 999}}, "failed")
			assert "assertion failed" in failed["Error"].lower(), failed
			assert client.call("clad_status")["active"] is False
			owns_session = False
			client.call("clad_start_session")
			owns_session = True
			timed_out = client.job("clad_run", {"sequence": {"timeoutSeconds": 1, "repeat": 100,
				"steps": [{"action": "Wait", "frames": 600}]}}, "failed")
			assert "timeout" in timed_out["Error"].lower(), timed_out
			assert client.call("clad_status")["active"] is False
			owns_session = False
			passed("Concurrent jobs rejected; cancellation keeps the session with released hands; assertion failure and timeout release all devices")
			stage.finish(f"All {len(report['checks']) - 1} live tests passed")
		RESULTS.mkdir(parents=True, exist_ok=True)
		(RESULTS / "mcp-smoke.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
		if not live:
			print(json.dumps(report, indent=2))
	except Exception as error:
		if stage:
			stage.failed(error)
			stage.finish(f"Stopped: '{stage.name}' failed")
		raise
	finally:
		try:
			if owns_session:
				client.call("clad_end_session")
		finally:
			client.close()
			if stage:
				stage.close()


if __name__ == "__main__":
	if "--smoke" in sys.argv or "--live" in sys.argv:
		smoke("--live" in sys.argv)
	else:
		unittest.main()
