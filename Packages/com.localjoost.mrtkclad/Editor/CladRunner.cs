using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MixedReality.Toolkit;
using MixedReality.Toolkit.UX;
using UnityEditor;
using UnityEngine;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;

namespace LocalJoost.MRTKCLAD
{
    public sealed class CladJob
    {
        public string Id;
        public string Name;
        public string State;
        public int CompletedSteps;
        public int TotalSteps;
        public string Error;
        public string ErrorDetails;
        public int TimeoutSeconds;
        public string StartedUtc;
        public string FinishedUtc;
        public int RepeatIndex;
        public int StepIndex;
        public CladStep Step;
        public CladSequence Sequence;
        public CladEvidence Evidence;
        public string ReportPath;
        public string ReportError;
        public readonly List<object> Results = new List<object>();
    }

    [InitializeOnLoad]
    internal static class CladRunner
    {
        internal static CladJob Current { get; private set; }
        private static readonly Stack<IEnumerator> Stack = new Stack<IEnumerator>();
        private static double deadline;
        private static int frame;
        private static string artifact;
        internal static bool Running => Current != null && Current.State == "running";
        internal const double MaxWaitSeconds = 55;

        /// <summary>
        /// Raised on the main thread after a step succeeds, before <see cref="CladJob.CompletedSteps"/> advances, so observers can
        /// sample the scene state the step produced. For presentation only: handler exceptions are logged, never fail the job.
        /// </summary>
        internal static event Action<CladJob, CladStep> StepCompleted;

        /// <summary>Raised on the main thread just before a step executes, so observers can sample the state it starts from. Same rules as <see cref="StepCompleted"/>.</summary>
        internal static event Action<CladJob, CladStep> StepStarting;

        private sealed class Waiter
        {
            public CladJob Job;
            public double Deadline;
            public TaskCompletionSource<CladJob> Source;
        }

        private static readonly List<Waiter> Waiters = new List<Waiter>();

        static CladRunner() { EditorApplication.update += Tick; }

        /// <summary>
        /// Completes when the job is terminal or after <paramref name="seconds"/>, returning the snapshot at that moment.
        /// Waiters are resolved on the main thread; continuations run asynchronously and must not touch Unity APIs.
        /// </summary>
        internal static Task<CladJob> WaitFor(CladJob submitted, double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0 || seconds > MaxWaitSeconds)
                throw new ArgumentException("wait must be from 0 to " + MaxWaitSeconds + " seconds.");
            if (seconds == 0 || submitted == null || submitted.State != "running" || Current == null || Current.Id != submitted.Id)
                return Task.FromResult(submitted);
            var waiter = new Waiter { Job = Current, Deadline = EditorApplication.timeSinceStartup + seconds,
                Source = new TaskCompletionSource<CladJob>(TaskCreationOptions.RunContinuationsAsynchronously) };
            Waiters.Add(waiter);
            return waiter.Source.Task;
        }

        private static void ResolveWaiters()
        {
            if (Waiters.Count == 0) return;
            double now = EditorApplication.timeSinceStartup;
            for (int i = Waiters.Count - 1; i >= 0; i--)
            {
                var waiter = Waiters[i];
                if (waiter.Job.State == "running" && waiter.Job == Current && now < waiter.Deadline) continue;
                Waiters.RemoveAt(i);
                waiter.Source.TrySetResult(Snapshot(waiter.Job));
            }
        }

        internal static CladJob Start(CladSequence sequence)
        {
            CladSession.RequireActive();
            if (Running) throw new InvalidOperationException("A CLAD job is already running. Poll clad_job or call clad_cancel first.");
            sequence.Validate();
            CladReports.Begin();
            Current = new CladJob
            {
                Id = Guid.NewGuid().ToString("N"), Name = sequence.Name, State = "running",
                TotalSteps = sequence.Steps.Length * sequence.Repeat, TimeoutSeconds = sequence.TimeoutSeconds,
                StartedUtc = DateTime.UtcNow.ToString("O"), Sequence = sequence
            };
            deadline = EditorApplication.timeSinceStartup + sequence.TimeoutSeconds;
            frame = Time.frameCount;
            Stack.Push(Run(sequence));
            return Snapshot();
        }

        internal static CladJob Snapshot() => Snapshot(Current);

