"""Presentation for live suites: one test card per test, visual focus on the props it uses, and an optional watch pace.

Each test gets a card in a panel on the left of the Game view (CladTestStage); the scene renders right of it, so the card
never covers what is tested. The card shows the test's title, why it exists and a timeline of its steps: done, running
now (>>), next, and PASS/FAIL with the measured value for every step that checks something, then the verdict. Steps
come from the CLAD jobs the test runs (their "description", else a generated sentence), followed by the plain-language
checks the suite verifies itself. An outline marks the object the current step acts on. Checks are also printed.

Cards and focus are always on. Pass --watch to slow the run down for a human: the Editor frame rate is capped
(--fps, default 20) and every test pauses before and after (--pause seconds, default 1.5). Pacing only stretches
wall-clock time; every step still gets the same frames of real MRTK input.
"""
from __future__ import annotations

import argparse
import json
import sys
import time
from typing import Iterable

from mrtkclad_client import UnityCommands

STAGE = "LocalJoost.MRTKCLAD.Tests.CladTestStage"


def _text(value: str) -> str:
	# A JSON string literal is also a valid C# string literal.
	return json.dumps(value)


def _texts(values: Iterable[str] | None) -> str:
	return "null" if values is None else "new string[] { " + ", ".join(_text(v) for v in values) + " }"


def watch_options(argv: list[str] | None = None) -> argparse.Namespace:
	parser = argparse.ArgumentParser(add_help=False)
	parser.add_argument("--watch", action="store_true")
	parser.add_argument("--fps", type=int, default=20)
	parser.add_argument("--pause", type=float, default=1.5)
	options, _ = parser.parse_known_args(sys.argv[1:] if argv is None else argv)
	if options.fps < 1 or options.pause < 0:
		parser.error("--fps must be at least 1 and --pause cannot be negative")
	return options


class Stage:
	def __init__(self, commands: UnityCommands, title: str, argv: list[str] | None = None,
				 unit: str = "Test", total: int | None = None) -> None:
		"""unit and total label each card ("Scenario 3 of 8"); without total it is just "Test 3"."""
		options = watch_options(argv)
		self.commands = commands
		self.title = title
		self.unit = unit
		self.total = total
		self.watch = options.watch
		self.fps = options.fps
		self.pause = options.pause
		self.step = 0
		self.name = ""
		self.focus: tuple[str, ...] | None = None
		self.open = False
		self.results: list[tuple[str, bool]] = []

	def _eval(self, code: str):
		return self.commands.evaluate(code)

	def start(self) -> None:
		if self.watch:
			self._eval(f"return {STAGE}.Pace({self.fps});")
			print(f"Watch mode: {self.fps} fps, {self.pause:g} s pause per step", flush=True)

	def show(self, name: str, focus: Iterable[str] | None = None, expected_failure: bool = False,
			 purpose: str = "", checks: Iterable[str] = ()) -> None:
		"""Starts the card of the next test and hides the props it does not use: None shows every prop, () hides them all.
		purpose says in one sentence what the test proves; checks are the plain-language expectations the suite verifies
		itself after its jobs (job checks appear automatically). expected_failure marks a deliberate negative test, so its
		FAIL line and console errors are recognisable as intended."""
		self.step += 1
		self.name = name
		self.open = True
		self.focus = None if focus is None else tuple(f for f in focus if f)
		label = f"{self.unit} {self.step}" + (f" of {self.total}" if self.total else "")
		print(f"\n[{label}] {name}" + (" (negative test: provokes a failure on purpose)" if expected_failure else ""), flush=True)
		if purpose:
			print(f"    {purpose}", flush=True)
		self._eval(f"return {STAGE}.Begin({_text(self.title)}, {_text(label)}, {_text(name)}, {_text(purpose)}, "
				   f"{_texts(checks)}, {_texts(self.focus)}, {'true' if expected_failure else 'false'});")
		if self.watch:
			time.sleep(self.pause)

	def confirm(self, index: int, measured: str = "") -> None:
		"""Marks the card's own check number index (0-based, as passed to show) verified, with what was measured."""
		self._eval(f"{STAGE}.Confirm({int(index)}, {_text(measured)}); return true;")

	def passed(self) -> list[str]:
		"""Marks the current test passed and returns its checks as printed ("PASS  <check>  (measured: ...)")."""
		lines = self._finish(True, "")
		for line in lines:
			print(f"    {line}", flush=True)
		print("    PASSED", flush=True)
		self.results.append((self.name, True))
		if self.watch:
			time.sleep(self.pause)
		return lines

	def failed(self, error: object) -> None:
		"""Shows the failure on the open card; never raises, so the suite's own error stays the one reported."""
		if not self.open:
			return
		try:
			lines = self._finish(False, str(error))
		except Exception as stage_error:
			print(f"Stage could not show the failure: {stage_error}", file=sys.stderr, flush=True)
			lines = []
		for line in lines:
			print(f"    {line}", flush=True)
		print("    FAILED", flush=True)
		self.results.append((self.name, False))
		if self.watch:
			time.sleep(self.pause * 2)

	def finish(self, message: str) -> None:
		"""Replaces the card with an overview of every test of the suite."""
		titles = [name for name, _ in self.results]
		passed = "new bool[] { " + ", ".join("true" if ok else "false" for _, ok in self.results) + " }"
		try:
			self._eval(f"{STAGE}.Summary({_text(self.title)}, {_text(message)}, {_texts(titles)}, {passed}); return true;")
		except Exception as error:  # The summary is presentation only.
			print(f"Stage summary failed: {error}", file=sys.stderr, flush=True)
			return
		if self.watch:
			time.sleep(max(3.0, self.pause * 2))

	def close(self) -> None:
		try:
			self._eval(f"{STAGE}.Clear(); return true;")
		except Exception as error:  # Cleanup must not hide the suite's own result.
			print(f"Stage cleanup failed: {error}", file=sys.stderr, flush=True)

	def _finish(self, passed: bool, error: str) -> list[str]:
		self.open = False
		return list(self._eval(f"return {STAGE}.Finish({'true' if passed else 'false'}, {_text(error)});") or [])
