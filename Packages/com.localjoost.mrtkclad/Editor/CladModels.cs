using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Pipeline.Commands;
using UnityEngine;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("LocalJoost.MRTKCLAD.Editor.Tests")]

namespace LocalJoost.MRTKCLAD
{
    public enum CladAction
    {
        Invalid, Wait, Hand, HideHand, AimHand, Camera, MoveCamera, LookAt, Gaze, Poke, Pinch, Assert,
        Speech, PinchAmount, Release, Dwell, Grab, Drag, Hands, WaitUntil, Scale, Rotate, SetSlider, Scroll, Screenshot
    }

    public enum CladHand { Left, Right }
    public enum CladAnchor { Device, IndexFinger, Grab }
    public enum CladFailurePolicy { EndSession, Release }

    public sealed class CladHandInput : IStructuredCommandInput
    {
        [CliArg("position", "World hand-anchor position in metres; omitted preserves position.")]
        public CladVector Position { get; set; }
        [CliArg("rotation", "World hand Euler rotation in degrees; omitted preserves rotation.")]
        public CladVector Rotation { get; set; }
        [CliArg("shape", "MRTK articulated hand shape; omitted keeps the current shape and pinch amount.")]
        public HandshapeId? Shape { get; set; }
        [CliArg("anchor", "Device, IndexFinger or Grab; omitted keeps the current anchor.")]
        public CladAnchor? Anchor { get; set; }
        [CliArg("tracked", "Whether this hand is tracked; omitted means tracked.")]
        public bool? Tracked { get; set; }
        [CliArg("amount", "Optional pinch/grip amount from 0 to 1; otherwise determined by shape.")]
        public float? Amount { get; set; }

        public void Validate()
        {
            Position?.Value();
            Rotation?.Value();
            CladStep.ValidateHandEnums(Anchor, Shape);
            if (Shape.HasValue) CladStep.ValidateAmount(Amount, Shape.Value);
            else CladStep.ValidateAmountRange(Amount);
        }
    }

    [Serializable]
    public sealed class CladVector : IStructuredCommandInput
    {
        [CliArg("x", "X coordinate.")]
        public float X { get; set; }
        [CliArg("y", "Y coordinate.")]
        public float Y { get; set; }
        [CliArg("z", "Z coordinate.")]
        public float Z { get; set; }

        public Vector3 Value()
        {
            if (float.IsNaN(X) || float.IsNaN(Y) || float.IsNaN(Z) ||
                float.IsInfinity(X) || float.IsInfinity(Y) || float.IsInfinity(Z))
                throw new ArgumentException("Coordinates must be finite.");
            return new Vector3(X, Y, Z);
        }
    }

