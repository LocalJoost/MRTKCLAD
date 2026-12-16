using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using MixedReality.Toolkit.UX.Experimental;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;

namespace LocalJoost.MRTKCLAD
{
    internal static class CladInteractions
    {
        internal static void Speech(string keyword)
        {
            var subsystem = XRSubsystemHelpers.KeywordRecognitionSubsystem;
            if (subsystem == null || !subsystem.running)
                throw new InvalidOperationException("Speech requires a running MRTK KeywordRecognitionSubsystem. CLAD does not enable a microphone or replace your speech provider.");
            var matches = subsystem.GetAllKeywords().Where(pair => string.Equals(pair.Key, keyword, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("Speech requires exactly one registered keyword matching '" + keyword + "'. Inspect clad_status for registered keywords.");
            // Inject at the recognition boundary, preserving SpeechInteractor focus and selection rules.
            matches[0].Value.Invoke();
        }

        internal static IEnumerator Hands(CladStep step)
        {
            var moves = new List<IEnumerator>();
            if (step.Left != null) moves.Add(Prepare(CladSession.Hands[0], step.Left, step.Frames));
            if (step.Right != null) moves.Add(Prepare(CladSession.Hands[1], step.Right, step.Frames));
            return Parallel(moves.ToArray());
        }

        /// <summary>Advances frame-based hand moves in lockstep so both hands update in the same input frame.</summary>
        internal static IEnumerator Parallel(params IEnumerator[] moves)
        {
            try
            {
                while (true)
                {
                    bool advanced = false;
                    foreach (var move in moves) advanced |= move.MoveNext();
                    if (!advanced) break;
                    yield return null;
                }
            }
            finally
            {
                foreach (var move in moves) (move as IDisposable)?.Dispose();
            }
        }

        private static IEnumerator Prepare(CladSession.HandState hand, CladHandInput input, int frames)
        {
            return CladRunner.PoseHand(hand, input.Position, input.Rotation, input.Shape, input.Anchor, input.Tracked, input.Amount, frames);
        }

        private static StatefulInteractable Target(string name)
        {
            var target = CladScene.Interactable<StatefulInteractable>(name);
            if (target == null || !target.isActiveAndEnabled)
                throw new InvalidOperationException("Interaction requires an active StatefulInteractable on the exact target: " + name);
            return target;
        }

        private static bool GrabSelected(StatefulInteractable target, CladHand hand)
        {
            return target.interactorsSelecting.Any(interactor => interactor is IGrabInteractor && CladCompat.IsHand(interactor, hand));
        }

        internal static IEnumerator Grab(CladStep step, Vector3? contact = null)
        {
            var target = Target(step.Target);
            var hand = CladSession.Hands[(int)step.Hand];
            yield return Reach(target, step, contact ?? CladDiscovery.Contact(target.gameObject, CladSession.Head.position));
            yield return CladRunner.MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Pinch, step.Frames);
            yield return CladRunner.Frames(step.SettleFrames);
            if (target == null || !GrabSelected(target, step.Hand))
                throw new InvalidOperationException("MRTK did not allow the requested hand to grab " + step.Target + ". Check interaction layers, selection mode and constraints.");
        }

        /// <summary>Bring an open hand to the contact point until the target is near-hovered, without pinching.</summary>
        private static IEnumerator Reach(StatefulInteractable target, CladStep step, Vector3 point)
        {
            var hand = CladSession.Hands[(int)step.Hand];
            if (CladScene.Objects().Select(o => o.GetComponent<StatefulInteractable>()).Any(other => other != null && GrabSelected(other, step.Hand)))
                throw new InvalidOperationException("This hand already grabs an object. Use Hand/Hands to move it or Release first.");
            var rotation = step.Rotation == null ? hand.Pose.rotation : Quaternion.Euler(step.Rotation.Value());
            // Appear between the head and the contact, like Poke, so the hand never sweeps through other interactables on its way.
            Vector3 toHead = CladSession.Head.position - point;
            Vector3 approach = point + (toHead.sqrMagnitude > 0.000001f ? toHead.normalized : -(CladSession.Head.rotation * Vector3.forward)) * step.Distance;
            hand.Tracked = false;
            hand.Anchor = CladAnchor.Grab;
            hand.Pose = new Pose(approach, rotation);
            hand.Shape = HandshapeId.Open;
            hand.Amount = 0;
            yield return CladRunner.Frames(step.SettleFrames);
            hand.Tracked = true;
            yield return CladRunner.Frames(step.SettleFrames + 2);
            yield return CladRunner.MoveHand(hand, point, rotation, HandshapeId.Open, step.Frames);
            // Near interaction includes physics-backed target discovery, even in uncapped editor frames.
            yield return CladRunner.Seconds(Time.fixedDeltaTime);
            yield return CladRunner.Frames(step.SettleFrames);
            if (target == null || !target.interactorsHovering.Any(interactor => interactor is IGrabInteractor && CladCompat.IsHand(interactor, step.Hand)))
                throw new InvalidOperationException("Grab target is not near-hovered by the requested hand. Supply a contact position on or within 4 cm of its collider: " + step.Target);
        }

        internal static IEnumerator Drag(CladStep step)
        {
            var target = Target(step.Target);
            var manipulation = target.GetComponent<ObjectManipulator>();
            var host = manipulation == null ? target.transform : manipulation.HostTransform;
            if (host == null || !host.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Drag requires an active manipulation host: " + step.Target);
            var initialEuler = host.eulerAngles;
            var desiredRotation = step.Rotation ?? new CladVector { X = initialEuler.x, Y = initialEuler.y, Z = initialEuler.z };
            yield return Grab(new CladStep { Target = step.Target, Hand = step.Hand, Frames = step.Frames, SettleFrames = step.SettleFrames, Distance = step.Distance });
            if (host == null || !host.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Manipulation host disappeared while acquiring Drag: " + step.Target);
            if (manipulation != null && manipulation.SmoothingNear) yield return Rest(host, step);
            var hand = CladSession.Hands[(int)step.Hand];
            Vector3 startPosition = host.position;
            Quaternion delta = Quaternion.Euler(desiredRotation.Value()) * Quaternion.Inverse(host.rotation);
            Vector3 destination = step.Position.Value() + delta * (hand.Pose.position - startPosition);
            yield return CladRunner.MoveHand(hand, destination, delta * hand.Pose.rotation, HandshapeId.Pinch, step.Frames);
            yield return CladRunner.Frames(step.SettleFrames);
            yield return CladConditions.Wait(new CladStep { Target = step.Target, Position = step.Position, Rotation = desiredRotation,
                Tolerance = step.Tolerance, AngleTolerance = step.AngleTolerance, TimeoutSeconds = step.TimeoutSeconds,
                StableSeconds = Math.Max(0.05f, step.StableSeconds) }, host);
            if (target == null || !GrabSelected(target, step.Hand))
                throw new InvalidOperationException("The hand lost its grab during Drag: " + step.Target);
            // Release the trigger in one input frame: interpolating recorded palm shapes would add a new manipulation after reaching the requested pose.
            yield return CladRunner.MoveHand(hand, hand.Pose.position, hand.Pose.rotation, HandshapeId.Open, 1);
            yield return CladRunner.Frames(step.SettleFrames);
            if (target == null || GrabSelected(target, step.Hand))
                throw new InvalidOperationException("Drag did not release the target: " + step.Target);
            yield return CladConditions.Wait(new CladStep { Target = step.Target, Position = step.Position, Rotation = desiredRotation,
                Tolerance = step.Tolerance, AngleTolerance = step.AngleTolerance, TimeoutSeconds = step.TimeoutSeconds,
                StableSeconds = step.StableSeconds }, host);
        }

        private static IEnumerator Rest(Transform host, CladStep step)
        {
            double deadline = EditorApplication.timeSinceStartup + step.TimeoutSeconds;
            double stable = EditorApplication.timeSinceStartup;
            var position = host.position;
            var rotation = host.rotation;
            while (true)
            {
                yield return null;
                if (host == null || !host.gameObject.activeInHierarchy) throw new InvalidOperationException("Manipulation host disappeared.");
                double now = EditorApplication.timeSinceStartup;
                if (Vector3.Distance(position, host.position) > step.Tolerance * 0.1f || Quaternion.Angle(rotation, host.rotation) > step.AngleTolerance * 0.1f)
                {
                    stable = now;
                    position = host.position;
                    rotation = host.rotation;
                }
                if (now - stable >= Math.Max(0.1, step.StableSeconds)) yield break;
                if (now >= deadline) throw new TimeoutException("Manipulation smoothing did not settle. Check physics/constraints and tolerances.");
            }
        }

        internal static IEnumerator Dwell(CladStep step)
        {
            var target = Target(step.Target);
            if (!target.UseGazeDwell)
                throw new InvalidOperationException("Dwell requires UseGazeDwell on the target and an InteractorDwellManager on the gaze interactor. For custom gaze timers use Gaze and Wait.");
            var clicks = CladScene.ClickCounter(target);
            int before = clicks();
            using (new EyeScope())
            {
                CladSession.EyeTracked = true;
                CladSession.EyesFollowHead = false;
                // MRTK dwells once per gaze hover: eyes already resting on the target must leave it first.
                double away = Time.timeAsDouble + 1;
                while ((bool)target.IsGazeHovered && Time.timeAsDouble < away)
                {
                    CladSession.Eyes = new Pose(CladSession.Head.position, Quaternion.LookRotation(Vector3.down, Vector3.forward));
                    yield return null;
                }
                if ((bool)target.IsGazeHovered)
                    throw new InvalidOperationException("Dwell could not look away from the target to start a new gaze hover: " + step.Target);
                double end = Time.timeAsDouble + (step.Seconds ?? 3);
                while (Time.timeAsDouble < end)
                {
                    if (target == null || !target.isActiveAndEnabled)
                    {
                        if (clicks() - before == 1) break;
                        throw new InvalidOperationException("Dwell target disappeared or was disabled before a click: " + step.Target);
                    }
                    Vector3 direction = target.transform.position - CladSession.Head.position;
                    if (direction.sqrMagnitude < 0.000001f)
                        throw new InvalidOperationException("Dwell target coincides with the eye origin.");
                    CladSession.Eyes = new Pose(CladSession.Head.position, Quaternion.LookRotation(direction, Vector3.up));
                    yield return null;
                }
            }
            if (clicks() - before != 1)
                throw new InvalidOperationException("Dwell expected exactly one MRTK click. Check gaze hover, dwell configuration, and seconds: " + step.Target);
        }

        /// <summary>Restores eye tracking state and mode after an action that temporarily steers the eyes.</summary>
        private sealed class EyeScope : IDisposable
        {
            private readonly bool tracked = CladSession.EyeTracked;
            private readonly bool followHead = CladSession.EyesFollowHead;
            private readonly Pose eyes = CladSession.Eyes;

            public void Dispose()
            {
                CladSession.EyeTracked = tracked;
                CladSession.EyesFollowHead = followHead;
                CladSession.Eyes = eyes;
            }
        }

        private static IEnumerator Converge(CladStep expectation, Transform host, StatefulInteractable target, params CladHand[] hands)
        {
            yield return CladConditions.Wait(expectation, host);
            if (target == null || hands.Any(h => !GrabSelected(target, h)))
                throw new InvalidOperationException("A hand lost its grab before reaching the requested state: " + expectation.Target);
        }

        private static IEnumerator ReleaseTrigger(params CladHand[] hands)
        {
            // One input frame, as in Drag: interpolating palm shapes while released would add a new manipulation.
            return Parallel(hands.Select(h => CladRunner.MoveHand(CladSession.Hands[(int)h], CladSession.Hands[(int)h].Pose.position,
                CladSession.Hands[(int)h].Pose.rotation, HandshapeId.Open, 1)).ToArray());
        }

        /// <summary>Two-hand Scale (factor) or Rotate (yaw degrees) through real near grabs on an ObjectManipulator.</summary>
        internal static IEnumerator TwoHand(CladStep step)
        {
            var target = Target(step.Target);
            var manipulation = target.GetComponent<ObjectManipulator>();
            if (manipulation == null) throw new InvalidOperationException(step.Action + " requires an ObjectManipulator on the target: " + step.Target);
            var host = manipulation.HostTransform;
            var collider = CladDiscovery.PrimaryCollider(target.gameObject);
            Vector3 right = SideAxis(collider.transform, CladSession.Head.rotation * Vector3.right);
            // Each hand pinches just outside the side it approaches, so neither disappears into the object.
            Vector3 left = CladDiscovery.Surface(collider, -right);
            Vector3 rightContact = CladDiscovery.Surface(collider, right);
            if (Vector3.Distance(left, rightContact) - 2 * CladDiscovery.GrabClearance < 0.02f)
                throw new InvalidOperationException(step.Action + " needs a collider at least 2 cm wide across the view: " + step.Target);
            // The requested change is relative to the pose before grabbing, so any drift while acquiring fails the step.
            var startScale = host.localScale;
            var startRotation = host.rotation;
            yield return Reach(target, new CladStep { Target = step.Target, Hand = CladHand.Left, Frames = step.Frames, SettleFrames = step.SettleFrames, Distance = step.Distance }, left);
            yield return Reach(target, new CladStep { Target = step.Target, Hand = CladHand.Right, Frames = step.Frames, SettleFrames = step.SettleFrames, Distance = step.Distance }, rightContact);
            var hands = CladSession.Hands;
            // Close both pinches in the same frames: MRTK enters two-hand mode directly, so the one-hand grip rotation never turns the object.
            yield return Parallel(hands.Select(h => CladRunner.MoveHand(h, h.Pose.position, h.Pose.rotation, HandshapeId.Pinch, step.Frames)).ToArray());
            yield return CladRunner.Frames(step.SettleFrames);
            if (target == null || !GrabSelected(target, CladHand.Left) || !GrabSelected(target, CladHand.Right))
                throw new InvalidOperationException("MRTK did not allow both hands to grab " + step.Target + ". Check selection mode (Multiple) and two-hand manipulation types.");
            yield return Rest(host, step);
            Vector3 middle = (hands[0].Pose.position + hands[1].Pose.position) * 0.5f;
            var turn = Quaternion.identity;
            float factor = 1;
            if (step.Action == CladAction.Scale) factor = step.Factor.Value;
            else turn = Quaternion.AngleAxis(step.Degrees.Value, Vector3.up);
            var scale = startScale * factor;
            var euler = (turn * startRotation).eulerAngles;
            var expectation = new CladStep { Target = step.Target, Tolerance = step.Tolerance, AngleTolerance = step.AngleTolerance,
                TimeoutSeconds = step.TimeoutSeconds, StableSeconds = Math.Max(0.05f, step.StableSeconds),
                Scale = new CladVector { X = scale.x, Y = scale.y, Z = scale.z },
                Rotation = new CladVector { X = euler.x, Y = euler.y, Z = euler.z } };
            yield return Parallel(hands.Select(h => CladRunner.MoveHand(h, middle + turn * (h.Pose.position - middle) * factor,
                turn * h.Pose.rotation, HandshapeId.Pinch, step.Frames)).ToArray());
            yield return CladRunner.Frames(step.SettleFrames);
            yield return Converge(expectation, host, target, CladHand.Left, CladHand.Right);
            yield return ReleaseTrigger(CladHand.Left, CladHand.Right);
            yield return CladRunner.Frames(step.SettleFrames);
            expectation.StableSeconds = step.StableSeconds;
            yield return CladConditions.Wait(expectation, host);
        }

        /// <summary>
        /// The collider axis closest to the head's right, pointing right. Pinching the centres of those faces keeps
        /// the hands off the edges and corners of a turned object, where bounds control handles sit.
        /// </summary>
        private static Vector3 SideAxis(Transform frame, Vector3 headRight)
        {
            var axis = new[] { frame.right, frame.up, frame.forward }.OrderByDescending(a => Mathf.Abs(Vector3.Dot(a, headRight))).First();
            return Vector3.Dot(axis, headRight) < 0 ? -axis : axis;
        }

        /// <summary>Near-grab the slider handle and move it along the track to the requested value.</summary>
        internal static IEnumerator SetSlider(CladStep step)
        {
            var target = Target(step.Target);
            var slider = target as Slider ?? target.GetComponent<Slider>();
            if (slider == null || slider.HandleTransform == null) throw new InvalidOperationException("SetSlider requires an MRTK Slider with a handle: " + step.Target);
            float desired = step.SliderValue.Value;
            if (desired < Mathf.Min(slider.MinValue, slider.MaxValue) || desired > Mathf.Max(slider.MinValue, slider.MaxValue))
                throw new ArgumentException($"sliderValue {desired} is outside the slider range {slider.MinValue}-{slider.MaxValue}.");
            float range = slider.MaxValue - slider.MinValue;
            float desiredNormalized = range == 0 ? 0 : (desired - slider.MinValue) / range;
            yield return Grab(new CladStep { Target = step.Target, Hand = step.Hand, Frames = step.Frames, SettleFrames = step.SettleFrames, Distance = step.Distance },
                slider.HandleTransform.position);
            var hand = CladSession.Hands[(int)step.Hand];
            var expectation = new CladStep { Target = step.Target, SliderValue = desired, Tolerance = step.Tolerance,
                TimeoutSeconds = step.TimeoutSeconds, StableSeconds = Math.Max(0.05f, step.StableSeconds) };
            // MRTK maps attach-point movement along the track linearly; correct small residuals while still holding.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (slider == null || !GrabSelected(slider, step.Hand)) throw new InvalidOperationException("The hand lost the slider: " + step.Target);
                float error = desiredNormalized - slider.NormalizedValue;
                if (Mathf.Abs(error * range) <= step.Tolerance * 0.5f) break;
                yield return CladRunner.MoveHand(hand, hand.Pose.position + slider.SliderTrackDirection * error, hand.Pose.rotation, HandshapeId.Pinch, step.Frames);
                yield return CladRunner.Frames(step.SettleFrames);
            }
            yield return Converge(expectation, null, slider, step.Hand);
            yield return ReleaseTrigger(step.Hand);
            yield return CladRunner.Frames(step.SettleFrames);
            expectation.StableSeconds = step.StableSeconds;
            yield return CladConditions.Wait(expectation);
        }

        /// <summary>Far-ray scroll of an MRTK Scrollable: pinch on the panel, move the ray in the panel plane, release while still.</summary>
        internal static IEnumerator Scroll(CladStep step)
        {
            var target = CladScene.Find(step.Target);
            var scrollable = target.GetComponent<Scrollable>() ?? target.GetComponentInParent<Scrollable>();
            var rect = scrollable == null ? null : scrollable.ScrollRect;
            if (scrollable == null || !scrollable.isActiveAndEnabled || rect == null || rect.content == null || rect.viewport == null)
                throw new InvalidOperationException("Scroll requires an active MRTK Scrollable with a ScrollRect content and viewport: " + step.Target);
            var hand = CladSession.Hands[(int)step.Hand];
            Vector2 desired = new Vector2(step.ScrollPosition.X, step.ScrollPosition.Y);
            Vector3 aimPoint = rect.viewport.TransformPoint(rect.viewport.rect.center);
            using (new EyeScope())
            {
                CladSession.EyeTracked = true;
                CladSession.EyesFollowHead = false;
                CladSession.Eyes = new Pose(CladSession.Head.position, CladRunner.Look(CladSession.Head.position, aimPoint));
                Vector3 origin = CladSession.Head.position + CladSession.Head.rotation * new Vector3(step.Hand == CladHand.Left ? -0.08f : 0.08f, -0.03f, 0.3f);
                hand.Tracked = false;
                hand.Anchor = CladAnchor.Device;
                hand.Pose = new Pose(origin, CladRunner.Look(origin, aimPoint));
                hand.Shape = HandshapeId.Open;
                hand.Amount = 0;
                yield return CladRunner.Frames(step.SettleFrames);
                hand.Tracked = true;
                yield return CladRunner.Frames(step.SettleFrames + 2);
                yield return CladRunner.Seconds(Time.fixedDeltaTime);
                yield return CladRunner.MoveHand(hand, origin, hand.Pose.rotation, HandshapeId.Pinch, step.Frames, 1);
                IXRInteractor interactor;
                double deadline = EditorApplication.timeSinceStartup + step.TimeoutSeconds;
                while ((interactor = scrollable.ScrollingInteractor) == null || !CladCompat.IsHand(interactor, step.Hand))
                {
                    if (EditorApplication.timeSinceStartup >= deadline || scrollable == null)
                        throw new InvalidOperationException("The far ray of the requested hand did not start scrolling. Check that the list is in view, unobstructed and accepts ray selection: " + step.Target);
                    yield return null;
                }
                yield return CladRunner.Seconds(0.1f);
                Vector2 range = rect.content.rect.size - rect.viewport.rect.size;
                Vector3 Plane(Vector2 normalizedDelta) => rect.transform.TransformVector(new Vector3(
                    range.x > 0 ? -normalizedDelta.x * range.x : 0, range.y > 0 ? -normalizedDelta.y * range.y : 0, 0));
                // Scrollable ignores movement inside its dead zone and cancels a child (list button) selection only past its cancel distance.
                // Cross both first along an axis that does not scroll, or away from the goal, so the release never clicks a list item.
                Vector3 toGoal = Plane(desired - rect.normalizedPosition);
                Vector3 away = range.x <= 0 ? rect.transform.right.normalized : range.y <= 0 ? rect.transform.up.normalized
                    : toGoal.sqrMagnitude > 0.000001f ? -toGoal.normalized : rect.transform.up.normalized;
                yield return Aim(hand, interactor, scrollable, away * Mathf.Max(scrollable.DeadZone, scrollable.CancelSelectDistance) * 1.2f, step.Frames);
                // The ray turn does not map 1:1 onto content movement (ray pivot, dead zone), so measure the response per axis and correct for it.
                Vector2 gain = Vector2.one, requested = Vector2.zero, before = rect.normalizedPosition;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    yield return Still(rect, step);
                    Vector2 achieved = rect.normalizedPosition - before;
                    if (Mathf.Abs(requested.x) > 0.01f) gain.x = Mathf.Clamp(achieved.x / requested.x, 0.25f, 4f);
                    if (Mathf.Abs(requested.y) > 0.01f) gain.y = Mathf.Clamp(achieved.y / requested.y, 0.25f, 4f);
                    Vector2 error = desired - rect.normalizedPosition;
                    if (range.x <= 0) error.x = 0;
                    if (range.y <= 0) error.y = 0;
                    if (error.magnitude <= step.Tolerance * 0.5f) break;
                    requested = new Vector2(error.x / gain.x, error.y / gain.y);
                    before = rect.normalizedPosition;
                    yield return Aim(hand, interactor, scrollable, Plane(requested), step.Frames);
                }
                yield return CladRunner.Seconds(0.1f);
                yield return ReleaseTrigger(step.Hand);
                yield return CladRunner.Frames(step.SettleFrames);
                hand.Tracked = false;
            }
            yield return CladConditions.Wait(new CladStep { Target = step.Target, ScrollPosition = step.ScrollPosition, Tolerance = step.Tolerance,
                TimeoutSeconds = step.TimeoutSeconds, StableSeconds = step.StableSeconds });
        }

        /// <summary>Turns the hand ray so its attach point moves by <paramref name="delta"/> in world space.</summary>
        private static IEnumerator Aim(CladSession.HandState hand, IXRInteractor interactor, Scrollable scrollable, Vector3 delta, int frames)
        {
            if (scrollable == null || scrollable.ScrollingInteractor != interactor)
                throw new InvalidOperationException("The far ray lost the Scrollable while scrolling.");
            var ray = interactor as XRRayInteractor;
            Vector3 origin = ray != null && ray.rayOriginTransform != null ? ray.rayOriginTransform.position : hand.Pose.position;
            Vector3 attach = interactor.GetAttachTransform(scrollable).position;
            var turn = Quaternion.FromToRotation(attach - origin, attach + delta - origin);
            return CladRunner.MoveHand(hand, hand.Pose.position, turn * hand.Pose.rotation, HandshapeId.Pinch, frames, 1);
        }

        private static IEnumerator Still(UnityEngine.UI.ScrollRect rect, CladStep step)
        {
            // Time-based: uncapped editor frames are so short that per-frame deltas of a smoothed scroll look still.
            double deadline = EditorApplication.timeSinceStartup + step.TimeoutSeconds;
            Vector2 anchor = rect.normalizedPosition;
            double since = EditorApplication.timeSinceStartup;
            int frames = 0;
            while (frames < Math.Max(step.SettleFrames, 5) || EditorApplication.timeSinceStartup - since < 0.15)
            {
                yield return null;
                if (rect == null) throw new InvalidOperationException("The ScrollRect disappeared while scrolling.");
                frames++;
                if ((rect.normalizedPosition - anchor).magnitude >= 0.001f)
                {
                    anchor = rect.normalizedPosition;
                    since = EditorApplication.timeSinceStartup;
                    frames = 0;
                }
                if (EditorApplication.timeSinceStartup >= deadline) throw new TimeoutException("Scroll position did not settle.");
            }
        }
    }
}
