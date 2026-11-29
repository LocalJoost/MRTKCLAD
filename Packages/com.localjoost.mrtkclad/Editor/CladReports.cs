using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LocalJoost.MRTKCLAD
{
    public sealed class CladEvidence
    {
        public string Screenshot;
        public string ScreenshotSource;
        public string CaptureError;
        public object InputState;
        public string InputError;
        public object TargetState;
        public string TargetError;
        public CladMismatch[] Mismatches;
        public string[] Logs;
    }

    internal static class CladReports
    {
        internal const int KeepJobs = 200;
        internal static readonly JsonSerializerSettings Settings = new JsonSerializerSettings { Converters = { new StringEnumConverter() } };
        private static readonly Queue<string> Logs = new Queue<string>();
        private static MethodInfo screenshotMethod;
        private static bool screenshotLookedUp;
        internal const int ShotWidth = 960, ShotHeight = 540;

        internal static void Begin()
        {
            lock (Logs) Logs.Clear();
            Application.logMessageReceivedThreaded -= Log;
            Application.logMessageReceivedThreaded += Log;
        }

        private static void Log(string message, string stack, LogType type)
        {
            string entry = DateTime.UtcNow.ToString("O") + " " + type + ": " + message + (type == LogType.Exception ? "\n" + stack : "");
            lock (Logs)
            {
                if (Logs.Count == 100) Logs.Dequeue();
                Logs.Enqueue(entry);
            }
        }

        /// <summary>
        /// Pipeline's screenshot API (com.unity.pipeline 0.x), looked up by reflection so CLAD compiles against Pipeline versions
        /// without it. Returns null when absent: Pipeline 1.0 removed it, and CLAD then renders the camera itself.
        /// </summary>
        internal static MethodInfo ScreenshotMethod()
        {
            if (screenshotLookedUp) return screenshotMethod;
            screenshotLookedUp = true;
            return screenshotMethod = Type.GetType("Unity.Pipeline.Editor.Commands.ScreenshotCommand, Unity.Pipeline.Editor", false)
                ?.GetMethod("Screenshot", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(string), typeof(int), typeof(int) }, null);
        }

        /// <summary>Renders the game camera to <paramref name="path"/> (960x540) and returns the path.</summary>
        internal static string Screenshot(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var method = ScreenshotMethod();
            if (method == null)
            {
                var camera = Camera.main ?? UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled)
                    ?? throw new InvalidOperationException("Screenshot failed: no enabled camera.");
                return RenderCamera(camera, path);
            }
            var response = FullViewport(Camera.main, () => JObject.FromObject(method.Invoke(null, new object[] { "game", path, ShotWidth, ShotHeight })));
            if (response.Value<bool?>("success") != true) throw new InvalidOperationException("Screenshot failed: " + response.ToString(Formatting.None));
            return path;
        }

        // A viewport narrowed for an on-screen panel would otherwise leave part of the shot unrendered.
        private static T FullViewport<T>(Camera camera, Func<T> render)
        {
            if (camera == null || camera.rect == new Rect(0, 0, 1, 1)) return render();
            var previous = camera.rect;
            camera.rect = new Rect(0, 0, 1, 1);
            try { return render(); }
            finally { camera.rect = previous; }
        }

        /// <summary>Renders <paramref name="camera"/> off-screen to a 960x540 PNG; like Pipeline's camera source, it excludes Screen Space - Overlay UI.</summary>
        internal static string RenderCamera(Camera camera, string path)
        {
            var previousTarget = camera.targetTexture;
            var previousRect = camera.rect;
            var previousActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                // A viewport narrowed for an on-screen panel would otherwise leave part of the texture unrendered.
                camera.rect = new Rect(0, 0, 1, 1);
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, ShotWidth, ShotHeight), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                return path;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                camera.rect = previousRect;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        internal static CladEvidence Capture(CladJob job, Exception exception)
        {
            CladEvidence evidence;
            lock (Logs) evidence = new CladEvidence { Logs = Logs.ToArray(),
                Mismatches = (exception as CladAssertionException)?.Mismatches, ScreenshotSource = "Pipeline camera render (excludes Screen Space - Overlay UI)" };
            try
            {
                evidence.InputState = CladSession.Status();
            }
            catch (Exception error)
            {
                evidence.InputError = error.Message;
                Debug.LogWarning("MRTKCLAD input evidence unavailable: " + error.Message);
            }
            if (!string.IsNullOrEmpty(job.Step?.Target))
            {
                try
                {
                    var target = CladScene.Find(job.Step.Target, false);
                    evidence.TargetState = target == null ? null : CladScene.Describe(target);
                }
                catch (Exception error) { evidence.TargetError = error.Message; Debug.LogWarning("MRTKCLAD target evidence unavailable: " + error.Message); }
            }
            try
            {
                evidence.Screenshot = Screenshot(Path.Combine(CladPaths.Results, job.Id + ".png"));
            }
            catch (Exception error)
            {
                evidence.CaptureError = error.GetBaseException().Message;
                Debug.LogWarning("MRTKCLAD failure screenshot unavailable: " + evidence.CaptureError);
            }
            return evidence;
        }

        internal static void Finish(CladJob job)
        {
            Application.logMessageReceivedThreaded -= Log;
            job.FinishedUtc = DateTime.UtcNow.ToString("O");
            job.ReportPath = Path.Combine(CladPaths.Results, job.Id + ".json");
            try
            {
                Directory.CreateDirectory(CladPaths.Results);
                File.WriteAllText(job.ReportPath, JsonConvert.SerializeObject(job, Formatting.Indented, Settings));
            }
            catch (Exception error)
            {
                job.ReportError = error.Message;
                Debug.LogError("MRTKCLAD report could not be saved: " + error.Message);
            }
            try
            {
                Prune(CladPaths.Results);
            }
            catch (Exception error)
            {
                Debug.LogWarning("MRTKCLAD could not prune old reports: " + error.Message);
            }
        }

        /// <summary>Keeps the newest <paramref name="keep"/> job reports with their screenshots; touches only CLAD-named files.</summary>
        internal static int Prune(string directory, int keep = KeepJobs)
        {
            if (!Directory.Exists(directory)) return 0;
            var old = new DirectoryInfo(directory).GetFiles("*.json")
                .Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out _))
                .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.Ordinal).Skip(keep).ToArray();
            int deleted = 0;
            foreach (var report in old)
            {
                string id = Path.GetFileNameWithoutExtension(report.Name);
                foreach (var file in new[] { report }.Concat(report.Directory.GetFiles(id + ".png")).Concat(report.Directory.GetFiles(id + "-*.png")))
                {
                    file.Delete();
                    deleted++;
                }
            }
            return deleted;
        }

        internal static string PathFor(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("Expected a CLAD job id.");
            return Path.Combine(CladPaths.Results, id + ".json");
        }
    }
}
