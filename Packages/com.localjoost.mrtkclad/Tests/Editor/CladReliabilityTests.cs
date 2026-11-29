using System;
using System.IO;
using System.Linq;
using MixedReality.Toolkit.UX;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LocalJoost.MRTKCLAD.Tests
{
    public class CladReliabilityTests
    {
        [TestCase(CladAction.WaitUntil)]
        [TestCase(CladAction.Assert)]
        public void ConditionsRequireExpectations(CladAction action)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action, Target = "button" }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = action, Target = "button", Exists = false }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = action, Target = "button", Exists = false, SliderValue = 1 }.Validate());
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(0)]
        [TestCase(301)]
        public void RejectsInvalidConditionDeadline(float timeout)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.WaitUntil, Target = "x", Exists = true, TimeoutSeconds = timeout }.Validate());
        }

        [Test]
        public void RejectsInvalidStabilityAndControlValues()
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.WaitUntil, Target = "x", Exists = true, StableSeconds = 2, TimeoutSeconds = 1 }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "x", SliderValue = float.NaN }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "x", ScrollPosition = new CladVector { Z = 1 } }.Validate());
        }

        [Test]
        public void MissingTargetIsAMismatchNotASwallowedException()
        {
            var mismatch = CladConditions.Evaluate(new CladStep { Target = "CLAD missing reliability target", Exists = true }).Single();
            Assert.That(mismatch.Property, Is.EqualTo("exists"));
            Assert.That(mismatch.Expected, Is.EqualTo(true));
            Assert.That(mismatch.Actual, Is.EqualTo(false));
            Assert.That(CladConditions.Evaluate(new CladStep { Target = "CLAD missing reliability target", Exists = false }), Is.Empty);
        }

        [Test]
        public void AssertionCarriesMeasuredExpectedActualValues()
        {
            var target = new GameObject("CLAD mismatch target");
            try
            {
                var error = Assert.Throws<CladAssertionException>(() => CladScene.Assert(new CladStep { Target = target.name,
                    Position = new CladVector { X = 1 }, Active = false }));
                Assert.That(error.Mismatches.Select(m => m.Property), Is.EquivalentTo(new[] { "active", "position" }));
                Assert.That(error.Message, Does.Contain("Expected").And.Contain("Actual"));
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        [Test]
        public void TextSelectorsResolveOwningControlAndRejectAmbiguity()
        {
            var first = new GameObject("CLAD labelled control");
            var second = new GameObject("CLAD duplicate labelled control");
            try
            {
                first.AddComponent<PressableButton>();
                var text = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
                text.transform.SetParent(first.transform);
                text.GetComponent<TMP_Text>().text = "CLAD Test Label";
                Assert.That(CladScene.Find("text:CLAD Test Label"), Is.EqualTo(first));
                Assert.That(CladDiscovery.Labels(first), Does.Contain("CLAD Test Label"));
                second.AddComponent<TextMeshPro>().text = "CLAD Test Label";
                Assert.Throws<InvalidOperationException>(() => CladScene.Find("text:CLAD Test Label"));
            }
            finally { UnityEngine.Object.DestroyImmediate(first); UnityEngine.Object.DestroyImmediate(second); }
        }

        [Test]
        public void ContactsUseColliderSurfaceRatherThanOffCentrePivot()
        {
            var target = new GameObject("CLAD offset collider");
            try
            {
                var collider = target.AddComponent<BoxCollider>();
                collider.center = Vector3.right * 2;
                var point = CladDiscovery.Contact(target, new Vector3(2, 0, -5));
                Assert.That(Vector3.Distance(point, new Vector3(2, 0, -0.5f - CladDiscovery.GrabClearance)), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(collider.ClosestPoint(point), point), Is.EqualTo(CladDiscovery.GrabClearance).Within(0.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        [Test]
        public void InstalledSimulationContractDoesNotCreateDevices()
        {
            var devices = InputSystem.devices.Select(d => d.deviceId).ToArray();
            Assert.DoesNotThrow(MrtkSimulationAdapter.ValidateCompatibility);
            CollectionAssert.AreEqual(devices, InputSystem.devices.Select(d => d.deviceId));
        }

        [Test]
        public void DoctorIsReadOnlyAndReportsInstalledVersions()
        {
            var devices = InputSystem.devices.Select(d => d.deviceId).ToArray();
            bool background = Application.runInBackground;
            var report = CladCommands.Doctor();
            Assert.That(report.GetType().GetProperty("unityVersion").GetValue(report), Is.EqualTo(Application.unityVersion));
            var packages = (Array)report.GetType().GetProperty("packages").GetValue(report);
            Assert.That(packages.Length, Is.GreaterThan(0));
            var checks = (System.Collections.Generic.List<CladCheck>)report.GetType().GetProperty("checks").GetValue(report);
            Assert.That(checks.Any(c => c.Name == "simulation-api" && c.State == "pass"), Is.True);
            CollectionAssert.AreEqual(devices, InputSystem.devices.Select(d => d.deviceId));
            Assert.That(Application.runInBackground, Is.EqualTo(background));
        }

        [Test]
        public void PathsUseInstalledScriptAndReportsAreOutsideAssets()
        {
            Assert.That(File.Exists(Path.Combine(CladPaths.InstallRoot, "Editor", "CladCommands.cs")), Is.True);
            Assert.That(File.Exists(Path.Combine(CladPaths.TestSequences, "button-regression.json")), Is.True);
            Assert.That(CladPaths.Results, Does.Contain(Path.Combine("Library", "MRTKCLAD")));
            Assert.Throws<ArgumentException>(() => CladReports.PathFor("..\\escape"));
        }

        [Test]
        public void DiscoveryRejectsUnknownCapabilities()
        {
            Assert.Throws<ArgumentException>(() => CladCommands.Inspect(capability: "teleport"));
            Assert.Throws<ArgumentException>(() => CladCommands.Inspect(target: "button", label: "ignored"));
        }
    }
}
