using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace LocalJoost.MRTKCLAD
{
    public static class CladCommands
    {
        private const string Group = "clad";

        [CliGroupCommand(Group, "Read-only compatibility, configuration and interaction-capability checks. Works in Edit Mode; never enables subsystems or changes project settings.", Name = "clad_doctor")]
        public static object Doctor() => CladDoctor.Inspect();

        [CliGroupCommand(Group, "Start exclusive MRTK simulation in unpaused Play Mode. Disables and later restores the keyboard simulator; does not replace the scene or rig.", Name = "clad_start_session")]
        public static object StartSession() => CladSession.Start();

        [CliGroupCommand(Group, "Cancel any CLAD job, remove simulated devices and restore manual input, camera pose and background execution.", Name = "clad_end_session")]
        public static object EndSession()
        {
            CladRunner.Abort("Session ended by client.");
            CladSession.Stop();
            return CladSession.Status();
        }

        [CliGroupCommand(Group, "Read CLAD session, world camera/hand poses and latest job status. No mutation.", Name = "clad_status")]
        public static object Status() => CladSession.Status();

        [CliGroupCommand(Group, "Inspect targets, labels, capabilities, visibility, bounds/contact points and interaction state. Supports text:Label and text~:part targets and paginated label/component/capability/visible filters.", Name = "clad_inspect")]
        public static object Inspect(string target = null, string filter = null, int offset = 0, int limit = 50,
            string label = null, string component = null, string capability = null, bool? visible = null)
        {
            if (offset < 0 || limit < 1 || limit > 200) throw new ArgumentException("offset must be nonnegative and limit 1-200.");
            string[] capabilities = { "interactable", "poke", "grab", "drag", "slider", "scroll", "speech", "dwell" };
            if (capability != null && !capabilities.Contains(capability)) throw new ArgumentException("Unknown capability: " + capability);
            if (!string.IsNullOrWhiteSpace(target))
            {
                if (filter != null || label != null || component != null || capability != null || visible != null)
                    throw new ArgumentException("Use an exact target or discovery filters, not both.");
                return CladScene.Describe(CladScene.Find(target));
            }
            var objects = CladScene.Objects()
                .Where(o => string.IsNullOrEmpty(filter) || CladScene.Path(o).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(o => label == null || CladDiscovery.ShowsLabel(o, label))
                .Where(o => component == null || o.GetComponents<Component>().Any(c => c != null && IsType(c.GetType(), component)))
                .Where(o => capability == null || CladDiscovery.Capabilities(o).Contains(capability))
                .Where(o => visible == null || CladDiscovery.Visible(o) == visible)
                .OrderBy(CladScene.Path, StringComparer.Ordinal).ThenBy(o => o.GetInstanceID()).ToArray();
            return new { total = objects.Length, offset, objects = objects.Skip(offset).Take(limit).Select(CladScene.Describe).ToArray() };
        }

        /// <summary>The type, one of its base classes or one of its interfaces has this short or full name.</summary>
        private static bool IsType(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
                if (t.Name == name || t.FullName == name) return true;
            return type.GetInterfaces().Any(i => i.Name == name || i.FullName == name);
        }

        private const string WaitHelp = "Seconds (0-55) to wait for the job to finish before returning; 0 returns at once. The returned job may still be running: then poll clad_job.";

        [CliGroupCommand(Group, "Perform one step: hand gesture, poke, grab, drag, two-hand scale/rotate, slider, scroll, pinch, camera, eye/head gaze, wait, screenshot or assertion. Returns a job; pass wait to block until it finishes, else poll clad_job.", Name = "clad_perform")]
        public static Task<CladJob> Perform([CliArg("step", "One interaction step.", Required = true)] CladStep step,
            [CliArg("onFailure", "EndSession (default) or Release: on failure open and hide both hands but keep the session and camera.")] string onFailure = null,
            [CliArg("wait", WaitHelp)] double wait = 0)
        {
            var sequence = new CladSequence { Steps = new[] { step } };
            if (!string.IsNullOrWhiteSpace(onFailure))
            {
                if (!Enum.TryParse(onFailure, true, out CladFailurePolicy policy) || !Enum.IsDefined(typeof(CladFailurePolicy), policy))
                    throw new ArgumentException("onFailure must be EndSession or Release.");
                sequence.OnFailure = policy;
            }
            return Submit(sequence, wait);
        }

        [CliGroupCommand(Group, "Run repeatable interaction steps with assertions. Input is validated before execution; jobs are serialized. Pass wait to block until it finishes, else poll clad_job; only state=succeeded means the interactions passed.", Name = "clad_run")]
        public static Task<CladJob> Run([CliArg("sequence", "Named steps, repeat, wall-clock timeout and onFailure policy.", Required = true)] CladSequence sequence,
            [CliArg("wait", WaitHelp)] double wait = 0)
        {
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            return Submit(sequence, wait);
        }

        [CliGroupCommand(Group, "Replay a JSON sequence file. A path starting with Assets/ is relative to the project, one starting with Packages/com.localjoost.mrtkclad/ to the installed package (tests and imported samples), anything else to Assets/MRTKCLAD/Sequences. Returns a job; pass wait to block until it finishes, else poll clad_job.", Name = "clad_run_file")]
        public static Task<CladJob> RunFile([CliArg("path", "Relative .json path, e.g. smoke.json, Assets/Samples/MRTKCLAD/1.0.1/Interaction Demos/Sequences/buttons.json.", Required = true)] string path,
            [CliArg("wait", WaitHelp)] double wait = 0)
        {
            return Submit(LoadSequence(path), wait);
        }

        private static Task<CladJob> Submit(CladSequence sequence, double wait)
        {
            if (double.IsNaN(wait) || wait < 0 || wait > CladRunner.MaxWaitSeconds)
                throw new ArgumentException("wait must be from 0 to " + CladRunner.MaxWaitSeconds + " seconds.");
            return CladRunner.WaitFor(CladRunner.Start(sequence), wait);
        }

        internal static CladSequence LoadSequence(string path)
        {
            string fullPath = SequencePath(path);
            return JsonConvert.DeserializeObject<CladSequence>(File.ReadAllText(fullPath), new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Error,
                MaxDepth = 32
            });
        }

        internal static string SequencePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || Path.GetExtension(path) != ".json")
                throw new ArgumentException("Use a relative .json path: below Assets/MRTKCLAD/Sequences, or starting with Assets/ or " + CladPaths.AssetRoot + "/.");
            const string assets = "Assets/";
            string normalized = path.Replace('\\', '/');
            string package = CladPaths.AssetRoot + "/";
            if (normalized.StartsWith(assets, StringComparison.OrdinalIgnoreCase))
                return SequencePath(normalized.Substring(assets.Length), Path.GetFullPath(Application.dataPath));
            if (normalized.StartsWith(package, StringComparison.OrdinalIgnoreCase))
                return SequencePath(normalized.Substring(package.Length), CladPaths.InstallRoot);
            if (normalized.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Only sequences in " + package + " can be read from Packages.");
            return SequencePath(path, CladPaths.ProjectSequenceRoot);
        }

        private static string SequencePath(string path, string sequenceRoot)
        {
            string root = sequenceRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Sequence path escapes its root folder.");
            for (var entry = full; entry != null && entry.Length >= root.Length - 1; entry = Path.GetDirectoryName(entry))
                if ((File.Exists(entry) || Directory.Exists(entry)) && (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("Sequence paths cannot traverse links or junctions.");
            return full;
        }

        [CliGroupCommand(Group, "Get a current or persisted terminal job by id, including steps, failure evidence and report path. Terminal reports survive later jobs and assembly reloads. Only state=succeeded means the interactions passed.", Name = "clad_job")]
        public static CladJob Job([CliArg("id", "Job id returned by perform/run/run_file.", Required = true)] string id)
        {
            if (CladRunner.Current != null && CladRunner.Current.Id == id) return CladRunner.Snapshot();
            string path = CladReports.PathFor(id);
            if (!File.Exists(path)) throw new ArgumentException("Unknown job id; no retained report exists.");
            return JsonConvert.DeserializeObject<CladJob>(File.ReadAllText(path), CladReports.Settings);
        }

        [CliGroupCommand(Group, "Cancel the current CLAD job and open and hide both hands so nothing stays grabbed. The session, camera and gaze stay; use clad_end_session to stop simulating.", Name = "clad_cancel")]
        public static object Cancel()
        {
            CladRunner.Abort("Cancelled by client.");
            if (CladSession.Active) CladSession.ReleaseHands();
            return CladSession.Status();
        }
    }
}
