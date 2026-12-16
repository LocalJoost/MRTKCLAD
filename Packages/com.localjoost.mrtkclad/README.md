# MRTKCLAD

Let a coding agent use your MRTK3 app the way a person does. MRTKCLAD is an Editor-only Unity package that drives simulated hands, eyes, head and voice through the real MRTK3 interaction stack, and checks the result with assertions and screenshots. You, a CI script or an agent through MCP can press buttons, grab and scale objects, say voice commands, look at things, and replay the same steps later as a regression test.

It is made for MRTK3 projects; it is not a general Unity UI or XR driver. Unity's own MCP server (`unity mcp`) provides the transport and screen captures; MRTKCLAD adds the input, waits, assertions, diagnostics and reports. Input goes in where a device's would: simulated XR devices and articulated hand joints, never fabricated button events or moved transforms, so your scene's own interaction rules decide what happens. A voice step injects a recognition result for an already registered keyword; it does not test the microphone.

## Installation

### Requirements

- **Unity 6000.0** or later. Developed on 6000.0.49f1; verified with URP (this repository) and the built-in render pipeline.
- **MRTK3**, the stable 3.x line or the 4.0 pre-releases, with `org.mixedrealitytoolkit.input`, `.uxcore` and `.spatialmanipulation` (and their dependencies: core, uxcomponents, standardassets, graphicstools), installed with the [Mixed Reality Feature Tool](https://learn.microsoft.com/windows/mixed-reality/develop/unity/welcome-to-mr-feature-tool) or as Git/tarball packages:

  | MRTK3 line | Minimum versions | Verified with | XR Interaction Toolkit |
  | --- | --- | --- | --- |
  | 3.x (stable) | input 3.3.0, uxcore 3.3.0, spatialmanipulation 3.4.0 | core/input/uxcore 3.3.0, spatialmanipulation/uxcomponents 3.4.0 | 2.x (verified with 2.6.5) |
  | 4.0 (pre-release) | input, uxcore and spatialmanipulation 4.0.0-pre.2 | input/spatialmanipulation 4.0.0-pre.2, core/uxcore/uxcomponents 4.0.0-pre.3 | 3.x (verified with 3.0.8) |

  Both lines are verified on Unity 6000.0.49f1 with the same tests and demos. With older versions MRTKCLAD stays inactive, and the only sign is one warning in the Console. See [MRTK 3.x and MRTK 4](#mrtk-3x-and-mrtk-4) for the two things that differ.
- **TextMeshPro Essential Resources** (Unity offers to import them the first time MRTK's UI needs them, or use **Window > TextMeshPro > Import TMP Essential Resources**).
- An **MRTK profile** with the **Synthetic Hands** and **Hands Aggregator** subsystems, and the Windows keyword recognition subsystem for voice steps. MRTK's default profile has all of them: **Project Settings > MRTK3**, assign the default profile for Standalone (MRTK's project validation offers the same fix).
- The **Unity CLI** (`unity`, 1.0.0 or later) on PATH. `com.unity.pipeline` 1.0.1 or later is installed automatically as a dependency of this package.
- Python 3.10+ is optional, only for the included test and demo clients (standard library only).

MRTK is deliberately **not** a package dependency: MRTK3 is not published on a registry that `package.json` can depend on. Without MRTK3 the package compiles only a small setup assembly, which logs a warning naming the missing packages; the CLAD commands appear as soon as MRTK3 is installed. Nothing of MRTKCLAD is included in a Player build.

### Add the package

In **Window > Package Manager > + > Add package from git URL**:

```
https://github.com/LocalJoost/MRTKCLAD.git?path=/Packages/com.localjoost.mrtkclad
```

Append `#v1.0.1` (a tag) to pin a version. Or add it to `Packages/manifest.json`:

```json
"com.localjoost.mrtkclad": "https://github.com/LocalJoost/MRTKCLAD.git?path=/Packages/com.localjoost.mrtkclad#v1.0.1"
```

For local development use `"file:<path to>/com.localjoost.mrtkclad"`. To run the package's own tests and the live test suites (their fixtures live in the test assembly), also add `"testables": ["com.localjoost.mrtkclad"]` to the manifest.

### MRTK 3.x and MRTK 4

The same package, commands and sequence files work on both lines. Two things differ:

- **The rig.** MRTK 4 gave `MRTK XR Rig` a new prefab, so a scene saved with one line's rig shows a missing prefab on the other. The package's `Tests/Scenes/CladTestScene.unity` and the sample's `InteractionDemos.unity` hold the MRTK 4 rig. On MRTK 3.x, create the test scene with `clad_create_test_scene` (it uses the rig that is installed) and open the sample's `InteractionDemos-MRTK3.unity`.
- **XR Interaction Toolkit.** MRTK 3.x builds on XRI 2 and MRTK 4 on XRI 3. MRTKCLAD picks the matching code at compile time (`CladCompat.cs`); there is nothing to configure.

### Where things live

- **Read-only, in the package:** the C# (`LocalJoost.MRTKCLAD.Editor`, menu **LocalJoost > MRTKCLAD**), the test assets in `Tests` (`Tests/Scenes/CladTestScene.unity`, a toggle and a rotated button on MRTK's standard `MRTK XR Rig`, and `Tests/Sequences/button-regression.json`), the **Interaction Demos** sample in `Samples~` and the clients in `Tools~` (both hidden from Unity's asset database until imported). For Git and OpenUPM installs the package is in `Library/PackageCache/com.localjoost.mrtkclad@<hash>`; Package Manager's **Show in Explorer** opens it.
- **Yours, in the project:** put your own sequences in `Assets/MRTKCLAD/Sequences`. `clad_create_test_scene` (or **LocalJoost > MRTKCLAD > Create Test Scene**) writes an editable copy of the test scene to `Assets/MRTKCLAD/Scenes`. Imported samples go to `Assets/Samples/MRTKCLAD/<version>/`.
- **Generated:** job reports, screenshots and test results go to `Library/MRTKCLAD/Results`, outside Assets and source control.

### Connect an agent

Configure your MCP client with `Tools~/mcp.example.json`. For project-local clients, set the working directory to the Unity project. For clients without a project working directory, add `--project-path` and the project's absolute path to `args`. The Python clients in `Tools~` find the project by walking up from their own location (embedded, Git, OpenUPM and tarball installs), or else from the current folder (a `file:` package outside the project: start them from the project folder). When one package folder serves several projects, set the environment variable `MRTKCLAD_PROJECT` to the project folder; it takes precedence. The client must launch the process with stdio connected, not as a detached server.

The connection is **agent -> Unity's native MCP server (`unity mcp`) -> Pipeline -> MRTKCLAD C#**. MRTKCLAD registers unique `clad_*` command names so they don't collide with Unity's `run`, `status` or `cancel` tools; the example MCP server id is `mrtkclad`.

The example limits native MCP discovery to the CLAD commands, game/scene view capture, Play Mode start/stop/pause, the scene hierarchy and the open scenes. Unity CLI 1.0 names MCP tools `<group>_<command>`: `clad_clad_run`, `capture_game_view`, `editor_playmode_start`, `scene_get_hierarchy`. Older CLIs used the bare command name (`clad_run`, `game_view`, `start`, `get_hierarchy`). The filter lists both; `clad_*` matches both CLAD forms. This document uses the bare names; with CLI 1.0, prefix them as above. If a future CLI changes tool naming again, inspect its catalog (`tools/list`) and adjust the filter. The optional Python client maps the bare names to whichever form the server lists, and never automatically retries a submitted mutation; failures are explicit.

From a shell, the same commands are `unity command clad clad_status --project-path <project>` (flags, kebab-case for Pipeline's own commands: `editor.playmode start`, `test run --filter-type assembly`).

### Unity CLI and com.unity.pipeline versions

The `unity` CLI is installed once per machine; `com.unity.pipeline` is resolved per project. This package requires Pipeline **1.0.1** or later. Note that a project listing an older Pipeline directly in its own `Packages/manifest.json` overrides that requirement; `clad_doctor` reports the version actually installed.

- Pipeline 1.0 renamed built-in parameters to kebab-case (`save_path` became `output-path`, `include_inline_image` became `include-inline-image`) and removed the `ScreenshotCommand` API. CLAD renders the game camera itself for its Screenshot step and failure evidence (doctor reports which path is used). Agents calling `game_view` directly must use the names in the tool's schema; the Python client renames documented names automatically.
- With `--json`, CLI 1.0 prints array results as one JSON value per line; the Python client uses `--result-only`, which prints exactly one JSON value. It also understands the `{success, command, data}` envelope of Pipeline 0.9.
- `unity self-update --target <version>` pins a CLI version and `unity self-update --rollback` restores the previous one.

The optional client accepts native lifecycle plain-text replies and structured MCP content, while CLAD tool results must remain valid JSON. Job polling uses the returned server TimeoutSeconds plus transport grace, not a fixed limit. Transport errors explicitly warn that a submitted mutation may already have executed; never blindly resubmit it.

## Interactive workflow

1. Open a scene containing one MRTK XR rig (MRTK's standard `MRTK XR Rig` prefab), configured with the running **Synthetic Hands** and **Hands Aggregator** subsystems. Disable physical-headset rendering; CLAD refuses a running XR display. Input System events must use Dynamic Update.
2. Enter unpaused Play Mode (`start` over native MCP, or Unity's Play button). Wait for the editor to finish loading; entering Play Mode recompiles/reloads assemblies. `clad_status` reports `playing` and `paused`.
3. Call `clad_doctor` first for read-only configuration/API checks and installed package versions, then `clad_start_session` when ready. Doctor also works in Edit Mode, where running-subsystem checks are marked pending. It never creates devices, starts providers, modifies profiles or changes project settings. Starting a session disables enabled MRTK keyboard/mouse simulators, creates exclusive simulated devices and enables background player updates.
4. Use `clad_inspect` to discover targets by path/name, exact `text:Visible Label`, substring `text~:part`, or paginated `label` (case-insensitive substring of text an object shows itself, or of an interactable's or control's caption; containers do not match on the texts below them), `component` (short/full name of the component type, one of its base classes or interfaces), `capability` and `visible` filters. Capability tags are interactable, poke, grab, drag, slider, scroll, speech and dwell; they describe configured components, not guaranteed reachability. Text selectors match case-insensitively (`text:` the whole text, `text~:` a part) and resolve to the owning interactable/control. When several objects match, text clipped away by a `RectMask2D` or `Mask` (such as another page of a scrolled list) is left out; remaining duplicates are rejected. An interacting step (`Poke`, `Grab`, `Drag`, `Scale`, `Rotate`, `Dwell`, `SetSlider`) on a text selector whose label has no interactable of its own uses the single interactable beside it: the nearest ancestor of the label that contains exactly one, as with a card whose caption sits next to its button. Results include `visible` (active and not clipped), labels, collider bounds/contact, viewport centre, control values and manipulation host/configuration. `centerInView` is not an occlusion guarantee; `geometry.lineOfSight` reports whether a physics ray from the camera reaches the target, and otherwise names the first blocking collider. Use `#instanceId` when labels/names are ambiguous; IDs last only for the current scene/Play session. Targets resolve in this order: `text:Label` or `text~:part`, `#instanceId`, exact hierarchy path, exact unique name, then a unique path suffix (`Panel/Button` matches `.../Panel/Button`). Ambiguous names or suffixes fail and list the candidates. Resolved targets are cached per session until the object is destroyed.
5. Call `clad_perform` with one `step`, `clad_run` with a `sequence`, or `clad_run_file` with a `path`: one starting with `Assets/` is relative to the project (for example an imported sample's `Sequences` folder), one starting with `Packages/com.localjoost.mrtkclad/` points into the installed package, and anything else is relative to `Assets/MRTKCLAD/Sequences`. Other `Packages/` paths, absolute paths, paths that escape their root folder and paths through symlinks/junctions are rejected. Each accepts `wait` (seconds, 0-55): when set, the call blocks until the job finishes or the wait expires and returns the job, so short interactions need no polling.
6. **Unless the returned job is already terminal, poll `clad_job` using the returned `Id`. Only `State: "succeeded"` means the interaction passed.** Submission success does not mean the job passed. `failed` and `cancelled` carry an explicit `Error`; failed jobs also retain exception details. The latest job is held in memory; completed/cancelled/failed reports remain queryable by id after later jobs and assembly reloads. Running jobs are cancelled on reload, never resumed.
7. Use `game_view` (or a `Screenshot` step) to see the result. Call `clad_end_session` when finished. `clad_cancel` stops the current job and opens and hides both hands so nothing stays grabbed, but keeps the session, camera and gaze. By default a failed job ends the session; a sequence with `onFailure: "Release"` (or `clad_perform` with `onFailure: "Release"`) only releases the hands, so an agent can inspect and continue. Stopping Play Mode, assembly reload and editor shutdown release CLAD's devices. Manual simulator enabled state, camera pose, hand-shape configuration and background execution are restored. An input/device failure is also logged to Unity's console.

One job executes at a time. Every terminal job writes replayable input, timing, completed steps and the current step/repetition index to `Library/MRTKCLAD/Results/<id>.json`; the newest 200 jobs are kept and older reports and screenshots are pruned. Enum values (actions, hands, shapes, anchors, states) are written as names. Failed jobs also capture expected/actual mismatches, bounded job-time logs, target state and requested/observed input **before cleanup**, plus a camera PNG. Capture/report errors are explicit in Evidence/ReportError and Unity's console; they never replace the original failure. Camera captures exclude Screen Space - Overlay UI; request native `game_view` screen captures separately when needed. These generated artifacts stay outside Assets and source control. Reports may contain application logs/state; review before sharing, and remove old specific job artifacts when no longer needed.

`clad_status` distinguishes requested poses (`camera`, `hands[].position`) from actual state (`observedCamera`, `hands[].observedIndexTip`, `hands[].observedPalm`, and `gaze`). Joint and eye measurements are sampled during Dynamic input updates, not from Unity's separate Editor input buffers; `observedFrame` identifies that sample. Missing joint tracking is reported as null, not as a fabricated pose. `eyes` reports whether the eye device follows the head (`followHead`) or holds an explicit direction (`fixed`), and whether it is tracked.

## Actions

Positions are world-space metres, rotations are world-space Euler degrees, and the default hand is `Right`. `MoveCamera` is the exception: its `position` is a delta in the camera's starting reference frame and its `rotation` a relative turn. Animations use `frames` (default 12); actions settle for `settleFrames` additional player frames (default 3, minimum 2).

Each action accepts only the fields it uses. A field another action needs (for example `amount` on `Poke`) is rejected before anything runs, with the list of allowed fields, so typos and misplaced arguments never pass silently.

Every action also accepts `description`: a plain-language note on what the step does or checks ("Button is released and clicked exactly once"). It never changes behaviour; reports and the live test card show it instead of a generated sentence.

| Action | Use |
| --- | --- |
| `Hand` | Show/move/rotate a hand with `position` and/or `rotation`, `shape`, `anchor` and `tracked`. Omitted fields keep their current values, including shape, pinch amount and anchor. Pinch/grab shapes accept optional `amount` (0-1). |
| `Hands` | Animate `left` and `right` hand inputs in the same player frames. Each input has position, rotation, shape, anchor, tracked and optional amount. Use this for coordinated two-hand manipulation. |
| `HideHand` | Stop tracking that hand and release selection. |
| `AimHand` | Aim the hand's far ray at `target`, using the device anchor. |
| `Poke` | Approach an active `PressableButton` along its local forward axis, cross its push planes, then retract. Uses index-tip anchoring, respects rotation/scale and requires **exactly one real OnClicked event**. |
| `Pinch` | Pinch then release the current hand over the requested frame count, with a settle period while held. |
| `PinchAmount` | Animate to a specific pinch `amount` (0-1) and hold it. Keeps the current hand position, orientation and anchor. |
| `Release` | Open the hand and interpolate pinch/grip amount to zero, without hiding tracking or moving its anchor. |
| `Grab` | Move an open, grab-anchored hand to the target (or an explicit contact `position`), pinch, and verify near-grab selection by that hand. Leaves it held. |
| `Drag` | Grab a target, translate/optionally rotate it through hand input, then release. `position` is the desired object world position; `rotation` is its desired world orientation. Checks the final pose against tolerance; blocked constraints are failures, never bypassed. |
| `Scale` | Grab an ObjectManipulator with both hands on either side (as seen from the head), move the hands apart or together by `factor` (0.1-10), release, and verify the scale changed by that factor while rotation stayed put. |
| `Rotate` | Same two-hand grab, turn both hands about world up by `degrees` (-180 to 180), release, and verify the yaw changed by that amount while scale stayed put. |
| `SetSlider` | Near-grab an MRTK Slider handle, move it along the track to `sliderValue` (in the slider's own range), correcting small residuals while held, release, and verify the value within tolerance. |
| `Scroll` | Far-ray pinch on an MRTK Scrollable, move the ray until the ScrollRect reaches `scrollPosition` (normalized x/y, z=0; axes that do not scroll are ignored), release while still, and verify. Crosses MRTK's dead zone and cancel distance first so list items are not clicked. |
| `Speech` | Simulate recognition of an already registered `keyword` through the running MRTK keyword subsystem. Retains SpeechInteractor focus and selection rules; does not test audio/microphone recognition. |
| `Dwell` | Follow a target with eye gaze for `seconds` (default 3), requiring exactly one real MRTK dwell click. Requires configured gaze-dwell behavior and a dwell manager; no forced selection. |
| `Camera` | Move/rotate the simulated HMD to an absolute world pose. |
| `MoveCamera` | Translate the simulated HMD relative to its starting orientation (`position`) and/or turn it (`rotation`: `y` yaws about world up, positive to the right; `x` pitches, positive looks down; `z` rolls). |
| `LookAt` | Turn the HMD toward `target`, from its current position, an explicit `position`, or `viewDistance` metres in front of the target (0.05-10, approached horizontally from the current head position) raised by optional `viewHeight` (-5 to 5). |
| `Gaze` | Aim the eye device at `target` or a world point in `position`; `tracked:false` disables eye tracking; `followHead:true` returns the eyes to following the head. After explicit gaze, its world direction is held until the next gaze action; its origin continues to follow the head. |
| `Screenshot` | Save a Pipeline camera capture to `Library/MRTKCLAD/Results` and add its path as `screenshot` to this step's result entry. Takes no other fields. |
| `Wait` | Wait for `frames` player frames, or explicit `seconds` of player time (0.01-60). Time-based waits honor Time.timeScale and remain subject to the job wall-clock timeout. |
| `WaitUntil` | Poll the same expectations as Assert until all hold, with a wall-clock timeoutSeconds (default 10, range 0.01-300). Optional stableSeconds (0-10, no longer than timeout) requires continuous stability. Missing targets are a condition mismatch; ambiguity/unsupported components fail immediately. |
| `Assert` | Immediately check exists, active, toggled, selected, hovered, gazeHovered, clicks, selectionCount, selectionProgress, sliderValue, scrollPosition (ScrollRect normalized x/y, z=0), world position/rotation and local scale. Position/scale/progress/control values use tolerance (default 0.005); rotation uses angleTolerance in degrees (default 1). |

Shapes include `Open`, `Flat`, `Poke`, `Pinch`, `PinchSteadyWrist`, `Grab`, `ThumbsUp`, `Victory`, `OpenSteadyGrabPoint`, `TeleportStart` and `TeleportEnd`. `None` is deliberately rejected. Use `anchor: "IndexFinger"` for pokes, `Device` for far rays, and `Grab` for manipulation. Hold a pinch/grab with a `Hand` action using that shape; move the same hand while retaining the shape, then release with `Open`. The target scene's normal interaction modes, constraints, colliders and event wiring still decide what happens.

For far selection, keep the palm comfortably within the configured Hands Aggregator hand-raise field of view, facing away from the head, and aim the hand ray or eye gaze at the target. A pinch outside MRTK's readiness region is deliberately not forced into a selection. The live test in `Tools~/test_mcp.py` uses a device pose of `(0.08, -0.03, 0.3)` with a head at the origin.

Click counters start at session creation for existing interactables. Newly spawned interactables are observed when first inspected or targeted, so inspect them **before** interacting if you need their complete click history. Counts accumulate across sequence repetitions. Assert is evaluated immediately at its ordered step; use explicit WaitUntil for asynchronous UI/state changes. Wait(seconds) uses player time; WaitUntil uses wall-clock deadlines/stability while evaluating on player frames. Pausing/compiling ends the job; timeScale=0 does not suspend its wall-clock deadline.

### Mixed Reality helpers

`clad_inspect` reports local scale, selection count/progress, specific gaze hover, configured speech keyword/focus requirements, and gaze-dwell configuration. `clad_status` reports requested hand `amount` and the running speech subsystem's registered keywords. A registered keyword can have application listeners beyond buttons; `Speech` injects a recognition result at that boundary, not a button event. A missing subsystem or unknown/ambiguous keyword fails explicitly. Speech selection releases on MRTK's timer: wait in seconds before asserting its completed click, rather than assuming a fixed frame count means a fixed duration.

`Grab` is a near-interaction helper for a StatefulInteractable (including ObjectManipulator). Its default contact is derived from an enabled interaction collider, not the pivot: the surface point facing the head, 1.5 cm outside the collider, so the hand pinches the object instead of sinking into it (MRTK's grab interactor detects within 5 cm). `Scale`/`Rotate` place each hand the same way just outside the side it approaches, and `clad_inspect` reports this point as `geometry.grabContact`. Explicit position selects a custom contact; nonconvex mesh contacts require an explicit position. An already grabbing hand is rejected rather than silently dropping its object.

`Drag.position/rotation` describe the ObjectManipulator HostTransform's desired world pose (or the interactable's own transform when no manipulator exists). Omitted rotation preserves the pre-grab host orientation. The hand-to-host offset is retained for off-centre contacts. Configured smoothing converges while held, using timeoutSeconds and optional stableSeconds; constraints, physics and selection rules are never disabled. The helper releases the trigger in **one input frame** after reaching the requested held pose, then checks the released pose. This avoids an additional rotation from morphing recorded palm shapes while still selecting. The separate Release action retains its animated opening behavior. Unsupported/blocked poses fail with measured mismatches; use lower-level Hand/Hands for custom trajectories or release animation tests.

For a plain two-hand scale or yaw, use `Scale` or `Rotate`: both hands reach the object, then close their pinches in the same input frames, so MRTK goes straight into two-hand mode and the one-hand grip rotation never turns the object. The requested change is measured from the pose before grabbing. For custom two-hand move/rotate/scale, acquire a Grab with each hand at distinct contact points, then use Hands with both inputs set to `shape: Pinch`, `anchor: Grab`. Note that a one-hand Grab may tilt the object a little while the pinch closes. Separating the hands scales the object; rotating their relative positions rotates it; translating both together moves it. The target must permit multiple selection and the desired manipulation axes. Both poses update before the next input frame, avoiding accidental one-hand movement between commands. Release both with Hands using `shape: Open`, or release each separately. No teleportation action is added.

Dwell follows a moving target's pivot, but does not move the camera or defeat occlusion. The target must have UseGazeDwell enabled and the gaze interactor must have InteractorDwellManager. Its duration must cover the target's configured dwell timer plus MRTK's selection-release delay. Custom application gaze timers (for example a picture that opens after looking at an object for a while) remain testable with Gaze/Wait; they are not assumed to be MRTK dwell buttons.

### MCP examples

Arguments for `clad_perform`:

```json
{"step":{"action":"Poke","target":"Menu/Buttons/Close","hand":"Right","frames":15}}
```

Wait for a delayed labelled dialog to remain active for 0.2 seconds (arguments for `clad_perform`):

```json
{"step":{"action":"WaitUntil","target":"text:Confirm","active":true,"timeoutSeconds":5,"stableSeconds":0.2}}
```

A held near grab, followed by movement (release with another `Hand` step using `shape:"Open"`):

```json
{"sequence":{"name":"Drag","steps":[
  {"action":"Hand","position":{"x":0.1,"y":0.0,"z":0.5},"anchor":"Grab","shape":"Open"},
  {"action":"Hand","position":{"x":0.1,"y":0.0,"z":0.5},"anchor":"Grab","shape":"Grab"},
  {"action":"Hand","position":{"x":0.2,"y":0.1,"z":0.5},"anchor":"Grab","shape":"Grab"}
]}}
```

A partial pinch, explicit release, and recognized keyword (arguments for `clad_run`):

```json
{"sequence":{"steps":[
  {"action":"PinchAmount","hand":"Right","amount":0.25},
  {"action":"PinchAmount","hand":"Right","amount":0.9},
  {"action":"Release","hand":"Right"},
  {"action":"Speech","keyword":"select"},
  {"action":"Wait","seconds":0.5}
]}}
```

Coordinated scaling after grabbing a cube with both hands at x=-0.05/+0.05, y=0, z=0.6:

```json
{"step":{"action":"Hands","frames":60,
  "left":{"position":{"x":-0.075,"y":0,"z":0.6},"anchor":"Grab","shape":"Pinch"},
  "right":{"position":{"x":0.075,"y":0,"z":0.6},"anchor":"Grab","shape":"Pinch"}
}}
```

The same in one command, blocking for the result (arguments for `clad_perform`), followed by a yaw, a slider, a scroll and a screenshot that keep the session when something fails (arguments for `clad_run`):

```json
{"step":{"action":"Scale","target":"Cube","factor":1.5,"tolerance":0.01},"wait":20}
```

```json
{"sequence":{"onFailure":"Release","steps":[
  {"action":"Rotate","target":"Cube","degrees":30,"angleTolerance":3},
  {"action":"SetSlider","target":"Volume Slider","sliderValue":0.3,"tolerance":0.025},
  {"action":"Scroll","target":"Results List","scrollPosition":{"x":0,"y":0.2,"z":0},"tolerance":0.05},
  {"action":"Screenshot"}
]},"wait":50}
```

Arguments for native `game_view`:

```json
{"source":"screen","max-resolution":960}
```

`source:"screen"` captures the actual Game view, including overlay canvases, and requires a Game view render target. `source:"camera"` works off-screen; on the built-in pipeline it **does not capture Screen Space - Overlay UI**, on URP/HDRP Pipeline 1.0 draws overlay UI on top (`overlay` parameter). A GPU is required; do not launch with `-nographics`. With `include-inline-image:true`, Unity CLI 1.0 returns the PNG as a standard MCP image content block (`type:"image"`, `data`, `mimeType`) that agents can look at directly; beta.14 returned it as a `base64` field in a JSON text response. Set `output-path` (for example `Library/MRTKCLAD/Results/shot.png`, outside Assets so no `.meta` is created) only when a PNG file is needed. The optional client regression accepts both forms and verifies the bytes match the saved PNG.

### Interaction Demos sample

Import it from **Package Manager > MRTKCLAD > Samples > Interaction Demos**. It has four stations on MRTK's standard rig and UX prefabs, each with a rule a person would otherwise check by hand, and six sequences that check them:

- **Buttons** (`buttons.json` by poking, `buttons-far.json` with hand rays): the colour buttons only work while the power toggle is on; both hands can press.
- **Hands** (`hands.json` near, `hands-far.json` with hand rays): a crate can be carried onto a pad, turned and resized with two hands, and Reset restores it.
- **Hand menu** (`hand-menu.json`): MRTK's hand menu appears on a raised, looked-at palm of either hand and is operated with the other hand.
- **Hand gestures** (`hand-gestures.json`): all 11 simulated hand shapes on both hands. The station names the shape each hand is in and what MRTK reads from it (ready to pinch, pinching, no pinch pose); the sequence checks both.

Every step has a plain-language `description`. Run them with `Tools~/run_sequences.py`, which enters Play Mode, starts a session, prints each step as it passes and points at the evidence screenshot on failure:

```shell
python Packages/com.localjoost.mrtkclad/Tools~/run_sequences.py --scene "Assets/Samples/MRTKCLAD/1.0.1/Interaction Demos/Scenes/InteractionDemos.unity" --stop "Assets/Samples/MRTKCLAD/1.0.1/Interaction Demos/Sequences/buttons.json" "Assets/Samples/MRTKCLAD/1.0.1/Interaction Demos/Sequences/hands.json"
```

The commands in this README work on Windows, macOS and Linux; where `python` is not on the path (macOS), use `python3`.

On MRTK 3.x use `Scenes/InteractionDemos-MRTK3.unity`: the same scene with the MRTK 3.x rig. The sequences are the same.

Or ask an agent to call `clad_run_file` with the same paths. The sample's own README describes each station and sequence.

### Replay a regression

`Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity` is the scene the package's own tests use: a toggle button and a rotated button on MRTK's standard `MRTK XR Rig` and button prefabs. It is not added to build settings. Open it separately from application scenes so there is only one XR rig. For an editable copy use **LocalJoost > MRTKCLAD > Create Test Scene** (or `clad_create_test_scene` in Edit Mode); it never overwrites an existing copy or replaces the currently open scenes. Use that copy (`Assets/MRTKCLAD/Scenes/CladTestScene.unity`) on MRTK 3.x, where the scene in the package holds the MRTK 4 rig, and for every Git, OpenUPM or tarball install: Unity does not open scenes from a read-only package. Only a package embedded in `Packages` can open its own scene.

From the project folder, with the test scene in Play Mode:

```shell
unity command clad clad_start_session
unity command clad clad_run_file --path Packages/com.localjoost.mrtkclad/Tests/Sequences/button-regression.json
# Poll using the returned job Id:
unity command clad clad_job --id <Id>
unity command clad clad_end_session
```

Create additional JSON files under `Assets/MRTKCLAD/Sequences` (then `--path my-test.json` is enough), following `button-regression.json` or the sample's sequences. They have `name`, `steps`, optional `repeat` (1-100) and `timeoutSeconds` (1-3600). The supplied regression assumes a fresh Play session and validates exact cumulative click counts; do not blindly increase its `repeat`, since it asserts the initial count is zero. For repeatable stress loops, use state assertions or write steps that account for accumulated counts.

### Hand shapes and manual input

All 11 supported hand shapes can be simulated, including ThumbsUp, Victory, TeleportStart and TeleportEnd. These are articulated poses, not universal commands: a teleport pose only causes locomotion if the scene has a compatible teleport interactor/provider and destination, and thumbs-up/victory need application-specific recognition to trigger an action. Simulation alone does not establish support on a physical target device.

During a CLAD session the MRTK `InputSimulator` (the WASD/mouse camera controls) is disabled and CLAD drives the same `MRTK XR Rig/Camera Offset/Main Camera` through its own simulated HMD. Ending the session re-enables WASD and restores the camera pose from before the session.

Keep the editor unpaused and do not supply competing manual input during a run. Unity throttles Play Mode while its window is unfocused in projects with **Run In Background** off; a CLAD session enables background updates for its own duration, and the test clients set `Application.runInBackground` for the Play session only, never the project setting.

## Verification

Requires `"testables": ["com.localjoost.mrtkclad"]` in the project manifest. Before each live suite, open the test scene (the copy made by `clad_create_test_scene`; only an embedded package can use `Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity` directly) and enter Play Mode afresh, without a CLAD session: the suites create their fixtures once per Play session. Run the commands from the project folder; the paths below are for a package embedded in `Packages`, for a Git, OpenUPM or tarball install use `Library/PackageCache/com.localjoost.mrtkclad@<hash>/Tools~`. The Python clients find the project as described under the MCP setup, including `MRTKCLAD_PROJECT`.

```shell
# Optional native-client unit tests (no running Unity required)
python -B Packages/com.localjoost.mrtkclad/Tools~/test_mcp.py

# MCP initialization, discovery, schema and read-only call against this project
python -B Packages/com.localjoost.mrtkclad/Tools~/test_mcp.py --smoke

# Fresh CladTestScene Play session, no active CLAD session
python -B Packages/com.localjoost.mrtkclad/Tools~/test_mcp.py --live

# Separate fresh CladTestScene Play session: 8 scenarios (hand ray, voice, dwell, one/two-hand manipulation, tools, errors)
python -B Packages/com.localjoost.mrtkclad/Tools~/test_interactions.py

# Separate fresh CladTestScene Play session: labels, waits, slider, scrolling, smoothing, constraints, lifecycle/evidence
python -B Packages/com.localjoost.mrtkclad/Tools~/test_reliability.py

# Optional client protocol, project-relocation and long-job deadline tests
python -B Packages/com.localjoost.mrtkclad/Tools~/test_client_reliability.py

# Unity EditMode validation and installed API compatibility tests
unity command test run --mode editor --filter LocalJoost.MRTKCLAD.Editor.Tests --filter-type assembly
```

Live verification writes `Library/MRTKCLAD/Results/mcp-smoke.json` and `mcp-capture.png`. It checks both hands, rotated pokes, far pinch selection/release, repeated toggle cycles, all supported hand shapes, measured camera/gaze movement, screenshots, camera restoration and cleanup. A temporary close-button fixture destroys itself through its real click listener; the test creates it through the native Unity CLI script command, which is not exposed by the example native MCP filter. Live tests intentionally exercise failed assertions, timeouts and concurrent submission rejection; those failures appear in Unity's console and are expected when the overall test succeeds.

The additional MR regression writes `Library/MRTKCLAD/Results/mr-interactions.json`. It creates temporary voice/dwell buttons and an ObjectManipulator cube and runs 8 scenarios. Every scenario starts from the same clean state: the CLAD session is restarted (click counters at 0, hands untracked, eyes following the head), `CladInteractionFixtures.Reset()` puts the cube back at its start pose and size and recreates the dwell button if needed, and the camera returns to the origin. So a scenario never depends on what an earlier one left behind.

| # | Scenario | What it proves |
| --- | --- | --- |
| 1 | Press a button with the hand ray | A 25% pinch shows press progress without selecting; 90% selects; release clicks exactly once. |
| 2 | Voice command needs eye focus | The keyword is ignored while looking away and clicks once while looking at the button. |
| 3 | Click a button by looking at it | Gaze dwell clicks once, also when the click destroys the button. |
| 4 | Move and tilt with one hand | Drag moves and tilts the cube and it stays there; Grab and Release hold and free it. |
| 5 | Scale, rotate and move with two hands | Two simultaneous grabs scale 0.2 to 0.3 m, turn 45 degrees, move 5 cm and release together. |
| 6 | One-line Scale and Rotate commands | The shortcuts perform the whole two-hand gesture in one step. |
| 7 | Eyes, screenshots and waiting | Eyes follow the head again, a Screenshot step saves a PNG, and `wait` returns a finished job. |
| 8 | Mistakes are reported, not hidden | Deliberate failures report why, `onFailure: Release` frees the hands, and failed interactions end the session. |

If no speech provider is running, its Editor-test-only recognition-result provider supplies the subsystem boundary without using a microphone or editing the profile. Fixtures and their provider are cleaned up; no scene assets are rewritten.

The reliability regression writes `Library/MRTKCLAD/Results/reliability.json`. It measures labelled pokes, delayed activation/stability, real gaze occlusion, separate-host/off-centre smoothed drags, omitted-rotation preservation, near-hand slider value 0.8, normalized scrolling movement, tracking-loss release and moving-target dwell. It intentionally fails constrained movement and condition deadlines to validate pre-cleanup state, mismatch details, logs, native PNGs and persistent job reports. Its final stage unloads the scene containing the runtime rig; stop/restart Play Mode before another test. Test fixtures never rewrite scene assets.

### Watching the live tests

The three live suites (`test_mcp.py --live`, `test_interactions.py`, `test_reliability.py`) stage every test through the test-only `CladTestStage` (`Tests/Editor`), driven from `Tools~/clad_stage.py`:

- **Test panel:** a panel on the left 30% of the Game view holds the test card; the camera renders the scene in the area right of it (`Camera.rect`), so the card never covers what is being tested. The card shows the suite and position ("MR INTERACTIONS - SCENARIO 3 OF 8"), the test's title and one sentence on what it proves.
- **Timeline:** below that, every step of the CLAD jobs the test runs is listed in order, using the step's `description` (else a generated sentence). Steps that only act show `done`, `>>` (running now, in yellow) or `next`. Steps that check something (Assert, WaitUntil and the built-in checks of Poke, Dwell, Grab, Drag, Scale, Rotate, SetSlider and Scroll) turn into **PASS** with the measured value (`-> 2 holding, scale (0.3, 0.3, 0.3)`), or **FAIL** with expected versus actual; steps after a failure become `skip`. Checks the script verifies itself outside a job ("The screenshot file is a valid PNG") follow the steps and turn PASS as soon as the script confirms them. Long timelines scroll to keep the running step in view.
- **Target highlight:** a yellow box surrounds the object the current step acts on. It turns red when a check fails.
- **Negative tests:** tests that make something fail on purpose say so on the card. Their intended failure shows as an amber **FAIL** with an amber box, because the matching errors in the Unity console are intentional.
- **Console:** the Python runner prints the same checks as text (purpose, then one PASS/FAIL line per check with measured values) and stores the verified lines per test in the suite's JSON result (`verified`).
- **Summary:** at the end, the panel lists all tests with their result. If a test fails, the run stops there with "Stopped: '<test>' failed".
- **Focus:** only the props (interactables and canvases) that the test uses are rendered; the others are hidden visually (`Renderer.forceRenderingOff`, canvas alpha). Colliders, enabled state and interaction are untouched, so hidden objects still behave exactly as before. The rig, hands and non-interactive scenery stay visible.
- **Watch mode:** add `--watch` to slow a run down for a human. It caps the Editor frame rate (`--fps`, default 20) and pauses before and after every test (`--pause` seconds, default 1.5). Every step still receives the same frames of real input; only wall-clock time stretches.

```shell
python -B Packages/com.localjoost.mrtkclad/Tools~/test_interactions.py --watch --fps 15 --pause 2
python -B Packages/com.localjoost.mrtkclad/Tools~/test_mcp.py --live --watch
```

Everything the stage changes (renderers, canvas groups, panel, camera viewport, highlight, frame rate) is restored at the end of the suite, on failure and when Play Mode stops. CLAD Screenshot steps taken while the panel is up render the camera's full view, without the panel. Pipeline's `game_view` capture shows the panel (screen source, or camera source on URP/HDRP).

## Scope and compatibility

- This is editor simulation, not headset hardware validation. CLAD is Editor-only; the scene's normal MRTK interaction rules remain in control.
- Transport, authentication and screenshot image responses are handled by Unity's native MCP server. There is no custom Python HTTP/MCP server or capture-path restriction layer. The example tool filter limits capabilities; Unity's own rules govern file access. Do not copy Pipeline descriptors or tokens into client configuration or source control. No global client configuration is modified automatically.
- `MrtkSimulationAdapter` checks exact signatures of MRTK's internal controller/HMD/eye simulation classes. This avoids copying MRTK source or loading all upstream test assemblies through `testables`. A future MRTK release that changes those internals must update this adapter and rerun the tests. Incompatible signatures are errors, never a fallback to fake button events.
- MRTK 3.x (XR Interaction Toolkit 2) and MRTK 4 (XR Interaction Toolkit 3) are served by the same code. The assembly definitions set `MRTKCLAD_XRI3` when XRI 3 is installed, and `CladCompat.cs` holds the few lines that differ: namespaces, and how an interactor reports which hand it belongs to.
- The approach follows the [MRTK3 UI interaction testing article](https://localjoost.github.io/Unit-testing-UI-interaction-with-MRTK3/), especially articulated input and update timing. Command transport and screenshots reuse [Unity Pipeline](https://docs.unity3d.com/Packages/com.unity.pipeline@1.0/manual/index.html).