        private static CladJob Snapshot(CladJob job)
        {
            if (job == null) return null;
            var snapshot = new CladJob
            {
                Id = job.Id, Name = job.Name, State = job.State,
                CompletedSteps = job.CompletedSteps, TotalSteps = job.TotalSteps,
                Error = job.Error, ErrorDetails = job.ErrorDetails, TimeoutSeconds = job.TimeoutSeconds,
                StartedUtc = job.StartedUtc, FinishedUtc = job.FinishedUtc, RepeatIndex = job.RepeatIndex,
                StepIndex = job.StepIndex, Step = job.Step, Sequence = job.Sequence, Evidence = job.Evidence,
                ReportPath = job.ReportPath, ReportError = job.ReportError
            };
            snapshot.Results.AddRange(job.Results);
            return snapshot;
        }

        private static void Tick()
        {
            ResolveWaiters();
            if (!Running) return;
            try
            {
                if (EditorApplication.timeSinceStartup >= deadline) throw new TimeoutException("CLAD job exceeded its wall-clock timeout.");
                CladSession.RequireActive();
                if (frame == Time.frameCount) return;
                frame = Time.frameCount;
                while (Stack.Count > 0)
                {
                    var iterator = Stack.Peek();
                    if (!iterator.MoveNext())
                    {
                        (Stack.Pop() as IDisposable)?.Dispose();
                        continue;
                    }
                    if (iterator.Current is IEnumerator nested) Stack.Push(nested);
                    else return;
                }
                Current.State = "succeeded";
                CladReports.Finish(Current);
                ResolveWaiters();
            }
            catch (Exception exception)
            {
                var policy = Current.Sequence?.OnFailure ?? CladFailurePolicy.EndSession;
                Fail(exception);
                if (policy == CladFailurePolicy.Release && CladSession.Active) CladSession.ReleaseHands();
                else CladSession.Stop();
                Debug.LogError("MRTKCLAD job failed: " + Current.Error);
            }
        }

        internal static void Fail(Exception exception)
        {
            if (!Running) return;
            Current.ErrorDetails = exception.ToString();
            Current.Evidence = CladReports.Capture(Current, exception);
            Abort(exception.GetBaseException().Message, "failed");
        }

        internal static void Abort(string reason, string state = "cancelled")
        {
            if (!Running) return;
            Current.State = state;
            Current.Error = reason;
            while (Stack.Count > 0) (Stack.Pop() as IDisposable)?.Dispose();
            CladReports.Finish(Current);
            ResolveWaiters();
        }

        private static IEnumerator Run(CladSequence sequence)
        {
            for (int repeat = 0; repeat < sequence.Repeat; repeat++)
                for (int index = 0; index < sequence.Steps.Length; index++)
                {
                    var step = sequence.Steps[index];
                    Current.RepeatIndex = repeat;
                    Current.StepIndex = index;
                    Current.Step = step;
                    artifact = null;
                    try { StepStarting?.Invoke(Current, step); }
                    catch (Exception exception) { Debug.LogException(exception); }
                    yield return Execute(step);
                    try { StepCompleted?.Invoke(Current, step); }
                    catch (Exception exception) { Debug.LogException(exception); }
                    Current.CompletedSteps++;
                    Current.Results.Add(artifact == null
                        ? (object)new { repeat, index, action = step.Action.ToString(), target = step.Target, state = "passed" }
                        : new { repeat, index, action = step.Action.ToString(), target = step.Target, state = "passed", screenshot = artifact });
                }
        }

