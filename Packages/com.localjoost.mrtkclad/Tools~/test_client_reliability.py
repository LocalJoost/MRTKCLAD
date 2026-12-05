"""Client protocol, relocation and long-job regression tests; no running Editor required."""
from __future__ import annotations

import json
from pathlib import Path
import queue
import tempfile
import unittest
from unittest.mock import Mock, patch

from mrtkclad_client import Client, RESULTS, project_root


class ReliabilityTests(unittest.TestCase):
	def test_native_plain_text_is_supported(self) -> None:
		self.assertEqual(Client.tool_value({"content": [{"type": "text", "text": "Play Mode started"}]}, allow_text=True), "Play Mode started")

	def test_clad_json_is_still_strict(self) -> None:
		with self.assertRaises(json.JSONDecodeError):
			Client.tool_value({"content": [{"type": "text", "text": "not JSON"}]})

	def test_structured_result(self) -> None:
		self.assertEqual(Client.tool_value({"structuredContent": {"active": False}}), {"active": False})

	def test_error_cannot_become_plain_text_success(self) -> None:
		with self.assertRaises(AssertionError):
			Client.tool_value({"isError": True, "content": [{"type": "text", "text": "failed"}]}, allow_text=True)

	def test_nested_project_discovery(self) -> None:
		output = RESULTS
		output.mkdir(parents=True, exist_ok=True)
		with tempfile.TemporaryDirectory(dir=output) as directory:
			project = Path(directory)
			(project / "Assets").mkdir()
			(project / "ProjectSettings").mkdir()
			(project / "ProjectSettings" / "ProjectVersion.txt").write_text("m_EditorVersion: test", encoding="utf-8")
			nested = project / "Assets" / "Anything" / "Else" / "CLAD" / "Tools"
			nested.mkdir(parents=True)
			self.assertEqual(project_root(nested), project)

	def test_package_outside_the_project_uses_the_working_directory(self) -> None:
		output = RESULTS
		output.mkdir(parents=True, exist_ok=True)
		with tempfile.TemporaryDirectory() as package, tempfile.TemporaryDirectory(dir=output) as directory:
			project = Path(directory)
			(project / "Assets").mkdir()
			(project / "ProjectSettings").mkdir()
			(project / "ProjectSettings" / "ProjectVersion.txt").write_text("m_EditorVersion: test", encoding="utf-8")
			self.assertEqual(project_root(Path(package), project / "Assets"), project)

	def test_named_project_wins_over_the_package_location(self) -> None:
		output = RESULTS
		output.mkdir(parents=True, exist_ok=True)
		with tempfile.TemporaryDirectory(dir=output) as directory:
			project = Path(directory) / "Other"
			(project / "Assets").mkdir(parents=True)
			(project / "ProjectSettings").mkdir()
			(project / "ProjectSettings" / "ProjectVersion.txt").write_text("m_EditorVersion: test", encoding="utf-8")
			# RESULTS lies inside the real project, so without the override that project would be found.
			self.assertEqual(project_root(output, override=str(project)), project.resolve())
			with self.assertRaisesRegex(RuntimeError, "MRTKCLAD_PROJECT"):
				project_root(output, override=str(project / "Assets"))

	@patch("mrtkclad_client.time.sleep")
	@patch("mrtkclad_client.time.monotonic", side_effect=[0, 151])
	def test_job_uses_server_deadline_beyond_150_seconds(self, clock: Mock, sleep: Mock) -> None:
		client = Client.__new__(Client)
		client.initialized, client.tools = True, {"clad_job"}
		client.call = Mock(return_value={"Id": "example", "State": "running", "TimeoutSeconds": 180})
		client.request = Mock(return_value={"content": [{"type": "text", "text": '{"Id":"example","State":"succeeded"}'}]})
		self.assertEqual(client.job("clad_run_file", {"path": "test.json"})["State"], "succeeded")
		self.assertEqual(client.request.call_args.kwargs["timeout"], 59)
		client.call.assert_called_once()

	def test_missing_deadline_is_explicit(self) -> None:
		client = Client.__new__(Client)
		client.call = Mock(return_value={"Id": "example", "State": "running"})
		with self.assertRaises(RuntimeError):
			client.job("clad_run", {})

	def test_transport_timeout_never_resubmits(self) -> None:
		client = Client.__new__(Client)
		client.counter = 0
		client.process = Mock()
		client.messages = Mock()
		client.messages.get.side_effect = queue.Empty
		with self.assertRaisesRegex(TimeoutError, "outcome may be unknown"):
			client.request("tools/call", {"name": "clad_perform"}, timeout=.01)
		client.process.stdin.write.assert_called_once()

	def test_arguments_follow_the_schema_spelling(self) -> None:
		client = Client.__new__(Client)
		client.initialized = True
		documented = {"source": "camera", "save_path": "x.png", "include_inline_image": True}
		client.tools = {"capture_game_view"}
		client.parameters = {"capture_game_view": {"source", "output-path", "include-inline-image"}}
		self.assertEqual(client.arguments("game_view", documented),
			{"source": "camera", "output-path": "x.png", "include-inline-image": True})
		client.tools = {"game_view"}
		client.parameters = {"game_view": {"source", "save_path", "include_inline_image"}}
		self.assertEqual(client.arguments("game_view", documented), documented)

	def test_arguments_on_a_fresh_client_use_the_listed_schema(self) -> None:
		client = Client.__new__(Client)
		client.initialized = False
		client.tools = set()
		client.parameters = {}

		def initialize() -> None:
			client.initialized = True
			client.tools = {"capture_game_view"}
			client.parameters = {"capture_game_view": {"output-path"}}
		client.initialize = initialize
		self.assertEqual(client.arguments("game_view", {"save_path": "x.png"}), {"output-path": "x.png"})


if __name__ == "__main__":
	unittest.main()
