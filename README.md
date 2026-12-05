# MRTKCLAD

Let a coding agent use your MRTK3 app the way a person does. MRTKCLAD is an Editor-only Unity package that drives simulated hands, eyes, head and voice through the real MRTK3 interaction stack, and checks the result with assertions and screenshots. You (or an agent through MCP) can press buttons, grab and scale objects, say voice commands and replay the steps later as a regression test.

It works with both MRTK3 lines, the stable 3.x and the 4.0 pre-releases, as one package. The [package README](Packages/com.localjoost.mrtkclad/README.md) covers the requirements, the commands and the sequence format.

## Install in your project

Requires Unity 6000.0+, MRTK3 (input, uxcore and spatialmanipulation: the stable 3.x line from input 3.3.0, or 4.0.0-pre.2 or later) and the Unity CLI (`unity`). In **Package Manager > + > Add package from git URL**:

```
https://github.com/LocalJoost/MRTKCLAD.git?path=/Packages/com.localjoost.mrtkclad
```

Then import **Interaction Demos** from the package's **Samples** tab to try it (on MRTK 3.x open its `InteractionDemos-MRTK3` scene). See the [package README](Packages/com.localjoost.mrtkclad/README.md) for the full requirements and for connecting an MCP client.

## About this repository

This is the Unity project the package is developed in. Only `Packages/com.localjoost.mrtkclad` is published; nothing else here reaches your project. The layout and the release steps are in [RELEASING.md](RELEASING.md).