    public sealed class CladStep : IStructuredCommandInput
    {
        [CliArg("action", "Wait, Hand, Hands, HideHand, AimHand, Camera, MoveCamera, LookAt, Gaze, Poke, Pinch, PinchAmount, Release, Grab, Drag, Scale, Rotate, SetSlider, Scroll, Dwell, Speech, Screenshot, WaitUntil or Assert.", Required = true)]
        public CladAction Action { get; set; }
        [CliArg("target", "#instanceId, text:Label (exact), text~:part (substring), exact hierarchy path, unique object name, or unique path suffix such as Panel/Button.")]
        public string Target { get; set; }
        [CliArg("hand", "Left or Right.")]
        public CladHand Hand { get; set; } = CladHand.Right;
        [CliArg("position", "World position in metres. For MoveCamera this is a camera-relative delta.")]
        public CladVector Position { get; set; }
        [CliArg("rotation", "World Euler rotation in degrees; omitted preserves the current orientation. For MoveCamera a turn relative to the camera: y yaws about world up, x pitches (positive looks down), z rolls.")]
        public CladVector Rotation { get; set; }
        [CliArg("shape", "MRTK hand shape (Poke, Open, Flat, Pinch, Grab...); omitted keeps the current shape and pinch amount.")]
        public HandshapeId? Shape { get; set; }
        [CliArg("anchor", "Device, IndexFinger or Grab; omitted keeps the current anchor.")]
        public CladAnchor? Anchor { get; set; }
        [CliArg("frames", "Animation frames (1-600); Wait uses this many player frames.")]
        public int Frames { get; set; } = 12;
        [CliArg("settleFrames", "Extra player frames after an action (2-120).")]
        public int SettleFrames { get; set; } = 3;
        [CliArg("distance", "Poke/grab approach distance in world metres (0.01-0.5).")]
        public float Distance { get; set; } = 0.08f;
        [CliArg("tracked", "Tracking state for Hand or Gaze; omitted means tracked.")]
        public bool? Tracked { get; set; }
        [CliArg("followHead", "Gaze only: true returns the eyes to following the head.")]
        public bool? FollowHead { get; set; }
        [CliArg("factor", "Scale: two-hand scale factor relative to the current scale (0.1-10).")]
        public float? Factor { get; set; }
        [CliArg("degrees", "Rotate: two-hand yaw about world up in degrees (-180 to 180).")]
        public float? Degrees { get; set; }
        [CliArg("exists", "Assert scene target existence.")]
        public bool? Exists { get; set; }
        [CliArg("active", "Assert activeInHierarchy.")]
        public bool? Active { get; set; }
        [CliArg("toggled", "Assert MRTK toggle state.")]
        public bool? Toggled { get; set; }
        [CliArg("selected", "Assert current selection state.")]
        public bool? Selected { get; set; }
        [CliArg("hovered", "Assert current hover state.")]
        public bool? Hovered { get; set; }
        [CliArg("clicks", "Exact OnClicked event count since start_session for this interactable.")]
        public int? Clicks { get; set; }
        [CliArg("tolerance", "Position/scale/progress assertion tolerance (metres for position).")]
        public float Tolerance { get; set; } = 0.005f;
        [CliArg("angleTolerance", "Rotation assertion tolerance in degrees.")]
        public float AngleTolerance { get; set; } = 1;
        [CliArg("amount", "PinchAmount requires 0-1. Hand may specify it with a pinch/grab shape.")]
        public float? Amount { get; set; }
        [CliArg("left", "Left hand input for Hands; updated simultaneously with right.")]
        public CladHandInput Left { get; set; }
        [CliArg("right", "Right hand input for Hands; updated simultaneously with left.")]
        public CladHandInput Right { get; set; }
        [CliArg("keyword", "An already registered MRTK speech keyword; simulates recognition, not audio.")]
        public string Keyword { get; set; }
        [CliArg("seconds", "Wait/Dwell duration in player-time seconds (0.01-60). Dwell defaults to 3; Wait defaults to frames.")]
        public float? Seconds { get; set; }
        [CliArg("scale", "Assert local scale; never writes to the target transform.")]
        public CladVector Scale { get; set; }
        [CliArg("selectionProgress", "Assert MRTK selection progress, from 0 to 1.")]
        public float? SelectionProgress { get; set; }
        [CliArg("selectionCount", "Assert how many interactors currently select the object.")]
        public int? SelectionCount { get; set; }
        [CliArg("gazeHovered", "Assert MRTK gaze hover specifically, rather than any hand/ray hover.")]
        public bool? GazeHovered { get; set; }
        [CliArg("timeoutSeconds", "WaitUntil/Drag wall-clock deadline, 0.01-300 seconds (default 10).")]
        public float TimeoutSeconds { get; set; } = 10;
        [CliArg("stableSeconds", "WaitUntil/Drag must remain within tolerance this long, 0-10 wall-clock seconds.")]
        public float StableSeconds { get; set; }
        [CliArg("sliderValue", "Assert/WaitUntil MRTK slider value within tolerance; SetSlider's desired value.")]
        public float? SliderValue { get; set; }
        [CliArg("scrollPosition", "Assert/WaitUntil ScrollRect normalized position (x/y; z must be zero); Scroll's desired position.")]
        public CladVector ScrollPosition { get; set; }
        [CliArg("viewDistance", "LookAt: walk to this many metres in front of the target (0.05-10), on the line from the current head position.")]
        public float? ViewDistance { get; set; }
        [CliArg("viewHeight", "LookAt with viewDistance: eye height above the target's position in metres (-5 to 5, default 0).")]
        public float? ViewHeight { get; set; }
        [CliArg("description", "Optional plain-language note on what the step does or checks, for reports and live test cards; never changes behaviour.")]
        public string Description { get; set; }

