"""Optional Python client for Unity's native MCP server; this module is not a server."""
from __future__ import annotations

import json
import os
import queue
import subprocess
import threading
import time
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[1]


def is_project(folder: Path) -> bool:
	return (folder / "Assets").is_dir() and (folder / "ProjectSettings" / "ProjectVersion.txt").is_file()


def project_root(start: Path, working: Path | None = None, override: str | None = None) -> Path:
	# MRTKCLAD_PROJECT names the project outright: needed when one package folder serves several projects.
	if override:
		project = Path(override).resolve()
		if not is_project(project):
			raise RuntimeError(f"MRTKCLAD_PROJECT is not a Unity project folder: {project}")
		return project
	# Embedded and Git (Library/PackageCache) installs sit inside the project; a file: package elsewhere is
	# run from the project folder instead.
	for origin in (start, working or Path.cwd()):
		for candidate in (origin, *origin.parents):
			if is_project(candidate):
				return candidate
	raise RuntimeError(f"No Unity project found above {start} or the working directory")


PROJECT = project_root(ROOT, override=os.environ.get("MRTKCLAD_PROJECT"))
# Reports go where MRTKCLAD's own job reports go; the package folder is read-only when installed from Git or a registry.
RESULTS = PROJECT / "Library" / "MRTKCLAD" / "Results"
# Unity CLI 1.0 names MCP tools <group>_<command> (capture_game_view, clad_clad_status); older CLIs used the bare command name.
TOOLS = ("clad_*,game_view,scene_view,start,stop,pause,get_hierarchy,list_open,"
	"capture_game_view,capture_scene_view,editor_playmode_start,editor_playmode_stop,editor_playmode_pause,"
	"scene_get_hierarchy,scene_list_open")
# com.unity.pipeline 1.0 renamed built-in parameters to kebab-case; save_path became output-path.
RENAMED = {"save_path": "output-path"}


class UnityCommands:
	"""Use the native Unity CLI for optional demo/test fixture evaluation."""

	def execute(self, command: str, parameters: dict[str, Any]) -> dict[str, Any]:
		return {"success": True, "result": self._run(command, parameters)[0]}

	def evaluate(self, code: str) -> Any:
		"""Run C# through `script eval` and return the value of its return statement."""
		value, legacy = self._run("script eval", {"code": code})
		if not legacy:
			return value
		# com.unity.pipeline 0.9 also wraps the eval value itself in {success, result}.
		if value.get("success") is not True:
			raise RuntimeError(f"Unity eval failed: {value}")
		return value["result"]

	def _run(self, command: str, parameters: dict[str, Any]) -> tuple[Any, bool]:
		# --json prints arrays as one value per line under com.unity.pipeline 1.0; --result-only prints one JSON value.
		args = ["unity", "command", *command.split(), "--project-path", str(PROJECT), "--result-only"]
		for name, value in parameters.items():
			args.extend(["--" + name, value if isinstance(value, str) else json.dumps(value, allow_nan=False)])
		response = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", timeout=90)
		if response.returncode:
			raise RuntimeError(f"Unity command failed ({response.returncode}): {response.stdout}\n{response.stderr}")
		output = json.loads(response.stdout)
		# com.unity.pipeline 0.9 wraps results in a {success, command, data} envelope; 1.0 prints the bare result, and the envelope only on failure.
		if not (isinstance(output, dict) and {"success", "command", "data"} <= output.keys()):
			return output, False
		if output.get("success") is not True:
			raise RuntimeError(f"Unity command failed: {output}")
		return output["data"]["result"], True


