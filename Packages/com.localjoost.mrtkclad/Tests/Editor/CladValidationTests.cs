using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace LocalJoost.MRTKCLAD.Tests
{
    public class CladValidationTests
    {
        [TestCase(0)]
        [TestCase(601)]
        public void RejectsInvalidFrameCount(int frames)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Wait, Frames = frames }.Validate());
        }

        [TestCase(1)]
        [TestCase(121)]
        public void RejectsInvalidSettleFrames(int frames)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Wait, SettleFrames = frames }.Validate());
        }

        [TestCase(CladAction.Poke)]
        [TestCase(CladAction.AimHand)]
        [TestCase(CladAction.LookAt)]
        [TestCase(CladAction.Assert)]
        public void RejectsMissingTarget(CladAction action)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action }.Validate());
        }

        [TestCase(CladAction.Camera)]
        [TestCase(CladAction.Hand)]
        [TestCase(CladAction.MoveCamera)]
        [TestCase(CladAction.Gaze)]
        public void RejectsMissingPose(CladAction action)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action }.Validate());
        }

        [Test]
        public void AcceptsMoveCameraTurnWithoutPosition()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.MoveCamera, Rotation = new CladVector { Y = 30 } }.Validate());
        }

        [Test]
        public void AcceptsLookAtViewDistance()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.LookAt, Target = "Cube", ViewDistance = 0.4f, ViewHeight = 0.1f }.Validate());
        }

        [TestCase(0.01f)]
        [TestCase(11f)]
        [TestCase(float.NaN)]
        public void RejectsInvalidViewDistance(float distance)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.LookAt, Target = "Cube", ViewDistance = distance }.Validate());
        }

        [Test]
        public void RejectsViewDistanceWithPosition()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.LookAt, Target = "Cube", ViewDistance = 0.4f, Position = new CladVector() }.Validate());
        }

        [Test]
        public void RejectsViewHeightWithoutViewDistance()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.LookAt, Target = "Cube", ViewHeight = 0.1f }.Validate());
        }

        [TestCase(CladAction.Camera)]
        [TestCase(CladAction.Poke)]
        public void RejectsViewDistanceOutsideLookAt(CladAction action)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action, Target = "Cube", Position = new CladVector(), ViewDistance = 0.4f }.Validate());
        }

        [TestCase("text:OK", "OK", false)]
        [TestCase("TEXT:Ok", "Ok", false)]
        [TestCase("text~:Patient", "Patient", true)]
        public void ParsesTextSelectors(string target, string text, bool contains)
        {
            Assert.IsTrue(CladScene.TextSelector(target, out var parsed, out var parsedContains));
            Assert.AreEqual(text, parsed);
            Assert.AreEqual(contains, parsedContains);
        }

        [TestCase("Panel/Button")]
        [TestCase("#123")]
        [TestCase("textual")]
        public void IgnoresNonTextTargets(string target)
        {
            Assert.IsFalse(CladScene.TextSelector(target, out _, out _));
        }

        [TestCase("Patient 12", "patient", true, true)]
        [TestCase("Patient 12", "patient", false, false)]
        [TestCase("ok", "OK", false, true)]
        public void MatchesText(string shown, string text, bool contains, bool expected)
        {
            Assert.AreEqual(expected, CladDiscovery.TextMatches(shown, text, contains));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void RejectsNonFiniteCoordinates(float value)
        {
            Assert.Throws<ArgumentException>(() => new CladVector { X = value }.Value());
        }

        [Test]
        public void RejectsUnknownEnum()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = (CladAction)999 }.Validate());
        }

        [Test]
        public void RejectsMissingAction()
        {
            Assert.Throws<ArgumentException>(() => new CladStep().Validate());
        }

        [Test]
        public void RejectsEmptyAssertion()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "button" }.Validate());
        }

        [Test]
        public void RejectsContradictoryAssertion()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "button", Exists = false, Toggled = true }.Validate());
        }

        [Test]
        public void AcceptsDestructionAssertion()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Assert, Target = "closed menu", Exists = false }.Validate());
        }

        [Test]
        public void RejectsEmptySequence()
        {
            Assert.Throws<ArgumentException>(() => new CladSequence { Steps = Array.Empty<CladStep>() }.Validate());
        }

        [Test]
        public void RejectsNullSequenceStep()
        {
            Assert.Throws<ArgumentException>(() => new CladSequence { Steps = new CladStep[] { null } }.Validate());
        }

        [TestCase(0)]
        [TestCase(101)]
        public void RejectsInvalidRepeat(int repeat)
        {
            Assert.Throws<ArgumentException>(() => new CladSequence { Repeat = repeat, Steps = new[] { new CladStep { Action = CladAction.Wait } } }.Validate());
        }

        [TestCase(0)]
        [TestCase(3601)]
        public void RejectsInvalidTimeout(int timeout)
        {
            Assert.Throws<ArgumentException>(() => new CladSequence { TimeoutSeconds = timeout, Steps = new[] { new CladStep { Action = CladAction.Wait } } }.Validate());
        }

        [Test]
        public void RejectsEscapingSequencePath()
        {
            Assert.Throws<ArgumentException>(() => CladCommands.RunFile("..\\..\\..\\..\\..\\Packages\\manifest.json"));
            Assert.Throws<ArgumentException>(() => CladCommands.SequencePath("Assets/../Packages/manifest.json"));
            Assert.Throws<ArgumentException>(() => CladCommands.SequencePath(CladPaths.AssetRoot + "/../../Packages/manifest.json"));
            Assert.Throws<ArgumentException>(() => CladCommands.SequencePath("Packages/com.unity.pipeline/x.json"));
        }

        [Test]
        public void ResolvesSequencePathPrefixes()
        {
            Assert.That(CladCommands.SequencePath("Assets/MRTKCLAD/Sequences/a/b.json"), Is.EqualTo(CladCommands.SequencePath("a/b.json")));
            Assert.That(CladCommands.SequencePath("a\\b.json"), Is.EqualTo(Path.Combine(CladPaths.ProjectSequenceRoot, "a", "b.json")));
            Assert.That(CladCommands.SequencePath(CladPaths.AssetRoot + "/Tests/Sequences/button-regression.json"),
                Is.EqualTo(Path.GetFullPath(Path.Combine(CladPaths.TestSequences, "button-regression.json"))));
        }

        [Test]
        public void RejectsAmbiguousSceneTargetAndAcceptsInstanceId()
        {
            var first = new GameObject("CLAD duplicate test target");
            var second = new GameObject(first.name);
            try
            {
                Assert.Throws<InvalidOperationException>(() => CladCommands.Inspect(first.name));
                Assert.That(CladCommands.Inspect("#" + first.GetInstanceID()), Is.Not.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void RejectsUnknownJob()
        {
            Assert.Throws<ArgumentException>(() => CladCommands.Job("not-a-job"));
        }

        [Test]
        public void RejectsSessionOutsidePlayMode()
        {
            Assert.Throws<InvalidOperationException>(() => CladCommands.StartSession());
        }

        [TestCase(CladAction.Grab)]
        [TestCase(CladAction.Drag)]
        [TestCase(CladAction.Dwell)]
        public void RejectsNewActionWithoutTarget(CladAction action)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action }.Validate());
        }

        [TestCase(-0.01f)]
        [TestCase(1.01f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void RejectsInvalidPinchAmount(float amount)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.PinchAmount, Amount = amount }.Validate());
        }

        [TestCase(0f)]
        [TestCase(0.25f)]
        [TestCase(1f)]
        public void AcceptsPartialPinchAmount(float amount)
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.PinchAmount, Amount = amount }.Validate());
        }

        [Test]
        public void RejectsMissingPinchAmount()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.PinchAmount }.Validate());
        }

        [Test]
        public void RejectsAmountOnOpenHand()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Hand, Position = new CladVector(),
                Shape = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId.Open, Amount = 0.5f }.Validate());
        }

        [Test]
        public void RejectsMissingSpeechKeyword()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Speech, Keyword = " " }.Validate());
        }

        [Test]
        public void RejectsMissingDragDestination()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Drag, Target = "cube" }.Validate());
        }

        [Test]
        public void RejectsMissingHands()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Hands }.Validate());
        }

        [Test]
        public void RejectsInvalidNestedHand()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Hands,
                Left = new CladHandInput { Shape = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId.Pinch, Amount = float.NaN } }.Validate());
        }

        [TestCase(0f)]
        [TestCase(61f)]
        [TestCase(float.NaN)]
        public void RejectsInvalidDwellSeconds(float seconds)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Dwell, Target = "button", Seconds = seconds }.Validate());
        }

        [Test]
        public void AcceptsFrameAndTimeWaits()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Wait, Frames = 30 }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Wait, Seconds = 0.5f }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Wait, Seconds = float.NaN }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Release, Seconds = 1 }.Validate());
        }

        [Test]
        public void AcceptsNewAssertions()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Assert, Target = "cube", Rotation = new CladVector() }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Assert, Target = "cube", Scale = new CladVector { X = 1, Y = 1, Z = 1 } }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Assert, Target = "cube", SelectionCount = 2 }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Assert, Target = "cube", SelectionProgress = 0.25f, GazeHovered = true }.Validate());
        }

        [Test]
        public void RejectsContradictoryNewAssertions()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "cube", Exists = false, Scale = new CladVector() }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "cube", SelectionCount = -1 }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "cube", SelectionProgress = float.NaN }.Validate());
        }

        [Test]
        public void RotationAndScaleAssertionsInspectRealTransforms()
        {
            var target = new GameObject("CLAD transform assertion fixture");
            try
            {
                target.transform.rotation = Quaternion.Euler(0, 30, 0);
                target.transform.localScale = Vector3.one * 2;
                var method = typeof(CladCommands).Assembly.GetType("LocalJoost.MRTKCLAD.CladScene").GetMethod("Assert",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Assert.DoesNotThrow(() => method.Invoke(null, new object[] { new CladStep { Target = target.name,
                    Rotation = new CladVector { Y = 30 }, Scale = new CladVector { X = 2, Y = 2, Z = 2 } } }));
                Assert.Throws<System.Reflection.TargetInvocationException>(() => method.Invoke(null,
                    new object[] { new CladStep { Target = target.name, Rotation = new CladVector { Y = 60 } } }));
                Assert.Throws<System.Reflection.TargetInvocationException>(() => method.Invoke(null,
                    new object[] { new CladStep { Target = target.name, Scale = new CladVector { X = 1, Y = 1, Z = 1 } } }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
