using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Input.Simulation;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;

namespace LocalJoost.MRTKCLAD
{
    [InitializeOnLoad]
    internal static class CladSession
    {
        internal sealed class HandState
        {
            public Pose Pose;
            public HandshapeId Shape = HandshapeId.Open;
            public CladAnchor Anchor = CladAnchor.IndexFinger;
            public bool Tracked;
            public float Amount;
        }

        internal static readonly HandState[] Hands = { new HandState(), new HandState() };
        internal static Pose Head;
        internal static Pose Eyes;
        internal static bool EyeTracked = true;
        internal static bool EyesFollowHead = true;
        private static MrtkSimulationAdapter simulation;
        private static InputSimulator[] simulators = Array.Empty<InputSimulator>();
        private static Pose originalCameraPose;
        private static Camera camera;
        private static bool runInBackground;
        private static bool restoreState;
        private static readonly Vector3?[] observedTips = new Vector3?[2];
        private static readonly Vector3?[] observedPalms = new Vector3?[2];
        private static Pose? observedEyes;
        private static bool observedEyeTracked;
        private static int observedFrame;
        internal static bool Active => simulation != null;
        internal static string LastError { get; private set; }

        static CladSession()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
            EditorApplication.quitting += Shutdown;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Shutdown();
            };
        }

        internal static void RequirePlaying()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.isCompiling)
                throw new InvalidOperationException("CLAD requires unpaused Play Mode with compilation complete.");
        }

        internal static void RequireActive()
        {
            RequirePlaying();
            if (!Active) throw new InvalidOperationException("Call clad_start_session first. " + LastError);
        }

        internal static object Start()
        {
            RequirePlaying();
            if (Active) throw new InvalidOperationException("A CLAD session is already active. End it before starting another.");
            var mainCamera = Camera.main;
            if (mainCamera == null || mainCamera.GetComponentInParent<XROrigin>()?.CameraFloorOffsetObject == null)
                throw new InvalidOperationException("The MainCamera must belong to an MRTK XROrigin with a CameraFloorOffsetObject.");
            var origins = UnityEngine.Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None);
            if (origins.Length != 1) throw new InvalidOperationException("CLAD requires exactly one active XR origin.");
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            if (displays.Any(d => d.running))
                throw new InvalidOperationException("Stop the physical XR display before using CLAD simulation.");
            if (InputSystem.settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
                throw new InvalidOperationException("CLAD requires Input System events in Dynamic Update.");
            LastError = null;
            camera = mainCamera;
            originalCameraPose = Head = new Pose(camera.transform.position, camera.transform.rotation);
            Eyes = Head;
            EyesFollowHead = EyeTracked = true;
            runInBackground = Application.runInBackground;
            restoreState = true;
            simulators = UnityEngine.Object.FindObjectsByType<InputSimulator>(FindObjectsSortMode.None).Where(s => s.enabled).ToArray();
            foreach (var simulator in simulators) simulator.enabled = false;
            try
            {
                simulation = new MrtkSimulationAdapter();
                // A TrackedPoseDriver decides once, on its first update, whether its pose is tracked. A rig that started without a
                // head device (no InputSimulator in the scene) would ignore the simulated head for the rest of the Play session,
                // so let it decide again now that the device exists.
                foreach (var driver in camera.GetComponents<UnityEngine.InputSystem.XR.TrackedPoseDriver>())
                    if (driver.enabled)
                    {
                        driver.enabled = false;
                        driver.enabled = true;
                    }
                for (int i = 0; i < Hands.Length; i++)
                {
                    Hands[i].Pose = new Pose(camera.transform.TransformPoint(new Vector3(i == 0 ? -0.15f : 0.15f, -0.1f, 0.5f)), Head.rotation);
                    Hands[i].Tracked = false;
                    Hands[i].Shape = HandshapeId.Open;
                    Hands[i].Anchor = CladAnchor.IndexFinger;
                    Hands[i].Amount = 0;
                }
                Application.runInBackground = true;
                CladScene.ClearWatches();
                CladScene.WatchAll();
                InputSystem.onAfterUpdate += Tick;
            }
            catch
            {
                Stop();
                throw;
            }
            return Status();
        }

        private static void Tick()
        {
            if (!Active || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                if (camera == null) throw new InvalidOperationException("The session camera was destroyed.");
                simulation.SetHead(Head);
                simulation.SetEyes(EyesFollowHead ? Head : new Pose(Head.position, Eyes.rotation), EyeTracked);
                for (int i = 0; i < Hands.Length; i++)
                {
                    var hand = Hands[i];
                    simulation.SetHand(i, hand.Pose, hand.Shape, hand.Anchor, hand.Tracked, hand.Amount);
                    observedTips[i] = ObserveJoint(i, TrackedHandJoint.IndexTip);
                    observedPalms[i] = ObserveJoint(i, TrackedHandJoint.Palm);
                }
                var device = InputSystem.GetDevice<SimulatedEyeGazeDevice>();
                if (device == null) throw new InvalidOperationException("The CLAD eye gaze device is missing.");
                var value = device.pose.ReadValue();
                observedEyes = PlayspaceUtilities.TransformPose(new Pose(value.position, value.rotation));
                observedEyeTracked = value.isTracked;
                observedFrame = Time.frameCount;
            }
            catch (Exception exception)
            {
                LastError = exception.GetBaseException().Message;
                Debug.LogError("MRTKCLAD input simulation failed: " + LastError);
                CladRunner.Fail(new InvalidOperationException("Input simulation failed: " + LastError, exception));
                Stop();
            }
        }

        internal static void Stop(bool restoreManualHead = true)
        {
            InputSystem.onAfterUpdate -= Tick;
            simulation?.Dispose();
            simulation = null;
            observedEyes = null;
            observedFrame = 0;
            for (int i = 0; i < Hands.Length; i++) observedTips[i] = observedPalms[i] = null;
            CladScene.ClearWatches();
            if (camera != null) camera.transform.SetPositionAndRotation(originalCameraPose.position, originalCameraPose.rotation);
            foreach (var simulator in simulators)
                if (simulator != null)
                {
                    simulator.enabled = true;
                    if (restoreManualHead && camera != null && EditorApplication.isPlaying && !EditorApplication.isCompiling)
                        MrtkSimulationAdapter.RestoreManualHead(simulator, originalCameraPose);
                }
            simulators = Array.Empty<InputSimulator>();
            if (restoreState) Application.runInBackground = runInBackground;
            restoreState = false;
            camera = null;
        }

        /// <summary>Opens and hides both simulated hands so a failed or cancelled job leaves nothing grabbed; session and camera stay.</summary>
        internal static void ReleaseHands()
        {
            foreach (var hand in Hands)
            {
                hand.Shape = HandshapeId.Open;
                hand.Amount = 0;
                hand.Tracked = false;
            }
        }

        private static void Shutdown()
        {
            CladRunner.Abort("Play Mode stopped, scripts reloaded or editor closed.");
            Stop(false);
        }

        internal static object Status()
        {
            return new
            {
                active = Active, playing = EditorApplication.isPlaying, paused = EditorApplication.isPaused,
                lastError = LastError,
                speech = new
                {
                    available = XRSubsystemHelpers.KeywordRecognitionSubsystem != null && XRSubsystemHelpers.KeywordRecognitionSubsystem.running,
                    keywords = XRSubsystemHelpers.KeywordRecognitionSubsystem?.GetAllKeywords().Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray() ?? Array.Empty<string>()
                },
                camera = Active ? new { position = CladScene.Vector(Head.position), rotation = CladScene.Vector(Head.rotation.eulerAngles) } : null,
                eyes = Active ? new { mode = EyesFollowHead ? "followHead" : "fixed", tracked = EyeTracked } : null,
                observedCamera = Camera.main == null ? null : new
                {
                    position = CladScene.Vector(Camera.main.transform.position), rotation = CladScene.Vector(Camera.main.transform.eulerAngles)
                },
                observedFrame,
                gaze = observedEyes.HasValue ? new
                {
                    tracked = observedEyeTracked, position = CladScene.Vector(observedEyes.Value.position),
                    forward = CladScene.Vector(observedEyes.Value.forward)
                } : null,
                hands = Active ? Hands.Select((h, i) => new
                {
                    hand = ((CladHand)i).ToString(), tracked = h.Tracked, shape = h.Shape.ToString(), anchor = h.Anchor.ToString(), amount = h.Amount,
                    position = CladScene.Vector(h.Pose.position), rotation = CladScene.Vector(h.Pose.rotation.eulerAngles),
                    observedIndexTip = observedTips[i].HasValue ? CladScene.Vector(observedTips[i].Value) : null,
                    observedPalm = observedPalms[i].HasValue ? CladScene.Vector(observedPalms[i].Value) : null
                }).ToArray() : null,
                job = CladRunner.Snapshot()
            };
        }

        private static Vector3? ObserveJoint(int index, TrackedHandJoint joint)
        {
            var aggregator = XRSubsystemHelpers.HandsAggregator;
            return aggregator != null && aggregator.TryGetJoint(joint, index == 0 ? XRNode.LeftHand : XRNode.RightHand, out var pose)
                ? pose.Position : (Vector3?)null;
        }
    }
}
