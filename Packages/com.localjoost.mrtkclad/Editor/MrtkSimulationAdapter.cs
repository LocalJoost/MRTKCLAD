using System;
using System.Reflection;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using MixedReality.Toolkit.Input.Simulation;
using UnityEngine;
using UnityEngine.XR;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;

namespace LocalJoost.MRTKCLAD
{
    internal sealed class MrtkSimulationAdapter : IDisposable
    {
        private const string Prefix = "MixedReality.Toolkit.Input.Simulation.";
        private readonly object[] controllers = new object[2];
        private readonly object[] controls = new object[2];
        private readonly MethodInfo[] handUpdates = new MethodInfo[3];
        private readonly PropertyInfo[] controlProperties;
        private object head;
        private object eyes;
        private readonly MethodInfo headChange;
        private readonly MethodInfo eyeChange;
        private readonly SyntheticHandsSubsystem hands;
        private readonly HandshapeId[] neutral = new HandshapeId[2];
        private readonly HandshapeId[] selection = new HandshapeId[2];

        public MrtkSimulationAdapter()
        {
            hands = XRSubsystemHelpers.GetFirstRunningSubsystem<SyntheticHandsSubsystem>();
            if (hands == null || XRSubsystemHelpers.HandsAggregator == null)
                throw new InvalidOperationException("MRTK SyntheticHands and HandsAggregator subsystems must be running. Enable them in the active MRTK profile.");

            var bindings = new Bindings();
            handUpdates = bindings.HandUpdates;
            headChange = bindings.HeadChange;
            eyeChange = bindings.EyeChange;
            controlProperties = bindings.ControlProperties;

            for (int i = 0; i < 2; i++)
            {
                var node = i == 0 ? XRNode.LeftHand : XRNode.RightHand;
                neutral[i] = hands.GetNeutralHandshape(node);
                selection[i] = hands.GetSelectionHandshape(node);
            }
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    controls[i] = Activator.CreateInstance(bindings.ControlsType);
                    controllers[i] = bindings.ControllerConstructor.Invoke(new object[] { i == 0 ? Handedness.Left : Handedness.Right,
                        new ControllerSimulationSettings(), Vector3.zero, 0.01f });
                }
                head = Activator.CreateInstance(bindings.HeadType);
                eyes = Activator.CreateInstance(bindings.EyesType);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static void ValidateCompatibility() { _ = new Bindings(); }

        private sealed class Bindings
        {
            internal readonly Type ControlsType, HeadType, EyesType;
            internal readonly ConstructorInfo ControllerConstructor;
            internal readonly MethodInfo[] HandUpdates = new MethodInfo[3];
            internal readonly MethodInfo HeadChange, EyeChange;
            internal readonly PropertyInfo[] ControlProperties;

            internal Bindings()
            {
                // MRTK's simulation classes are internal. Inspect signatures without creating devices.
                var assembly = typeof(InputSimulator).Assembly;
                var controller = assembly.GetType(Prefix + "SimulatedController", true);
                ControlsType = assembly.GetType(Prefix + "ControllerControls", true);
                HeadType = assembly.GetType(Prefix + "SimulatedHMD", true);
                EyesType = assembly.GetType(Prefix + "SimulatedEyeGaze", true);
                ControllerConstructor = controller.GetConstructor(new[] { typeof(Handedness), typeof(ControllerSimulationSettings), typeof(Vector3), typeof(float) })
                    ?? throw new MissingMethodException(controller.FullName, ".ctor");
                foreach (var type in new[] { ControlsType, HeadType, EyesType })
                    if (type.GetConstructor(Type.EmptyTypes) == null) throw new MissingMethodException(type.FullName, ".ctor()");
                foreach (var type in new[] { controller, HeadType, EyesType })
                    if (!typeof(IDisposable).IsAssignableFrom(type)) throw new InvalidOperationException(type.FullName + " no longer supports device cleanup.");
                var args = new[] { typeof(Pose), ControlsType, typeof(ControllerRotationMode), typeof(bool) };
                HandUpdates[0] = Method(controller, "UpdateAbsolute", args);
                HandUpdates[1] = Method(controller, "UpdateAbsoluteWithPokeAnchor", args);
                HandUpdates[2] = Method(controller, "UpdateAbsoluteWithGrabAnchor", args);
                HeadChange = Method(HeadType, "Change", typeof(Vector3), typeof(Quaternion));
                EyeChange = Method(EyesType, "Change", typeof(bool), typeof(Vector3), typeof(Quaternion));
                string[] names = { "IsTracked", "TrackingState", "TriggerAxis", "TriggerButton", "GripAxis", "GripButton" };
                Type[] types = { typeof(bool), typeof(InputTrackingState), typeof(float), typeof(bool), typeof(float), typeof(bool) };
                ControlProperties = new PropertyInfo[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    var property = ControlsType.GetProperty(names[i]) ?? throw new MissingMemberException(ControlsType.FullName, names[i]);
                    if (property.PropertyType != types[i] || property.SetMethod == null)
                        throw new InvalidOperationException("Incompatible simulation control: " + names[i]);
                    ControlProperties[i] = property;
                }
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                if (typeof(InputSimulator).GetMethod("EnableSimulatedHMD", flags, null, Type.EmptyTypes, null) == null ||
                    typeof(InputSimulator).GetField("simulatedHMD", flags)?.FieldType != HeadType)
                    throw new MissingMemberException("MRTK manual HMD restoration API has changed.");
            }
        }