        private static IEnumerator Execute(CladStep step)
        {
            var hand = CladSession.Hands[(int)step.Hand];
            switch (step.Action)
            {
                case CladAction.Wait:
                    yield return step.Seconds.HasValue ? Seconds(step.Seconds.Value) : Frames(step.Frames);
                    break;
                case CladAction.WaitUntil:
                    yield return CladConditions.Wait(step);
                    break;
                case CladAction.Hand:
                    yield return PoseHand(hand, step.Position, step.Rotation, step.Shape, step.Anchor, step.Tracked, step.Amount, step.Frames);
                    break;
                case CladAction.Hands:
                    yield return CladInteractions.Hands(step);
                    break;
                case CladAction.Scale:
                case CladAction.Rotate:
                    yield return CladInteractions.TwoHand(step);
                    break;
                case CladAction.SetSlider:
                    yield return CladInteractions.SetSlider(step);
                    break;
                case CladAction.Scroll:
                    yield return CladInteractions.Scroll(step);
                    break;
                case CladAction.Screenshot:
                    artifact = CladReports.Screenshot(Path.Combine(CladPaths.Results,
                        Current.Id + "-r" + Current.RepeatIndex + "-s" + Current.StepIndex + ".png"));
                    break;
                case CladAction.PinchAmount:
                    hand.Tracked = true;
                    yield return MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Pinch, step.Frames, step.Amount);
                    break;
                case CladAction.Release:
                    yield return MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Open, step.Frames);
                    break;
                case CladAction.Speech:
                    CladInteractions.Speech(step.Keyword);
                    break;
                case CladAction.Dwell:
                    yield return CladInteractions.Dwell(step);
                    break;
                case CladAction.Grab:
                    yield return CladInteractions.Grab(step, step.Position?.Value());
                    break;
                case CladAction.Drag:
                    yield return CladInteractions.Drag(step);
                    break;
                case CladAction.HideHand:
                    hand.Tracked = false;
                    hand.Amount = 0;
                    break;
                case CladAction.AimHand:
                    hand.Anchor = CladAnchor.Device;
                    hand.Tracked = true;
                    yield return MoveHand(hand, hand.Pose.position, Look(hand.Pose.position, CladScene.Find(step.Target).transform.position), hand.Shape, step.Frames);
                    break;
                case CladAction.Pinch:
                    hand.Tracked = true;
                    yield return MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Pinch, step.Frames);
                    yield return Frames(step.SettleFrames);
                    yield return MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Open, step.Frames);
                    break;
                case CladAction.Camera:
                case CladAction.MoveCamera:
                case CladAction.LookAt:
                    var start = CladSession.Head;
                    var position = step.Action == CladAction.MoveCamera ? start.position + start.rotation * (step.Position?.Value() ?? Vector3.zero)
                        : step.Position?.Value() ?? start.position;
                    Quaternion rotation;
                    if (step.Action == CladAction.LookAt)
                    {
                        Vector3 focus = CladScene.Find(step.Target).transform.position;
                        if (step.ViewDistance.HasValue) position = ViewPoint(start, focus, step.ViewDistance.Value, step.ViewHeight ?? 0);
                        rotation = Look(position, focus);
                    }
                    else if (step.Rotation == null) rotation = start.rotation;
                    else if (step.Action == CladAction.MoveCamera)
                    {
                        Vector3 turn = step.Rotation.Value();
                        rotation = Quaternion.AngleAxis(turn.y, Vector3.up) * start.rotation * Quaternion.Euler(turn.x, 0, turn.z);
                    }
                    else rotation = Quaternion.Euler(step.Rotation.Value());
                    for (int i = 1; i <= step.Frames; i++)
                    {
                        float t = i / (float)step.Frames;
                        CladSession.Head = new Pose(Vector3.Lerp(start.position, position, t), Quaternion.Slerp(start.rotation, rotation, t));
                        yield return null;
                    }
                    break;
                case CladAction.Gaze:
                    CladSession.EyeTracked = step.Tracked ?? true;
                    if (step.FollowHead == true) CladSession.EyesFollowHead = true;
                    else if (CladSession.EyeTracked && (step.Position != null || !string.IsNullOrWhiteSpace(step.Target)))
                    {
                        Vector3 point = string.IsNullOrWhiteSpace(step.Target) ? step.Position.Value() : CladScene.Find(step.Target).transform.position;
                        var eyeStart = CladSession.EyesFollowHead ? CladSession.Head : CladSession.Eyes;
                        var eyeEnd = Look(CladSession.Head.position, point);
                        CladSession.EyesFollowHead = false;
                        for (int i = 1; i <= step.Frames; i++)
                        {
                            CladSession.Eyes = new Pose(CladSession.Head.position, Quaternion.Slerp(eyeStart.rotation, eyeEnd, i / (float)step.Frames));
                            yield return null;
                        }
                    }
                    break;
                case CladAction.Poke:
                    yield return Poke(step, hand);
                    break;
                case CladAction.Assert:
                    CladScene.Assert(step);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(step.Action));
            }
            yield return Frames(step.SettleFrames);
        }

        /// <summary>A point <paramref name="distance"/> in front of <paramref name="focus"/>, approached horizontally from the head.</summary>
        private static Vector3 ViewPoint(Pose head, Vector3 focus, float distance, float height)
        {
            Vector3 toward = Vector3.ProjectOnPlane(focus - head.position, Vector3.up);
            if (toward.sqrMagnitude < 0.000001f) toward = Vector3.ProjectOnPlane(head.rotation * Vector3.forward, Vector3.up);
            if (toward.sqrMagnitude < 0.000001f) toward = Vector3.forward;
            return focus - toward.normalized * distance + Vector3.up * height;
        }

        private static IEnumerator Poke(CladStep step, CladSession.HandState hand)
        {
            var button = CladScene.Interactable<PressableButton>(step.Target);
            if (button == null || !button.isActiveAndEnabled)
                throw new InvalidOperationException("Poke requires an active PressableButton on the exact target, or on the one button beside a text: label.");
            var target = button.gameObject;
            int clicksBefore = CladScene.Clicks(button);
            Vector3 front = CladScene.ButtonPoint(button, button.StartPushPlane);
            Vector3 back = CladScene.ButtonPoint(button, button.EndPushPlane);
            Vector3 approach = front - target.transform.forward * step.Distance;
            Vector3 press = back + target.transform.forward * 0.003f;
            var rotation = Quaternion.LookRotation(target.transform.forward, target.transform.up);
            hand.Tracked = false;
            hand.Anchor = CladAnchor.IndexFinger;
            hand.Pose = new Pose(approach, rotation);
            hand.Shape = HandshapeId.Poke;
            hand.Amount = 0;
            yield return Frames(step.SettleFrames);
            hand.Tracked = true;
            yield return Frames(step.SettleFrames + 2);
            yield return MoveHand(hand, approach, rotation, HandshapeId.Poke, step.Frames);
            yield return MoveHand(hand, press, rotation, HandshapeId.Poke, step.Frames);
            yield return Frames(step.SettleFrames);
            yield return MoveHand(hand, approach, rotation, HandshapeId.Poke, step.Frames);
            yield return Frames(step.SettleFrames);
            int clicks = CladScene.Clicks(button) - clicksBefore;
            if (clicks != 1)
                throw new InvalidOperationException($"Poke of {step.Target} produced {clicks} OnClicked events; expected exactly 1. Check rig, colliders, interaction layers and button orientation.");
        }

        /// <summary>
        /// Moves a hand while keeping omitted state: anchor and shape persist, an omitted shape also keeps a partial pinch,
        /// and an omitted tracking state means tracked.
        /// </summary>
        internal static IEnumerator PoseHand(CladSession.HandState hand, CladVector position, CladVector rotation, HandshapeId? shape,
            CladAnchor? anchor, bool? tracked, float? amount, int frames)
        {
            var endShape = shape ?? hand.Shape;
            CladStep.ValidateAmount(amount, endShape);
            hand.Tracked = tracked ?? true;
            if (anchor.HasValue) hand.Anchor = anchor.Value;
            return MoveHand(hand, position?.Value() ?? hand.Pose.position, rotation == null ? hand.Pose.rotation : Quaternion.Euler(rotation.Value()),
                endShape, frames, amount ?? (shape.HasValue ? (float?)null : hand.Amount));
        }

        internal static IEnumerator MoveHand(CladSession.HandState hand, Vector3 position, Quaternion rotation, HandshapeId shape, int frames, float? targetAmount = null)
        {
            var start = hand.Pose;
            float amount = hand.Amount;
            float endAmount = targetAmount ?? (shape == HandshapeId.Pinch || shape == HandshapeId.PinchSteadyWrist || shape == HandshapeId.Grab ? 1 : 0);
            // Preserve the selection shape during release so the trigger can interpolate all the way to zero.
            var selectionShape = endAmount == 0 && amount > 0 ? hand.Shape : shape;
            hand.Shape = selectionShape;
            for (int i = 1; i <= frames; i++)
            {
                float t = i / (float)frames;
                hand.Pose = new Pose(Vector3.Lerp(start.position, position, t), Quaternion.Slerp(start.rotation, rotation, t));
                hand.Amount = Mathf.Lerp(amount, endAmount, t);
                yield return null;
            }
            hand.Shape = shape;
        }

        internal static Quaternion Look(Vector3 origin, Vector3 target)
        {
            if ((target - origin).sqrMagnitude < 0.000001f) throw new ArgumentException("Look target coincides with the gaze or hand origin.");
            return Quaternion.LookRotation(target - origin, Vector3.up);
        }

        internal static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        internal static IEnumerator Seconds(float duration)
        {
            double end = Time.timeAsDouble + duration;
            while (Time.timeAsDouble < end) yield return null;
        }
    }
}
