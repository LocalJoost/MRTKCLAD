using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace LocalJoost.MRTKCLAD
{
    public sealed class CladCheck
    {
        public string Name;
        public string State;
        public string Detail;
        public string Remedy;
    }

    internal static class CladDoctor
    {
        internal static object Inspect()
        {
            var checks = new List<CladCheck>();
            void Add(string name, bool pass, string detail, string remedy, bool runtime = false)
            {
                checks.Add(new CladCheck { Name = name, State = runtime && !EditorApplication.isPlaying ? "pending" : pass ? "pass" : "fail",
                    Detail = detail, Remedy = pass ? null : remedy });
            }
            string compatibilityError = null;
            try { MrtkSimulationAdapter.ValidateCompatibility(); }
            catch (Exception exception) when (exception is MissingMemberException || exception is TypeLoadException || exception is InvalidOperationException)
            { compatibilityError = exception.Message; }
            Add("simulation-api", compatibilityError == null, compatibilityError ?? "All required simulation, cleanup and restoration signatures match.",
                "Install a supported MRTK version or update the simulation adapter and rerun compatibility tests.");
            Add("screenshot-api", true, CladReports.ScreenshotMethod() != null
                ? "Pipeline ScreenshotCommand.Screenshot(string, string, int, int) is available."
                : "Pipeline ScreenshotCommand is not available (com.unity.pipeline 1.0+); CLAD renders the game camera itself.", null);
            Add("compilation", !EditorApplication.isCompiling && !EditorUtility.scriptCompilationFailed,
                "compiling=" + EditorApplication.isCompiling + ", failed=" + EditorUtility.scriptCompilationFailed, "Resolve compiler errors and wait for compilation.");
            Add("play-mode", EditorApplication.isPlaying && !EditorApplication.isPaused, "playing=" + EditorApplication.isPlaying + ", paused=" + EditorApplication.isPaused,
                "Enter unpaused Play Mode and wait for domain reload.");
            Add("input-update", InputSystem.settings.updateMode == InputSettings.UpdateMode.ProcessEventsInDynamicUpdate,
                InputSystem.settings.updateMode.ToString(), "Configure Input System events for Dynamic Update.");
            var origins = UnityEngine.Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None);
            Add("xr-origin", origins.Length == 1, origins.Length + " active XR origins", "Use one active MRTK XR rig.");
            var camera = Camera.main;
            Add("main-camera", camera != null && camera.GetComponentInParent<XROrigin>()?.CameraFloorOffsetObject != null,
                camera == null ? "No MainCamera" : CladScene.Path(camera.gameObject), "Tag the XR rig camera MainCamera and configure CameraFloorOffsetObject.");
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            Add("physical-display", !displays.Any(d => d.running), "running=" + displays.Count(d => d.running), "Stop physical XR rendering before simulation.", true);
            Add("synthetic-hands", XRSubsystemHelpers.GetFirstRunningSubsystem<SyntheticHandsSubsystem>() != null,
                "Synthetic Hands subsystem", "Enable Synthetic Hands in the active MRTK profile.", true);
            Add("hands-aggregator", XRSubsystemHelpers.HandsAggregator != null, "Hands Aggregator subsystem", "Enable the Hands Aggregator in the active MRTK profile.", true);
            Add("player-time", Time.timeScale > 0, "timeScale=" + Time.timeScale, "Resume player time for physics and player-time actions.", true);
            var speech = XRSubsystemHelpers.KeywordRecognitionSubsystem;
            var packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                .Where(p => p.name.StartsWith("org.mixedrealitytoolkit.", StringComparison.Ordinal) ||
                    new[] { "com.unity.pipeline", "com.unity.inputsystem", "com.unity.xr.interaction.toolkit", "com.unity.ugui" }.Contains(p.name))
                .OrderBy(p => p.name).Select(p => new { p.name, p.version }).ToArray();
            return new
            {
                ready = checks.All(c => c.State == "pass"), checks, unityVersion = Application.unityVersion, packages,
                installation = CladPaths.AssetRoot, results = CladPaths.Results,
                capabilities = new
                {
                    speech = speech != null && speech.running, keywords = speech?.GetAllKeywords().Keys.OrderBy(k => k).ToArray() ?? Array.Empty<string>(),
                    gaze = UnityEngine.Object.FindObjectsByType<FuzzyGazeInteractor>(FindObjectsSortMode.None).Any(g => g.isActiveAndEnabled),
                    dwell = UnityEngine.Object.FindObjectsByType<InteractorDwellManager>(FindObjectsSortMode.None).Any(d => d.isActiveAndEnabled),
                    targets = CladScene.Objects().Where(o => CladDiscovery.Capabilities(o).Length != 0)
                        .GroupBy(o => string.Join(",", CladDiscovery.Capabilities(o))).Select(g => new { capabilities = g.Key, count = g.Count() }).ToArray()
                },
                compatibility = "Signature-checked against the installed packages, not a claim that all package versions are tested. See the regression reports."
            };
        }
    }
}