        private static MethodInfo Method(Type type, string name, params Type[] args)
        {
            var method = type.GetMethod(name, args) ?? throw new MissingMethodException(type.FullName, name);
            if (method.ReturnType != typeof(void)) throw new InvalidOperationException("Incompatible return type: " + type.FullName + "." + name);
            return method;
        }

        public void SetHand(int index, Pose pose, HandshapeId shape, CladAnchor anchor, bool tracked, float amount)
        {
            var node = index == 0 ? XRNode.LeftHand : XRNode.RightHand;
            bool selecting = shape == HandshapeId.Pinch || shape == HandshapeId.PinchSteadyWrist || shape == HandshapeId.Grab;
            hands.SetNeutralHandshape(node, selecting ? HandshapeId.Open : shape);
            hands.SetSelectionHandshape(node, selecting ? shape : HandshapeId.Pinch);
            float trigger = tracked && selecting ? amount : 0;
            object[] values = { tracked, tracked ? InputTrackingState.Position | InputTrackingState.Rotation : InputTrackingState.None,
                trigger, trigger >= UnityEngine.InputSystem.InputSystem.settings.defaultButtonPressPoint,
                shape == HandshapeId.Grab ? trigger : 0, shape == HandshapeId.Grab && trigger >= 0.5f };
            for (int i = 0; i < values.Length; i++) controlProperties[i].SetValue(controls[index], values[i]);
            handUpdates[(int)anchor].Invoke(controllers[index], new[] { (object)pose, controls[index], ControllerRotationMode.UserControl, false });
        }

        public void SetHead(Pose worldPose)
        {
            Pose local = PlayspaceUtilities.InverseTransformPose(worldPose);
            headChange.Invoke(head, new object[] { local.position, local.rotation });
        }

        public void SetEyes(Pose worldPose, bool tracked)
        {
            Pose local = PlayspaceUtilities.InverseTransformPose(worldPose);
            eyeChange.Invoke(eyes, new object[] { tracked, local.position, local.rotation });
        }

        internal static void RestoreManualHead(InputSimulator simulator, Pose pose)
        {
            if (!simulator.isActiveAndEnabled || !simulator.CameraSettings.SimulationEnabled) return;
            var type = typeof(InputSimulator);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var enable = type.GetMethod("EnableSimulatedHMD", flags) ?? throw new MissingMethodException(type.FullName, "EnableSimulatedHMD");
            var field = type.GetField("simulatedHMD", flags) ?? throw new MissingFieldException(type.FullName, "simulatedHMD");
            enable.Invoke(simulator, null);
            var manualHead = field.GetValue(simulator) ?? throw new InvalidOperationException("Manual HMD simulation did not restart.");
            var local = PlayspaceUtilities.InverseTransformPose(pose);
            Method(manualHead.GetType(), "Change", typeof(Vector3), typeof(Quaternion))
                .Invoke(manualHead, new object[] { local.position, local.rotation });
        }

        public void Dispose()
        {
            foreach (var controller in controllers) (controller as IDisposable)?.Dispose();
            (head as IDisposable)?.Dispose();
            (eyes as IDisposable)?.Dispose();
            if (hands != null && hands.running)
                for (int i = 0; i < 2; i++)
                {
                    var node = i == 0 ? XRNode.LeftHand : XRNode.RightHand;
                    hands.SetNeutralHandshape(node, neutral[i]);
                    hands.SetSelectionHandshape(node, selection[i]);
                }
        }
    }
}
