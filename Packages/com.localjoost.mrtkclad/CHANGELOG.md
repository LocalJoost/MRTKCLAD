# Changelog

## [1.0.1] - 2026-12-16

All additions are optional; existing sequences behave as before.

- Accepts prerelease MRTK 3.x builds (such as `3.3.0-development` from a fork) in the version gates.
- Hand detection works on MRTK 3.x running on XR Interaction Toolkit 3.
- `Dwell` clicks when the eyes already rest on its target: it looks away first, as MRTK dwells once per gaze hover.
- `Scale`/`Rotate` grab the faces of a turned object instead of its edges, where bounds control handles sit.
- `text~:part` selects by case-insensitive substring, next to exact `text:Label`.
- Text selectors skip clipped text (other pages of a scrolled list) when several objects match.
- Interacting steps on a text label without its own interactable use the single interactable beside it.
- `LookAt` accepts `viewDistance` and `viewHeight` to walk up to a target.
- `MoveCamera` accepts `rotation` for a relative turn.
- `clad_inspect` reports `visible`, filters on `visible`, and matches `component` on base classes and interfaces.
- `clad_inspect`'s `label` filter no longer returns every container above a matching text: only objects showing the text themselves and interactables or controls whose caption contains it.

## [1.0.0] - 2026-12-05

First package release.

- Editor-only MRTK3 interaction driver exposed as Unity Pipeline commands (`clad_*`): simulated articulated hands (poke, pinch, grab, drag, two-hand scale/rotate, hand shapes), eye gaze and dwell, head/camera movement, voice keywords, waits, assertions, screenshots and replayable JSON sequences.
- Works through Unity's native MCP server (`unity mcp`) and the `unity` CLI; requires `com.unity.pipeline` 1.0.1 or later.
- Supports both MRTK3 lines with one package: the stable 3.x line (input and uxcore 3.3.0, spatialmanipulation 3.4.0 or later, on XR Interaction Toolkit 2) and the 4.0 pre-releases (4.0.0-pre.2 or later, on XR Interaction Toolkit 3).
- MRTK3 is an optional dependency: without a supported version only a setup assembly compiles and logs which packages are missing.
- Test scene (`Tests/Scenes/CladTestScene.unity`) on MRTK's standard `MRTK XR Rig` (the MRTK 4 rig; `clad_create_test_scene` builds one with the installed rig), a button regression sequence, EditMode tests and optional Python test clients in `Tools~`.
- **Interaction Demos** sample: buttons, hands, hand menu and hand gestures stations, with described test sequences for poking, grabbing, hand rays, the hand menu on either hand and every hand shape, in a scene for MRTK 4 and one for MRTK 3.x; `Tools~/run_sequences.py` runs sequence files and prints each step.
- `clad_run_file` accepts `Assets/...` paths (for example imported samples) and `Packages/com.localjoost.mrtkclad/...` paths besides `Assets/MRTKCLAD/Sequences`.
- Job reports and screenshots are written to `Library/MRTKCLAD/Results`; your own sequences go in `Assets/MRTKCLAD/Sequences`.