        private static readonly string[] Expectations = { nameof(Exists), nameof(Active), nameof(Toggled), nameof(Selected), nameof(Hovered),
            nameof(GazeHovered), nameof(Clicks), nameof(SliderValue), nameof(ScrollPosition), nameof(SelectionCount), nameof(SelectionProgress),
            nameof(Position), nameof(Rotation), nameof(Scale) };
        private static readonly string[] Convergence = { nameof(Tolerance), nameof(AngleTolerance), nameof(TimeoutSeconds), nameof(StableSeconds) };

        private static readonly Dictionary<CladAction, HashSet<string>> Allowed = new Dictionary<CladAction, string[]>
        {
            [CladAction.Wait] = new[] { nameof(Frames), nameof(Seconds) },
            [CladAction.WaitUntil] = Expectations.Concat(new[] { nameof(Target) }).Concat(Convergence).ToArray(),
            [CladAction.Assert] = Expectations.Concat(new[] { nameof(Target), nameof(Tolerance), nameof(AngleTolerance) }).ToArray(),
            [CladAction.Hand] = new[] { nameof(Hand), nameof(Position), nameof(Rotation), nameof(Shape), nameof(Anchor), nameof(Tracked), nameof(Frames), nameof(Amount) },
            [CladAction.Hands] = new[] { nameof(Left), nameof(Right), nameof(Frames) },
            [CladAction.HideHand] = new[] { nameof(Hand) },
            [CladAction.AimHand] = new[] { nameof(Hand), nameof(Target), nameof(Frames) },
            [CladAction.Camera] = new[] { nameof(Position), nameof(Rotation), nameof(Frames) },
            [CladAction.MoveCamera] = new[] { nameof(Position), nameof(Rotation), nameof(Frames) },
            [CladAction.LookAt] = new[] { nameof(Target), nameof(Position), nameof(ViewDistance), nameof(ViewHeight), nameof(Frames) },
            [CladAction.Gaze] = new[] { nameof(Target), nameof(Position), nameof(Tracked), nameof(Frames), nameof(FollowHead) },
            [CladAction.Poke] = new[] { nameof(Target), nameof(Hand), nameof(Frames), nameof(Distance) },
            [CladAction.Pinch] = new[] { nameof(Hand), nameof(Frames) },
            [CladAction.PinchAmount] = new[] { nameof(Hand), nameof(Amount), nameof(Frames) },
            [CladAction.Release] = new[] { nameof(Hand), nameof(Frames) },
            [CladAction.Speech] = new[] { nameof(Keyword) },
            [CladAction.Dwell] = new[] { nameof(Target), nameof(Seconds) },
            [CladAction.Grab] = new[] { nameof(Target), nameof(Hand), nameof(Position), nameof(Rotation), nameof(Frames), nameof(Distance) },
            [CladAction.Drag] = new[] { nameof(Target), nameof(Hand), nameof(Position), nameof(Rotation), nameof(Frames), nameof(Distance) }.Concat(Convergence).ToArray(),
            [CladAction.Scale] = new[] { nameof(Target), nameof(Factor), nameof(Frames), nameof(Distance) }.Concat(Convergence).ToArray(),
            [CladAction.Rotate] = new[] { nameof(Target), nameof(Degrees), nameof(Frames), nameof(Distance) }.Concat(Convergence).ToArray(),
            [CladAction.SetSlider] = new[] { nameof(Target), nameof(SliderValue), nameof(Hand), nameof(Frames), nameof(Distance), nameof(Tolerance), nameof(TimeoutSeconds), nameof(StableSeconds) },
            [CladAction.Scroll] = new[] { nameof(Target), nameof(ScrollPosition), nameof(Hand), nameof(Frames), nameof(Tolerance), nameof(TimeoutSeconds), nameof(StableSeconds) },
            [CladAction.Screenshot] = Array.Empty<string>()
        }.ToDictionary(pair => pair.Key, pair => new HashSet<string>(pair.Value.Concat(new[] { nameof(Action), nameof(SettleFrames), nameof(Description) })));

