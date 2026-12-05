# MRTKCLAD

Let a coding agent use your MRTK3 app the way a person does. MRTKCLAD is an Editor-only Unity package that drives simulated hands, eyes, head and voice through the real MRTK3 interaction stack, and checks the result with assertions and screenshots. You (or an agent through MCP) can press buttons, grab and scale objects, say voice commands and replay the steps later as a regression test.

This repository is a Unity 6 (URP) project with MRTK 4.0 that hosts the package:

- `Packages/com.localjoost.mrtkclad`: the package, and the only thing that is published. Its [README](Packages/com.localjoost.mrtkclad/README.md) covers installation, the commands and the sequence format.
- `Assets/Samples/MRTKCLAD/<version>/Interaction Demos`: the working copy of the package's sample, where Unity would import it, so it can be opened, run and tested here. `scripts/Sync-Sample.ps1` copies it to the package's `Samples~/InteractionDemos`.
- `Assets/Editor`: development-only tools, such as the builder that regenerates the sample scene from MRTK's prefabs (**LocalJoost > MRTKCLAD Dev**). Not shipped.
- `Assets` otherwise: project setup (MRTK settings, TextMeshPro resources) used to develop and test the package.
- `TestProjects/MRTK3`: a second Unity project with the stable MRTK 3.x packages, to test the same package on that line. It holds no copy of the code: its manifest points at `Packages/com.localjoost.mrtkclad`, and it imports the sample through Package Manager (that copy is not committed).
- `scripts`: `Sync-Sample.ps1`, `Enter-Play.ps1` (recompile, open a scene, enter Play mode) and `Test-All.ps1` (every test and demo on both projects).

## Install in your project

Requires Unity 6000.0+, MRTK3 (input, uxcore and spatialmanipulation: the stable 3.x line from input 3.3.0, or 4.0.0-pre.2 or later) and the Unity CLI (`unity`). In **Package Manager > + > Add package from git URL**:

```
https://github.com/LocalJoost/MRTKCLAD.git?path=/Packages/com.localjoost.mrtkclad
```

Then import **Interaction Demos** from the package's **Samples** tab to try it (on MRTK 3.x open its `InteractionDemos-MRTK3` scene). See the [package README](Packages/com.localjoost.mrtkclad/README.md) for the full requirements and for connecting an MCP client.

## Releasing

Only the package folder is published; the rest of this project never reaches users. Git URL installs use `?path=` and OpenUPM finds a `package.json` in a subfolder by itself, so no separate `upm` branch is needed.

1. Change the sample in `Assets/Samples/MRTKCLAD/<version>/Interaction Demos` and run its sequences (see the sample README). The scene builder writes both scenes: `InteractionDemos.unity` and its MRTK 3.x twin, which differs only in the rig prefab.
2. For a new version: update `version` in `package.json` and `CHANGELOG.md`, and rename the sample's version folder to match.
3. Run `scripts/Sync-Sample.ps1`.
4. Open both projects (this folder and `TestProjects/MRTK3`) in Unity and run `scripts/Test-All.ps1`: EditMode tests, the three live suites and the six demos, on MRTK 4 and on MRTK 3.x.
5. Commit, including `Samples~`.
6. Tag the commit `v<version>` (for example `v1.0.0`) and push the tag. The tag must match `package.json`; Git URL users can pin it with `#v1.0.0`.
7. First release only: submit the repository at [openupm.com/packages/add](https://openupm.com/packages/add/). OpenUPM then builds every new matching tag; users install with `openupm add com.localjoost.mrtkclad` or a scoped registry.
