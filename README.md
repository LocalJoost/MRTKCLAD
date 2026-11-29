# MRTKCLAD

Let a coding agent use your MRTK3 app the way a person does. MRTKCLAD is an Editor-only Unity package that drives simulated hands, eyes, head and voice through the real MRTK3 interaction stack, and checks the result with assertions and screenshots. You (or an agent through MCP) can press buttons, grab and scale objects, say voice commands and replay the steps later as a regression test.

This repository is a Unity 6 (URP) project that hosts the package:

- `Packages/com.localjoost.mrtkclad`: the package, and the only thing that is published. Its [README](Packages/com.localjoost.mrtkclad/README.md) covers installation, the commands and the sequence format.
- `Assets/Samples/MRTKCLAD/<version>/Interaction Demos`: the working copy of the package's sample, where Unity would import it, so it can be opened, run and tested here. `scripts/Sync-Sample.ps1` copies it to the package's `Samples~/InteractionDemos`.
- `Assets/Editor`: development-only tools, such as the builder that regenerates the sample scene from MRTK's prefabs (**LocalJoost > MRTKCLAD Dev**). Not shipped.
- `Assets` otherwise: project setup (MRTK settings, TextMeshPro resources) used to develop and test the package.

## Install in your project

Requires Unity 6000.0+, MRTK3 (input, uxcore, spatialmanipulation 4.0.0-pre.2 or later) and the Unity CLI (`unity`). In **Package Manager > + > Add package from git URL**:

```
https://github.com/LocalJoost/MRTKCLAD.git?path=/Packages/com.localjoost.mrtkclad
```

Then import **Interaction Demos** from the package's **Samples** tab to try it. See the [package README](Packages/com.localjoost.mrtkclad/README.md) for the full requirements and for connecting an MCP client.

## Releasing

Only the package folder is published; the rest of this project never reaches users. Git URL installs use `?path=` and OpenUPM finds a `package.json` in a subfolder by itself, so no separate `upm` branch is needed.

1. Change the sample in `Assets/Samples/MRTKCLAD/<version>/Interaction Demos` and run its sequences (see the sample README).
2. For a new version: update `version` in `package.json` and `CHANGELOG.md`, and rename the sample's version folder to match.
3. Run `scripts/Sync-Sample.ps1` and commit, including `Samples~`.
4. Tag the commit `v<version>` (for example `v1.0.0`) and push the tag. The tag must match `package.json`; Git URL users can pin it with `#v1.0.0`.
5. First release only: submit the repository at [openupm.com/packages/add](https://openupm.com/packages/add/). OpenUPM then builds every new matching tag; users install with `openupm add com.localjoost.mrtkclad` or a scoped registry.
