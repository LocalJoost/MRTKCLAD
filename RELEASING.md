# Developing and releasing MRTKCLAD

This file is for whoever maintains the package. Users only need the [README](README.md) and the [package README](Packages/com.localjoost.mrtkclad/README.md).

## What is in this repository

The repository is a Unity 6 (URP) project with MRTK 4.0 that hosts the package:

- `Packages/com.localjoost.mrtkclad`: the package, and the only thing that is published.
- `Assets/Samples/MRTKCLAD/<version>/Interaction Demos`: the working copy of the package's sample, where Unity would import it, so it can be opened, run and tested here. `scripts/sync_sample.py` copies it to the package's `Samples~/InteractionDemos`.
- `Assets/Editor`: development-only tools, such as the builder that regenerates the sample scene from MRTK's prefabs (**LocalJoost > MRTKCLAD Dev**). Not shipped.
- `Assets` otherwise: project setup (MRTK settings, TextMeshPro resources) used to develop and test the package.
- `MRTKCLAD-MRTK3`: a second Unity project with the stable MRTK 3.x packages, to test the same package on that line. It holds no copy of the code: its manifest points at `Packages/com.localjoost.mrtkclad`, and it imports the sample through Package Manager (that copy is not committed).
- `scripts`: Python 3 scripts (standard library only, Windows and macOS) that need the `unity` CLI on the path: `sync_sample.py`, `enter_play.py` (recompile, open a scene, enter Play mode) and `test_all.py` (every test and demo on both projects). Run them with `python` (`python3` on macOS) from any folder.

## Releasing

Only the package folder is published; the rest of this project never reaches users. Git URL installs use `?path=` and OpenUPM finds a `package.json` in a subfolder by itself, so no separate `upm` branch is needed.

1. Change the sample in `Assets/Samples/MRTKCLAD/<version>/Interaction Demos` and run its sequences (see the sample README). The scene builder writes both scenes: `InteractionDemos.unity` and its MRTK 3.x twin, which differs only in the rig prefab.
2. For a new version: update `version` in `package.json` and `CHANGELOG.md`, and rename the sample's version folder to match.
3. Run `python scripts/sync_sample.py`.
4. Open both projects (this folder and `MRTKCLAD-MRTK3`) in Unity and run `python scripts/test_all.py`: EditMode tests, the three live suites and the six demos, on MRTK 4 and on MRTK 3.x.
5. Commit, including `Samples~`.
6. Tag the commit `v<version>` (for example `v1.0.0`) and push the tag. The tag must match `package.json`; Git URL users can pin it with `#v1.0.0`.
7. First release only: submit the repository at [openupm.com/packages/add](https://openupm.com/packages/add/). OpenUPM then builds every new matching tag; users install with `openupm add com.localjoost.mrtkclad` or a scoped registry.