        private static readonly PropertyInfo[] Fields = typeof(CladStep).GetProperties()
            .Where(p => p.GetCustomAttribute<CliArgAttribute>() != null).ToArray();
        private static readonly CladStep Defaults = new CladStep();

        /// <summary>Fields the caller set: non-null optional values, or value fields that differ from their defaults.</summary>
        internal IEnumerable<string> SpecifiedFields()
        {
            foreach (var field in Fields)
            {
                var value = field.GetValue(this);
                if (value == null) continue;
                bool optional = !field.PropertyType.IsValueType || Nullable.GetUnderlyingType(field.PropertyType) != null;
                if (optional || !Equals(value, field.GetValue(Defaults))) yield return field.Name;
            }
        }

        private static string ArgName(string property) =>
            typeof(CladStep).GetProperty(property)?.GetCustomAttribute<CliArgAttribute>()?.Name ?? property;

        internal static void ValidateAmountRange(float? amount)
        {
            if (amount.HasValue && (float.IsNaN(amount.Value) || float.IsInfinity(amount.Value) || amount < 0 || amount > 1))
                throw new ArgumentException("amount must be finite and from 0 to 1.");
        }

        internal static void ValidateAmount(float? amount, HandshapeId shape)
        {
            if (!amount.HasValue) return;
            ValidateAmountRange(amount);
            if (shape != HandshapeId.Pinch && shape != HandshapeId.PinchSteadyWrist && shape != HandshapeId.Grab)
                throw new ArgumentException("amount must be used with a pinch/grab shape.");
        }

        internal static void ValidateHandEnums(CladAnchor? anchor, HandshapeId? shape)
        {
            if ((anchor.HasValue && !Enum.IsDefined(typeof(CladAnchor), anchor.Value)) ||
                (shape.HasValue && (!Enum.IsDefined(typeof(HandshapeId), shape.Value) || shape == HandshapeId.None)))
                throw new ArgumentException("Unknown anchor or hand shape.");
        }

        private static bool Finite(float? value) => !value.HasValue || (!float.IsNaN(value.Value) && !float.IsInfinity(value.Value));

