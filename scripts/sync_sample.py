#!/usr/bin/env python3
"""Copies the Interaction Demos sample from the development project into the package's Samples~ folder.

The sample is developed where Unity imports it (Assets/Samples/MRTKCLAD/<version>/Interaction Demos) so it can be
opened, run and tested in this project. Package Manager ships samples from Samples~, which Unity does not import.
Run this after changing the sample and before committing a release. The target folder is replaced, .meta files
included, so GUIDs stay stable for people who import the sample.

	python scripts/sync_sample.py
"""
from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "Packages" / "com.localjoost.mrtkclad"


def main() -> int:
	argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter).parse_args()
	version = json.loads((PACKAGE / "package.json").read_text(encoding="utf-8"))["version"]
	source = ROOT / "Assets" / "Samples" / "MRTKCLAD" / version / "Interaction Demos"
	target = PACKAGE / "Samples~" / "InteractionDemos"
	if not source.is_dir():
		print(f"error: Sample not found at {source}. Move it to the folder of package version {version} first.", file=sys.stderr)
		return 1
	if target.exists():
		shutil.rmtree(target)
	shutil.copytree(source, target, ignore=shutil.ignore_patterns(".DS_Store"))
	count = sum(1 for path in target.rglob("*") if path.is_file())
	print(f"Copied {count} files to {target}")
	return 0


if __name__ == "__main__":
	sys.exit(main())
