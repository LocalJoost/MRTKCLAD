using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace LocalJoost.MRTKCLAD.Tests
{
    public class CladReviewTests
    {
        private static object Property(object value, string name) => value.GetType().GetProperty(name).GetValue(value);

        [Test]
        public void RejectsFieldsTheActionDoesNotUse()
        {
            var error = Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Poke, Target = "button", Amount = 0.5f }.Validate());
            Assert.That(error.Message, Does.Contain("Poke does not use: amount").And.Contain("Allowed:"));
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Wait, Target = "button" }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Screenshot, Target = "button" }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Poke, Target = "button", Tolerance = 0.1f }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Screenshot, SettleFrames = 10 }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Poke, Target = "button", Distance = 0.1f, Hand = CladHand.Left }.Validate());
        }

        [Test]
        public void DescriptionIsAcceptedOnEveryActionButIsNoExpectation()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Screenshot, Description = "Saves the view" }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Wait, Description = "Waits" }.Validate());
            var error = Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Assert, Target = "button", Description = "Is fine" }.Validate());
            Assert.That(error.Message, Does.Contain("at least one expectation"));
        }

        [Test]
        public void HandWithoutShapeKeepsCurrentShape()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Hand, Position = new CladVector() }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Hand, Amount = 0.5f }.Validate());
            Assert.That(new CladStep().Shape, Is.Null);
            Assert.That(new CladStep().Anchor, Is.Null);
            Assert.That(new CladStep().Tracked, Is.Null);
        }

        [TestCase(null)]
        [TestCase(0.05f)]
        [TestCase(11f)]
        [TestCase(float.NaN)]
        public void RejectsInvalidScaleFactor(float? factor)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Scale, Target = "cube", Factor = factor }.Validate());
        }

        [TestCase(null)]
        [TestCase(-181f)]
        [TestCase(181f)]
        [TestCase(float.PositiveInfinity)]
        public void RejectsInvalidRotateDegrees(float? degrees)
        {
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Rotate, Target = "cube", Degrees = degrees }.Validate());
        }

        [Test]
        public void ValidatesTwoHandSliderAndScrollActions()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Scale, Target = "cube", Factor = 1.5f, Tolerance = 0.01f }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Rotate, Target = "cube", Degrees = -45, AngleTolerance = 3 }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Scale, Target = "cube", Factor = 2, Hand = CladHand.Left }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Scale, Factor = 2 }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.SetSlider, Target = "slider" }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.SetSlider, Target = "slider", SliderValue = 0.3f }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Scroll, Target = "list" }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Scroll, Target = "list", ScrollPosition = new CladVector { Y = 1.5f } }.Validate());
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Scroll, Target = "list", ScrollPosition = new CladVector { X = 0.5f, Y = 1 } }.Validate());
        }

        [Test]
        public void GazeFollowHeadCannotAlsoAimAtAPoint()
        {
            Assert.DoesNotThrow(() => new CladStep { Action = CladAction.Gaze, FollowHead = true }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Gaze, FollowHead = true, Target = "button" }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Gaze, FollowHead = true, Position = new CladVector() }.Validate());
            Assert.Throws<ArgumentException>(() => new CladStep { Action = CladAction.Hand, Position = new CladVector(), FollowHead = true }.Validate());
        }

        [Test]
        public void ValidatesFailurePolicyAndWait()
        {
            var wait = new[] { new CladStep { Action = CladAction.Wait } };
            Assert.DoesNotThrow(() => new CladSequence { Steps = wait, OnFailure = CladFailurePolicy.Release }.Validate());
            Assert.Throws<ArgumentException>(() => new CladSequence { Steps = wait, OnFailure = (CladFailurePolicy)9 }.Validate());
            var sequence = JsonConvert.DeserializeObject<CladSequence>("{\"steps\":[{\"action\":\"Wait\"}],\"onFailure\":\"Release\"}");
            Assert.That(sequence.OnFailure, Is.EqualTo(CladFailurePolicy.Release));
            Assert.Throws<ArgumentException>(() => CladCommands.Perform(new CladStep { Action = CladAction.Wait }, "Retry"));
            Assert.Throws<ArgumentException>(() => CladCommands.Perform(new CladStep { Action = CladAction.Wait }, wait: CladRunner.MaxWaitSeconds + 1));
            Assert.Throws<ArgumentException>(() => CladCommands.Run(new CladSequence { Steps = wait }, double.NaN));
        }

        [Test]
        public void ReportsWriteEnumsAsNames()
        {
            string json = JsonConvert.SerializeObject(new CladSequence { Steps = new[] { new CladStep { Action = CladAction.Scroll } },
                OnFailure = CladFailurePolicy.Release }, CladReports.Settings);
            Assert.That(json, Does.Contain("\"Scroll\"").And.Contain("\"Release\""));
        }

        [Test]
        public void FindPrefersExactPathThenNameThenUniqueSuffix()
        {
            var root = new GameObject("CLAD find root");
            var panel = new GameObject("CLAD find panel");
            var item = new GameObject("CLAD find item");
            var topLevel = new GameObject("CLAD find item");
            GameObject other = null;
            try
            {
                panel.transform.SetParent(root.transform);
                item.transform.SetParent(panel.transform);
                Assert.That(CladScene.Find("CLAD find item"), Is.EqualTo(topLevel), "An exact path wins over duplicate names.");
                Assert.That(CladScene.Find("CLAD find root/CLAD find panel/CLAD find item"), Is.EqualTo(item));
                Assert.That(CladScene.Find("CLAD find panel/CLAD find item"), Is.EqualTo(item), "Unique path suffix.");
                Assert.That(CladScene.Find("nel/CLAD find item", false), Is.Null, "Suffixes match whole names only.");
                Assert.That(CladScene.Matches(item, "CLAD find panel/CLAD find item"), Is.True);
                Assert.That(CladScene.Matches(topLevel, "CLAD find panel/CLAD find item"), Is.False);

                other = new GameObject("CLAD find other");
                var otherPanel = new GameObject("CLAD find panel");
                var otherItem = new GameObject("CLAD find item");
                otherPanel.transform.SetParent(other.transform);
                otherItem.transform.SetParent(otherPanel.transform);
                var error = Assert.Throws<InvalidOperationException>(() => CladScene.Find("CLAD find panel/CLAD find item"));
                Assert.That(error.Message, Does.Contain("#instanceId"));
                Assert.That(CladScene.Find("CLAD find other/CLAD find panel/CLAD find item"), Is.EqualTo(otherItem));
            }
            finally
            {
                foreach (var o in new[] { root, topLevel, other }) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void TargetCacheResolvesAgainAfterDestruction()
        {
            var target = new GameObject("CLAD cached target");
            var cache = new CladScene.TargetCache();
            try
            {
                Assert.That(cache.Find(target.name), Is.EqualTo(target));
                Assert.That(cache.Find(target.name), Is.EqualTo(target));
                UnityEngine.Object.DestroyImmediate(target);
                Assert.That(cache.Find("CLAD cached target"), Is.Null);
            }
            finally
            {
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void LineOfSightReportsTheBlockingCollider()
        {
            var origin = new Vector3(1000, 1000, 1000);
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                target.name = "CLAD sight target";
                blocker.name = "CLAD sight blocker";
                target.transform.position = origin + Vector3.forward * 3;
                blocker.transform.position = origin + Vector3.forward * 1.5f;
                Physics.SyncTransforms();
                var blocked = CladDiscovery.LineOfSight(target, origin, target.transform.position);
                Assert.That(Property(blocked, "clear"), Is.EqualTo(false));
                Assert.That(Property(blocked, "blocker"), Is.EqualTo("CLAD sight blocker"));

                blocker.transform.position = origin + Vector3.right * 2;
                Physics.SyncTransforms();
                var clear = CladDiscovery.LineOfSight(target, origin, target.transform.position);
                Assert.That(Property(clear, "clear"), Is.EqualTo(true));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(blocker);
            }
        }

        [Test]
        public void PruneKeepsNewestJobsAndOnlyTouchesCladFiles()
        {
            string directory = Path.Combine(Path.GetTempPath(), "mrtkclad-prune-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
                for (int i = 0; i < ids.Length; i++)
                {
                    foreach (string name in new[] { ids[i] + ".json", ids[i] + ".png", ids[i] + "-step-2.png" })
                    {
                        string file = Path.Combine(directory, name);
                        File.WriteAllText(file, "{}");
                        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(i - 10));
                    }
                }
                File.WriteAllText(Path.Combine(directory, "notes.json"), "{}");
                File.SetLastWriteTimeUtc(Path.Combine(directory, "notes.json"), DateTime.UtcNow.AddDays(-1));
                File.WriteAllText(Path.Combine(directory, "mcp-lab.png"), "x");

                Assert.That(CladReports.Prune(directory, 1), Is.EqualTo(6));
                CollectionAssert.AreEquivalent(new[] { ids[2] + ".json", ids[2] + ".png", ids[2] + "-step-2.png", "notes.json", "mcp-lab.png" },
                    Directory.GetFiles(directory).Select(Path.GetFileName));
                Assert.That(CladReports.Prune(Path.Combine(directory, "missing")), Is.Zero);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void ShippedSequencesLoadAndValidate()
        {
            var files = Directory.GetFiles(CladPaths.InstallRoot, "*.json", SearchOption.AllDirectories)
                .Where(file => Path.GetFileName(Path.GetDirectoryName(file)) == "Sequences").ToArray();
            Assert.That(files, Is.Not.Empty);
            foreach (string file in files)
            {
                string relative = CladPaths.AssetRoot + "/" + file.Substring(CladPaths.InstallRoot.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
                Assert.DoesNotThrow(() => CladCommands.LoadSequence(relative).Validate(), relative);
            }
        }

        [Test]
        public void DoctorPassesScreenshotWithOrWithoutThePipelineApi()
        {
            var report = CladCommands.Doctor();
            var checks = (System.Collections.Generic.List<CladCheck>)report.GetType().GetProperty("checks").GetValue(report);
            Assert.That(checks.Any(c => c.Name == "screenshot-api" && c.State == "pass"), Is.True);
        }

        [Test]
        public void FallbackRenderWritesAPngAndRestoresTheCamera()
        {
            var camera = new GameObject("CladShotCamera").AddComponent<Camera>();
            string path = Path.Combine(Path.GetTempPath(), "mrtkclad-fallback-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                CladReports.RenderCamera(camera, path);
                var image = new Texture2D(2, 2);
                Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True);
                Assert.That((image.width, image.height), Is.EqualTo((CladReports.ShotWidth, CladReports.ShotHeight)));
                UnityEngine.Object.DestroyImmediate(image);
                Assert.That(camera.targetTexture, Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
                File.Delete(path);
            }
        }
    }
}