        public void Validate()
        {
            if (Action == CladAction.Invalid || !Enum.IsDefined(typeof(CladAction), Action) || !Enum.IsDefined(typeof(CladHand), Hand))
                throw new ArgumentException("Missing or unknown action or hand.");
            ValidateHandEnums(Anchor, Shape);
            var unsupported = SpecifiedFields().Where(field => !Allowed[Action].Contains(field)).Select(ArgName).ToArray();
            if (unsupported.Length != 0)
                throw new ArgumentException(Action + " does not use: " + string.Join(", ", unsupported) + ". Allowed: " +
                    string.Join(", ", Allowed[Action].Select(ArgName).OrderBy(n => n, StringComparer.Ordinal)) + ".");
            if (Frames < 1 || Frames > 600 || SettleFrames < 2 || SettleFrames > 120)
                throw new ArgumentException("frames must be 1-600 and settleFrames 2-120.");
            Position?.Value();
            Rotation?.Value();
            Scale?.Value();
            ScrollPosition?.Value();
            if (float.IsNaN(TimeoutSeconds) || float.IsInfinity(TimeoutSeconds) || TimeoutSeconds < 0.01f || TimeoutSeconds > 300 ||
                float.IsNaN(StableSeconds) || float.IsInfinity(StableSeconds) || StableSeconds < 0 || StableSeconds > 10 || StableSeconds > TimeoutSeconds ||
                (SliderValue.HasValue && (float.IsNaN(SliderValue.Value) || float.IsInfinity(SliderValue.Value))) ||
                (ScrollPosition != null && ScrollPosition.Z != 0))
                throw new ArgumentException("Invalid timeout, stability duration, slider value or scroll position.");
            Left?.Validate();
            Right?.Validate();
            if (Action == CladAction.PinchAmount) ValidateAmount(Amount, HandshapeId.Pinch);
            else if (Shape.HasValue) ValidateAmount(Amount, Shape.Value);
            else ValidateAmountRange(Amount);
            if (Action == CladAction.PinchAmount && !Amount.HasValue)
                throw new ArgumentException("PinchAmount requires amount.");
            if (Action == CladAction.Hands && Left == null && Right == null)
                throw new ArgumentException("Hands requires left and/or right input.");
            if (Action == CladAction.Speech && string.IsNullOrWhiteSpace(Keyword))
                throw new ArgumentException("Speech requires a registered keyword.");
            if (Action == CladAction.Scale && (!Factor.HasValue || !Finite(Factor) || Factor < 0.1f || Factor > 10))
                throw new ArgumentException("Scale requires factor from 0.1 to 10.");
            if (Action == CladAction.Rotate && (!Degrees.HasValue || !Finite(Degrees) || Degrees < -180 || Degrees > 180))
                throw new ArgumentException("Rotate requires degrees from -180 to 180.");
            if (Action == CladAction.SetSlider && !SliderValue.HasValue)
                throw new ArgumentException("SetSlider requires the desired sliderValue.");
            if (Action == CladAction.Scroll && (ScrollPosition == null || ScrollPosition.X < 0 || ScrollPosition.X > 1 || ScrollPosition.Y < 0 || ScrollPosition.Y > 1))
                throw new ArgumentException("Scroll requires scrollPosition with x and y from 0 to 1.");
            if (FollowHead == true && (Position != null || !string.IsNullOrWhiteSpace(Target)))
                throw new ArgumentException("followHead cannot be combined with a gaze target or position.");
            if ((Seconds.HasValue && (float.IsNaN(Seconds.Value) || float.IsInfinity(Seconds.Value) || Seconds < 0.01f || Seconds > 60)) ||
                float.IsNaN(AngleTolerance) || float.IsInfinity(AngleTolerance) || AngleTolerance < 0 || AngleTolerance > 180 ||
                SelectionCount < 0 || (SelectionProgress.HasValue && (float.IsNaN(SelectionProgress.Value) ||
                    float.IsInfinity(SelectionProgress.Value) || SelectionProgress < 0 || SelectionProgress > 1)))
                throw new ArgumentException("Invalid duration, angular tolerance or selection expectation.");
            if (Scale != null && (Scale.X < 0 || Scale.Y < 0 || Scale.Z < 0))
                throw new ArgumentException("Scale expectations cannot be negative.");
            if (float.IsNaN(Distance) || Distance < 0.01f || Distance > 0.5f ||
                float.IsNaN(Tolerance) || float.IsInfinity(Tolerance) || Tolerance < 0 || Clicks < 0)
                throw new ArgumentException("Invalid distance, tolerance or click count.");
            if ((Action == CladAction.Poke || Action == CladAction.AimHand || Action == CladAction.LookAt || Action == CladAction.Assert ||
                Action == CladAction.Grab || Action == CladAction.Drag || Action == CladAction.Dwell || Action == CladAction.WaitUntil ||
                Action == CladAction.Scale || Action == CladAction.Rotate || Action == CladAction.SetSlider || Action == CladAction.Scroll) && string.IsNullOrWhiteSpace(Target))
                throw new ArgumentException(Action + " requires target.");
            if (Action == CladAction.Drag && Position == null)
                throw new ArgumentException("Drag requires the desired target world position.");
            if (Action == CladAction.Camera && Position == null && Rotation == null)
                throw new ArgumentException("Camera requires position or rotation.");
            if (Action == CladAction.Hand && Position == null && Rotation == null && !Shape.HasValue && !Anchor.HasValue && !Tracked.HasValue && !Amount.HasValue)
                throw new ArgumentException("Hand requires position, rotation, shape, anchor, tracked or amount.");
            if (Action == CladAction.MoveCamera && Position == null && Rotation == null)
                throw new ArgumentException("MoveCamera requires position (camera-relative delta) or rotation (relative turn).");
            if (ViewDistance.HasValue && (!Finite(ViewDistance) || ViewDistance < 0.05f || ViewDistance > 10 || Position != null))
                throw new ArgumentException("viewDistance must be from 0.05 to 10 metres and cannot be combined with position.");
            if (ViewHeight.HasValue && (!ViewDistance.HasValue || !Finite(ViewHeight) || ViewHeight < -5 || ViewHeight > 5))
                throw new ArgumentException("viewHeight requires viewDistance and must be from -5 to 5 metres.");
            if (Action == CladAction.Gaze && Tracked != false && FollowHead != true && Position == null && string.IsNullOrWhiteSpace(Target))
                throw new ArgumentException("Gaze requires a target, a world point in position, followHead=true or tracked=false.");
            if ((Action == CladAction.Assert || Action == CladAction.WaitUntil) && !Exists.HasValue && !Active.HasValue && !Toggled.HasValue &&
                !Selected.HasValue && !Hovered.HasValue && !GazeHovered.HasValue && !Clicks.HasValue && !SliderValue.HasValue && ScrollPosition == null &&
                !SelectionCount.HasValue && !SelectionProgress.HasValue && Position == null && Rotation == null && Scale == null)
                throw new ArgumentException(Action + " requires at least one expectation.");
            if (Exists == false && (Active.HasValue || Toggled.HasValue || Selected.HasValue || Hovered.HasValue || GazeHovered.HasValue ||
                Clicks.HasValue || SliderValue.HasValue || ScrollPosition != null || SelectionCount.HasValue || SelectionProgress.HasValue || Position != null || Rotation != null || Scale != null))
                throw new ArgumentException("exists=false cannot be combined with state expectations.");
        }
    }

