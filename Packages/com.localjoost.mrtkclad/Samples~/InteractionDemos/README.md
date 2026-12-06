# Interaction Demos

Four small stations, each with one rule a person would otherwise check by hand, and sequences that check those rules through real MRTK3 input: up close with poking and grabbing fingers, from a distance with hand rays, with a hand menu, and with every hand shape CLAD can simulate. Every station runs on MRTK's own `MRTK XR Rig` and UX prefabs; the sample scripts only react to standard MRTK events and state (`OnClicked`, `IsToggled`, `ObjectManipulator`, `HandConstraintPalmUp`, the hands aggregator).

Each panel shows its current state in amber (for example *Lamp is red*). The sequences check those status lines, so a failing step tells you what the user would have seen instead.

## Requirements

- MRTK3: `org.mixedrealitytoolkit.input`, `uxcore`, `uxcomponents` and `spatialmanipulation` (the same set MRTKCLAD needs, plus `uxcomponents` for the buttons and the hand menu).
- TextMeshPro essentials (Unity asks to import them the first time you open the scene).

The scene uses MRTK's `MRTK XR Rig` and `HandMenuBase` prefabs unchanged. There are two copies of it, because MRTK 4 gave the rig a new prefab:

- `Scenes/InteractionDemos.unity` for MRTK 4.0.
- `Scenes/InteractionDemos-MRTK3.unity` for MRTK 3.x.

They are identical apart from the rig, and every sequence works in both. The wrong one for your MRTK version shows a missing rig prefab.

## The stations

The scene has one station per metre along X. A sequence moves the camera to its station first.

| Station | Camera at | What you can do | The rule that is checked |
| --- | --- | --- | --- |
| **Buttons** | x = 0 | Power toggles a lamp; Red, Green and Blue colour it. | The colour buttons do nothing while the power is off. Both hands can press buttons. |
| **Hands** | x = 1 | Grab the crate, put it on the pad (it lights up), turn and resize it with two hands; Reset puts it back. | The pad notices the crate; two-hand rotate and scale work; Reset restores position, rotation and size. |
| **Hand menu** | x = 2 | Hold one hand up flat, palm toward you, and look at it: MRTK's hand menu appears next to it. Pick a shape for the display with the other hand. | The menu needs both a raised palm and a look at it, follows whichever hand is raised, and hides when the palm turns away. |
| **Hand gestures** | x = 3 | Hold up your hands in any pose; the panel names the simulated hand shape of each hand and shows what MRTK reads from it. | Every hand shape CLAD can simulate is recognised: not tracked, no pinch pose, ready to pinch, pinching partly or fully. |

The Buttons and Hands stations are also used from about 1.3 m back (camera at z = -0.8), out of reach, so the same rules are checked with hand rays.

## The sequences

Every step has a `description`, so reports and live test cards read as plain sentences. Each sequence puts back what it checks at the start (the Buttons and Hands sequences restore their station; the hand menu ends hidden, the gesture hands lowered), so they can run in any order, and repeatedly, in one Play session. After a failed run, restart Play mode for a clean scene.

- `Sequences/buttons.json`: presses Red with the power off (nothing happens), switches the power on, presses Red (red), then Blue with the left hand (blue), takes a screenshot and switches the power off again.
- `Sequences/hands.json`: drags the crate onto the pad with one hand, turns it 45 degrees and scales it by 1.5 with two hands, checks its size, takes a screenshot and presses Reset.
- `Sequences/buttons-far.json`: the Buttons rules from a distance. Points the right hand ray at Red and air taps (nothing happens), air taps Power and Red (red), then points the left hand ray at Blue (blue, with a screenshot) and Power (off again).
- `Sequences/hands-far.json`: the Hands rules from a distance. Picks the crate up with the right hand ray and swings it over the pad (the `Drop Point` marker above it), then holds it with both rays, spreads the hands to make it bigger and pushes one hand forward to turn it, checks size and angle, takes a screenshot and air taps Reset.
- `Sequences/hand-menu.json`: raises the left palm (the menu stays hidden until the eyes look at the hand), looks at it (menu on the left hand, screenshot), presses Sphere with the right hand, turns the palm away (menu hidden); then the same with the right palm and the left hand pressing Cylinder.
- `Sequences/hand-gestures.json`: holds both hands up in each of the 11 hand shapes (Open, Flat, Poke, Pinch, ThumbsUp, PinchSteadyWrist, Victory, Grab, OpenSteadyGrabPoint, TeleportStart, TeleportEnd), waits until the station shows that shape for both hands and MRTK reads the expected state, takes a screenshot of each pose and holds it for 3 seconds so the readings can be read.

## Running them

Open `Scenes/InteractionDemos.unity` (`Scenes/InteractionDemos-MRTK3.unity` on MRTK 3.x, also in the command below) on its own (one XR rig at a time) and keep the Unity Editor running. Paths below assume Unity's default import location for this sample; adjust the version folder if yours differs.

From the project folder, with the package's Python client (embedded package path shown; for a Git, OpenUPM or tarball install use `Library/PackageCache/com.localjoost.mrtkclad@<hash>/Tools~`; on macOS use `python3` if `python` is not on the path):

```shell
python Packages/com.localjoost.mrtkclad/Tools~/run_sequences.py --scene "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Scenes/InteractionDemos.unity" --stop "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/buttons.json" "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/hands.json" "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/buttons-far.json" "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/hands-far.json" "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/hand-menu.json" "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos/Sequences/hand-gestures.json"
```

The runner enters Play mode, starts a CLAD session, prints every step as it passes, and on a failure prints the error and the path of an evidence screenshot. Reports and screenshots go to `Library/MRTKCLAD/Results`.

From an agent over MCP, in Play mode with a CLAD session: call `clad_run_file` with the same `Assets/...` path and `wait` set, or ask in plain words, for example *"Run the hand menu demo sequence and show me the screenshots"* or *"Check that the colour buttons still need power"*.

## Making your own

Copy a sequence, change the targets and expectations, and run it the same way. Targets are object names (`Red Button`), hierarchy path suffixes, `#instanceId` or `text:` followed by a visible label (`text:Lamp is red`). Waiting for a status line (`WaitUntil` with `exists: true`) is usually the clearest check, because it is what a tester would read.