class Client:
	def __init__(self) -> None:
		self.process = subprocess.Popen(["unity", "mcp", "--project-path", str(PROJECT), "--tools", TOOLS],
			cwd=PROJECT, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
		self.messages: queue.Queue[str] = queue.Queue()
		self.counter = 0
		self.initialized = False
		self.tools: set[str] = set()
		self.parameters: dict[str, set[str]] = {}
		self.reader = threading.Thread(target=self._read, daemon=True)
		self.reader.start()

	def _read(self) -> None:
		for line in self.process.stdout:
			self.messages.put(line)
		self.messages.put("")

	def request(self, method: str, parameters: dict[str, Any], timeout: float = 75) -> dict[str, Any]:
		self.counter += 1
		request_id = self.counter
		self.process.stdin.write(json.dumps({"jsonrpc": "2.0", "id": request_id, "method": method,
			"params": parameters}, allow_nan=False) + "\n")
		self.process.stdin.flush()
		deadline = time.monotonic() + timeout
		while True:
			try:
				line = self.messages.get(timeout=max(0, deadline - time.monotonic()))
			except queue.Empty as error:
				raise TimeoutError(f"Unity MCP {method} timed out; mutation outcome may be unknown. Do not blindly resubmit.") from error
			if not line:
				raise RuntimeError("Unity MCP server closed its output stream.")
			response = json.loads(line)
			if "id" not in response:
				if "method" not in response:
					raise RuntimeError(f"Invalid Unity MCP message: {response}")
				continue
			if response.get("id") != request_id or "error" in response:
				raise RuntimeError(f"Unity MCP request failed: {response}")
			if method == "initialize":
				self.process.stdin.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"}) + "\n")
				self.process.stdin.flush()
				self.initialized = True
			return response["result"]

	def initialize(self) -> None:
		if not self.initialized:
			self.request("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
				"clientInfo": {"name": "MRTKCLAD-Client", "version": "1.0"}})
			listed = self.request("tools/list", {})["tools"]
			self.tools = {tool["name"] for tool in listed}
			self.parameters = {tool["name"]: set(tool.get("inputSchema", {}).get("properties", {})) for tool in listed}

	def tool(self, name: str) -> str:
		"""Map a documented tool name (clad_status, game_view) to the name this CLI exposes."""
		self.initialize()
		if name in self.tools:
			return name
		matches = [tool for tool in self.tools if tool.endswith("_" + name)]
		return matches[0] if len(matches) == 1 else name

	def arguments(self, name: str, arguments: dict[str, Any] | None) -> dict[str, Any]:
		"""Rename documented argument names (save_path, include_inline_image) to the spelling this tool's schema declares."""
		tool = self.tool(name)  # Initializes first; initialize() replaces self.parameters.
		known = self.parameters.get(tool, set())
		result = {}
		for key, value in (arguments or {}).items():
			candidates = (key, RENAMED.get(key, key), key.replace("_", "-"))
			result[next((c for c in candidates if c in known), key)] = value
		return result

	@staticmethod
	def tool_value(result: dict[str, Any], allow_text: bool = False) -> Any:
		if result.get("isError"):
			raise AssertionError(result)
		if "structuredContent" in result:
			return result["structuredContent"]
		texts = [item["text"] for item in result["content"] if item["type"] == "text"]
		if len(texts) != 1:
			raise RuntimeError(f"Expected one text result from Unity MCP: {result}")
		try:
			return json.loads(texts[0])
		except json.JSONDecodeError:
			if allow_text:
				return texts[0]
			raise

	def call(self, name: str, arguments: dict[str, Any] | None = None) -> Any:
		self.initialize()
		return self.tool_value(self.request("tools/call", {"name": self.tool(name), "arguments": self.arguments(name, arguments)}),
			allow_text=not name.startswith("clad_"))

	def job(self, name: str, arguments: dict[str, Any], expected_state: str = "succeeded") -> dict[str, Any]:
		job = self.call(name, arguments)
		job_id = job["Id"]
		duration = job.get("TimeoutSeconds")
		if not isinstance(duration, (int, float)) or not 1 <= duration <= 3600:
			raise RuntimeError(f"Job {job_id} did not return a valid server deadline: {job}")
		deadline = time.monotonic() + duration + 30
		while job["State"] == "running":
			remaining = deadline - time.monotonic()
			if remaining <= 0:
				raise TimeoutError(f"CLAD job {job_id} exceeded its server timeout plus transport grace; inspect clad_job before resubmitting.")
			time.sleep(min(0.1, remaining))
			job = self.tool_value(self.request("tools/call", {"name": self.tool("clad_job"), "arguments": {"id": job_id}},
				timeout=min(75, remaining)))
		if job["State"] != expected_state:
			raise AssertionError(job)
		return job

	def close(self) -> None:
		self.process.stdin.close()
		try:
			self.process.wait(timeout=5)
		except subprocess.TimeoutExpired:
			self.process.kill()
			self.process.wait(timeout=5)
		self.process.stdout.close()
		self.reader.join(timeout=5)