    public sealed class CladSequence : IStructuredCommandInput
    {
        [CliArg("name", "Sequence label.")]
        public string Name { get; set; } = "Interaction";
        [CliArg("steps", "Ordered interaction steps.", Required = true)]
        public CladStep[] Steps { get; set; }
        [CliArg("repeat", "Number of repetitions (1-100); click counters accumulate.")]
        public int Repeat { get; set; } = 1;
        [CliArg("timeoutSeconds", "Wall-clock execution deadline (1-3600 seconds).")]
        public int TimeoutSeconds { get; set; } = 120;
        [CliArg("onFailure", "EndSession (default) ends the CLAD session; Release opens and hides both hands but keeps the session and camera.")]
        public CladFailurePolicy OnFailure { get; set; }

        public void Validate()
        {
            if (Steps == null || Steps.Length == 0 || Steps.Length > 500 || Repeat < 1 || Repeat > 100 ||
                TimeoutSeconds < 1 || TimeoutSeconds > 3600)
                throw new ArgumentException("Require 1-500 steps, repeat 1-100 and timeoutSeconds 1-3600.");
            if (!Enum.IsDefined(typeof(CladFailurePolicy), OnFailure))
                throw new ArgumentException("onFailure must be EndSession or Release.");
            foreach (var step in Steps)
            {
                if (step == null) throw new ArgumentException("A sequence cannot contain a null step.");
                step.Validate();
            }
        }
    }
}
