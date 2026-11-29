using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MixedReality.Toolkit;
using Newtonsoft.Json;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using CanvasScaler = UnityEngine.UI.CanvasScaler;
using Image = UnityEngine.UI.Image;
using HandshapeId = MixedReality.Toolkit.Input.HandshapeTypes.HandshapeId;
using MrtkSlider = MixedReality.Toolkit.UX.Slider;

namespace LocalJoost.MRTKCLAD.Tests
{
    /// <summary>
    /// Presentation aid for live test runs. A panel on the left of the Game view names the test, says in plain words what it
    /// does and lists its steps as a timeline: done, running now, still to come, and for every step that checks something
    /// PASS/FAIL with the measured value. The camera renders the scene in the area right of the panel, so the panel never
    /// covers what is being tested. Steps come from the CLAD jobs started during the card (their <c>description</c>, else a
    /// generated sentence); checks the caller verifies outside CLAD jobs are listed after them. An outline marks the object
    /// the current step acts on, and props the test does not use are hidden. Everything is visual only (renderers, canvas
    /// alpha, camera viewport, collider-free overlays), so tests behave exactly as without the stage.
    /// </summary>
    [InitializeOnLoad]
    public static class CladTestStage
    {
        private const string PanelName = "CLAD Test Panel";
        private const string HighlightName = "CLAD Test Highlight";
        private const string Dim = "#a0a0a0", Accent = "#9fd3ff", Good = "#7CFC00", Bad = "#ff6b6b", Warn = "#ffb347", Now = "#ffe066";
        // Fraction of the Game view width the panel takes; the camera renders the scene in the rest.
        private const float PanelWidth = 0.3f;
        private const int VisibleLines = 16;
        private const int IgnoreRaycast = 2;
        private const int UiLayer = 5;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly Color HighlightColor = new Color(1f, 0.88f, 0.4f), BadColor = new Color(1f, 0.42f, 0.42f), WarnColor = new Color(1f, 0.7f, 0.28f);
        // Edge walk over the 8 box corners (bit 0 = x, bit 1 = y, bit 2 = z) that draws all 12 edges in one line strip.
        private static readonly int[] EdgePath = { 0, 1, 5, 4, 0, 2, 3, 7, 6, 2, 3, 1, 5, 7, 6, 4 };
        private static readonly Vector3[] Box = new Vector3[8];

        private enum Outcome { Pending, Passed, Failed, FailedAsExpected, Cancelled, Skipped }

        private sealed class Check
        {
            public string Text;
            public string Measured;
            public Outcome Outcome;
        }

        private sealed class TrackedJob
        {
            public CladJob Job;
            public bool Settled;
            public Quaternion StartRotation;
            public Vector3 StartScale;
            public readonly SortedDictionary<int, Check> Checks = new SortedDictionary<int, Check>();
        }

        private sealed class Card
        {
            public string Suite, Label, Title, Purpose, Verdict, BaselineJob;
            public bool ExpectedFailure, Passed;
            public readonly List<Check> Manual = new List<Check>();
            public readonly List<TrackedJob> Jobs = new List<TrackedJob>();
            public readonly Dictionary<string, string> Names = new Dictionary<string, string>();
        }

        private static GameObject panel;
        private static TextMeshProUGUI text;
        private static Camera panelCamera;
        private static Rect originalRect;
        private static Material lineMaterial;
        private static int? originalFrameRate;
        private static Card card;
        private static GameObject highlight, highlightObject;
        private static LineRenderer outline;
        private static string highlightTarget;
        private static readonly HashSet<Renderer> HiddenRenderers = new HashSet<Renderer>();
        private static readonly Dictionary<CanvasGroup, (float alpha, bool added)> HiddenCanvases = new Dictionary<CanvasGroup, (float, bool)>();

        static CladTestStage()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Clear();
            };
            EditorApplication.update += Update;
            CladRunner.StepStarting += OnStepStarting;
            CladRunner.StepCompleted += OnStepCompleted;
        }

        /// <summary>
        /// Starts a test card. <paramref name="label"/> positions it in the suite ("Scenario 3 of 8"). <paramref name="checks"/>
        /// are plain-language expectations the caller verifies outside CLAD jobs; steps of jobs started after this call are
        /// added automatically. Focus works as in <see cref="Focus"/>.
        /// </summary>
        public static object Begin(string suite, string label, string title, string purpose, string[] checks, string[] focus, bool expectedFailure)
        {
            RequirePlaying();
            card = new Card
            {
                Suite = suite ?? string.Empty, Label = label ?? string.Empty, Title = title ?? string.Empty, Purpose = purpose,
                ExpectedFailure = expectedFailure, BaselineJob = CladRunner.Current?.Id
            };
            card.Manual.AddRange((checks ?? Array.Empty<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => new Check { Text = c }));
            highlightTarget = null;
            highlightObject = null;
            if (highlight != null) highlight.SetActive(false);
            var focused = Focus(focus);
            Render();
            return focused;
        }

        /// <summary>Marks the caller's check number <paramref name="index"/> (0-based, as passed to Begin) verified right away.</summary>
        public static void Confirm(int index, string measured)
        {
            if (card == null || index < 0 || index >= card.Manual.Count) throw new ArgumentOutOfRangeException(nameof(index));
            card.Manual[index].Outcome = Outcome.Passed;
            card.Manual[index].Measured = string.IsNullOrWhiteSpace(measured) ? null : measured;
            Render();
        }

        /// <summary>Records the caller's verdict on the current card and returns its checks as plain text for logs and reports.</summary>
        public static string[] Finish(bool passed, string error)
        {
            if (card == null) return Array.Empty<string>();
            Track(CladRunner.Current);
            foreach (var job in card.Jobs) Refresh(job);
            if (passed) foreach (var check in card.Manual) check.Outcome = Outcome.Passed;
            else CloseManual();
            card.Passed = passed;
            card.Verdict = !passed ? "FAILED: " + Shorten(error)
                : card.ExpectedFailure ? "PASSED: the failure was detected and handled as intended" : "PASSED";
            Render();
            return Checks().Select(c => Plain(LabelText(c.Outcome) + "  " + c.Text + (c.Measured == null ? string.Empty : "  (measured: " + c.Measured + ")"))).ToArray();
        }

        /// <summary>Marks unverified caller checks of a failed card as not verified, so the final card never shows open items.</summary>
        private static void CloseManual()
        {
            foreach (var check in card.Manual.Where(c => c.Outcome == Outcome.Pending)) check.Outcome = Outcome.Skipped;
        }

        /// <summary>Replaces the card with an overview of every test the suite ran.</summary>
        public static void Summary(string suite, string message, string[] titles, bool[] passed)
        {
            RequirePlaying();
            card = null;
            highlightTarget = null;
            highlightObject = null;
            if (highlight != null) highlight.SetActive(false);
            Focus(null);
            var summary = new StringBuilder($"<size=70%><color={Accent}>{Escape((suite ?? string.Empty).ToUpperInvariant())}  -  SUMMARY</color></size>\n<size=130%><b>{Escape(message)}</b></size>\n\n");
            for (int i = 0; i < (titles?.Length ?? 0); i++)
                summary.Append(Label(passed != null && i < passed.Length && passed[i] ? Outcome.Passed : Outcome.Failed))
                    .Append("<indent=4.2em>").Append(i + 1).Append(". ").Append(Escape(titles[i])).Append("</indent>\n");
            Caption(summary.ToString().TrimEnd('\n'));
        }

        /// <summary>Shows a free-form caption and only the props related to the focus targets, without test bookkeeping.</summary>
        public static object Show(string message, string[] focus)
        {
            RequirePlaying();
            card = null;
            if (highlight != null) highlight.SetActive(false);
            Caption(message);
            return Focus(focus);
        }

        public static void Caption(string message)
        {
            if (panel == null && !CreatePanel()) return;
            message ??= string.Empty;
            if (message != text.text) text.text = message;
        }

        public static object Focus(string[] focus)
        {
            var targets = (focus ?? Array.Empty<string>()).Select(Resolve).Where(t => t != null).ToArray();
            var props = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Where(s => s.isLoaded)
                .SelectMany(s => s.GetRootGameObjects()).Where(r => r != panel && !IsRig(r)).SelectMany(Props).ToArray();
            var shown = new List<string>();
            var renderers = new HashSet<Renderer>();
            var canvases = new HashSet<Canvas>();
            foreach (var prop in props)
            {
                if (focus == null || targets.Any(t => t.transform.IsChildOf(prop.transform) || prop.transform.IsChildOf(t.transform)))
                {
                    shown.Add(prop.name);
                    continue;
                }
                renderers.UnionWith(prop.GetComponentsInChildren<Renderer>(true));
                canvases.UnionWith(prop.GetComponentsInChildren<Canvas>(true));
            }
            foreach (var renderer in HiddenRenderers.Where(r => r != null && !renderers.Contains(r))) renderer.forceRenderingOff = false;
            HiddenRenderers.RemoveWhere(r => r == null || !renderers.Contains(r));
            foreach (var renderer in renderers.Where(r => !r.forceRenderingOff))
            {
                renderer.forceRenderingOff = true;
                HiddenRenderers.Add(renderer);
            }
            foreach (var group in HiddenCanvases.Keys.ToArray())
                if (group == null || !canvases.Contains(group.GetComponent<Canvas>())) RestoreCanvas(group);
            foreach (var canvas in canvases)
            {
                if (canvas.TryGetComponent(out CanvasGroup existing) && HiddenCanvases.ContainsKey(existing)) continue;
                var group = existing != null ? existing : canvas.gameObject.AddComponent<CanvasGroup>();
                HiddenCanvases[group] = (group.alpha, existing == null);
                group.alpha = 0;
            }
            return new { shown, hidden = props.Length - shown.Count };
        }

        /// <summary>Caps the frame rate for watching; inputs stay frame-for-frame identical, only wall-clock time slows.</summary>
        public static int Pace(int framesPerSecond)
        {
            if (framesPerSecond < 1) throw new ArgumentOutOfRangeException(nameof(framesPerSecond));
            int previous = Application.targetFrameRate;
            originalFrameRate ??= previous;
            Application.targetFrameRate = framesPerSecond;
            return previous;
        }

        public static void Clear()
        {
            foreach (var renderer in HiddenRenderers.Where(r => r != null)) renderer.forceRenderingOff = false;
            HiddenRenderers.Clear();
            foreach (var group in HiddenCanvases.Keys.ToArray()) RestoreCanvas(group);
            if (panelCamera != null) panelCamera.rect = originalRect;
            if (panel != null) UnityEngine.Object.Destroy(panel);
            if (highlight != null) UnityEngine.Object.Destroy(highlight);
            if (lineMaterial != null) UnityEngine.Object.Destroy(lineMaterial);
            panel = null;
            text = null;
            panelCamera = null;
            highlight = null;
            lineMaterial = null;
            highlightObject = null;
            highlightTarget = null;
            card = null;
            if (originalFrameRate.HasValue) Application.targetFrameRate = originalFrameRate.Value;
            originalFrameRate = null;
        }

        private static bool CreatePanel()
        {
            var camera = Camera.main;
            if (camera == null) return false;
            panel = new GameObject(PanelName) { layer = UiLayer };
            var canvas = panel.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var scaler = panel.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1;
            var background = new GameObject(PanelName + " Background", typeof(RectTransform)) { layer = UiLayer };
            background.transform.SetParent(panel.transform, false);
            Stretch((RectTransform)background.transform, new Vector2(0, 0), new Vector2(PanelWidth, 1), Vector2.zero, Vector2.zero);
            var image = background.AddComponent<Image>();
            image.color = new Color(0.08f, 0.09f, 0.11f, 1);
            image.raycastTarget = false;
            var label = new GameObject(PanelName + " Text", typeof(RectTransform)) { layer = UiLayer };
            label.transform.SetParent(background.transform, false);
            Stretch((RectTransform)label.transform, Vector2.zero, Vector2.one, new Vector2(28, 24), new Vector2(-24, -28));
            text = label.AddComponent<TextMeshProUGUI>();
            text.fontSize = 24;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Truncate;
            text.color = Color.white;
            text.richText = true;
            text.raycastTarget = false;
            // The scene renders right of the panel, so the panel never covers what is being tested.
            panelCamera = camera;
            originalRect = camera.rect;
            camera.rect = new Rect(PanelWidth, 0, 1 - PanelWidth, 1);
            return true;
        }

        private static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void RequirePlaying()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("The test stage is only available in Play Mode.");
        }

        private static void Update()
        {
            if (card == null || !EditorApplication.isPlaying) return;
            Track(CladRunner.Current);
            foreach (var job in card.Jobs) Refresh(job);
            UpdateHighlight();
            Render();
        }

        private static void OnStepStarting(CladJob job, CladStep step)
        {
            if (card == null || step == null || (step.Action != CladAction.Rotate && step.Action != CladAction.Scale)) return;
            var tracked = Track(job);
            var host = Host(Resolve(step.Target));
            if (tracked == null || host == null) return;
            tracked.StartRotation = host.rotation;
            tracked.StartScale = host.localScale;
        }

        private static void OnStepCompleted(CladJob job, CladStep step)
        {
            if (card == null || step == null) return;
            var tracked = Track(job);
            if (tracked != null && tracked.Checks.TryGetValue(job.StepIndex, out var check)) check.Measured = Observe(step, tracked) ?? check.Measured;
        }

        private static TrackedJob Track(CladJob job)
        {
            if (card == null || job == null || job.Id == card.BaselineJob) return null;
            var tracked = card.Jobs.FirstOrDefault(t => t.Job.Id == job.Id);
            if (tracked != null) return tracked;
            tracked = new TrackedJob { Job = job };
            var steps = job.Sequence?.Steps ?? Array.Empty<CladStep>();
            int repeat = Math.Max(1, job.Sequence?.Repeat ?? 1);
            for (int i = 0; i < steps.Length; i++)
            {
                var expectation = steps[i] == null ? null : Expect(steps[i]);
                if (expectation != null) tracked.Checks[i] = new Check { Text = (steps[i].Description ?? expectation) + (repeat > 1 ? $" (every round, ×{repeat})" : string.Empty) };
            }
            card.Jobs.Add(tracked);
            return tracked;
        }

        // A check passes once its step completed in the last round; a failed job fails the check of the step that failed.
        private static void Refresh(TrackedJob tracked)
        {
            if (tracked.Settled) return;
            var job = tracked.Job;
            var steps = job.Sequence?.Steps ?? Array.Empty<CladStep>();
            int repeat = Math.Max(1, job.Sequence?.Repeat ?? 1);
            foreach (var pair in tracked.Checks)
                if (pair.Value.Outcome == Outcome.Pending && job.CompletedSteps >= (repeat - 1) * steps.Length + pair.Key + 1)
                    pair.Value.Outcome = Outcome.Passed;
            if (job.State == "running") return;
            tracked.Settled = true;
            if (job.State != "failed" && job.State != "cancelled") return;
            int index = steps.Length == 0 ? 0 : Mathf.Clamp(job.StepIndex, 0, steps.Length - 1);
            if (!tracked.Checks.TryGetValue(index, out var failed) || failed.Outcome != Outcome.Pending)
                tracked.Checks[index] = failed = new Check { Text = StepText(job.Step ?? (steps.Length > 0 ? steps[index] : null)) };
            failed.Outcome = job.State == "cancelled" ? Outcome.Cancelled : card.ExpectedFailure ? Outcome.FailedAsExpected : Outcome.Failed;
            failed.Measured = Evidence(job);
            foreach (var check in tracked.Checks.Values.Where(c => c.Outcome == Outcome.Pending)) check.Outcome = Outcome.Skipped;
        }

        private static List<Check> Checks() => card.Jobs.SelectMany(j => j.Checks.Values).Concat(card.Manual).ToList();

        private static string StepText(CladStep step) => step?.Description ?? Describe(step);

        private sealed class Line
        {
            public string Label, Text, Measured;
            public bool Open, Current, Faded;
        }

        /// <summary>Every step of the card's jobs in order, then the caller's checks: what happened, what runs now, what is next.</summary>
        private static List<Line> Timeline()
        {
            var lines = new List<Line>();
            foreach (var tracked in card.Jobs)
            {
                var job = tracked.Job;
                var steps = job.Sequence?.Steps ?? Array.Empty<CladStep>();
                int repeat = Math.Max(1, job.Sequence?.Repeat ?? 1);
                bool running = job.State == "running", succeeded = job.State == "succeeded";
                string round = running && repeat > 1 ? $" (round {job.RepeatIndex + 1}/{repeat})" : string.Empty;
                for (int i = 0; i < steps.Length; i++)
                {
                    bool current = running && i == job.StepIndex;
                    if (tracked.Checks.TryGetValue(i, out var check))
                    {
                        bool open = check.Outcome == Outcome.Pending;
                        lines.Add(new Line
                        {
                            Label = current && open ? NowLabel : Label(check.Outcome), Text = check.Text + (current ? round : string.Empty),
                            Measured = check.Measured, Open = open, Current = current && open
                        });
                        continue;
                    }
                    bool done = succeeded || i < job.StepIndex;
                    bool skipped = !running && !succeeded && i > job.StepIndex;
                    lines.Add(new Line
                    {
                        Label = current ? NowLabel : done ? $"<color={Dim}>done</color>" : skipped ? Label(Outcome.Skipped) : Label(Outcome.Pending),
                        Text = StepText(steps[i]) + (current ? round : string.Empty), Open = !done && !skipped, Current = current, Faded = done || skipped
                    });
                }
            }
            lines.AddRange(card.Manual.Select(c => new Line { Label = Label(c.Outcome), Text = c.Text, Measured = c.Measured, Open = c.Outcome == Outcome.Pending }));
            return lines;
        }

        private static void Render()
        {
            if (card == null) return;
            var builder = new StringBuilder($"<size=70%><color={Accent}>{Escape(card.Suite.ToUpperInvariant())}");
            if (!string.IsNullOrWhiteSpace(card.Label)) builder.Append("  -  ").Append(Escape(card.Label.ToUpperInvariant()));
            builder.Append("</color></size>\n");
            builder.Append($"<size=125%><b>{Escape(card.Title)}</b></size>\n");
            if (!string.IsNullOrWhiteSpace(card.Purpose)) builder.Append($"<size=90%>{Escape(card.Purpose)}</size>\n");
            if (card.ExpectedFailure)
                builder.Append($"<size=80%><color={Warn}>Negative test: steps fail on purpose. An orange FAIL and errors in the console are expected.</color></size>\n");
            builder.Append($"\n<size=70%><color={Dim}>STEPS</color></size>\n<size=85%>");
            var lines = Timeline();
            if (lines.Count == 0) builder.Append($"<color={Dim}>(steps appear as the test starts them)</color>\n");
            int start = 0;
            if (lines.Count > VisibleLines)
            {
                int focus = lines.FindIndex(l => l.Open);
                start = Mathf.Clamp((focus < 0 ? lines.Count : focus) - 4, 0, lines.Count - VisibleLines);
            }
            if (start > 0) builder.Append($"<color={Dim}>... {start} earlier</color>\n");
            foreach (var line in lines.Skip(start).Take(VisibleLines))
            {
                string color = line.Current ? Now : line.Faded ? Dim : null;
                builder.Append(line.Label).Append("<indent=3.4em>")
                    .Append(color == null ? Escape(line.Text) : $"<color={color}>{Escape(line.Text)}</color>")
                    .Append(line.Measured == null ? string.Empty : $"  <color={Dim}>→ {Escape(line.Measured)}</color>").Append("</indent>\n");
            }
            int more = lines.Count - start - VisibleLines;
            if (more > 0) builder.Append($"<color={Dim}>... {more} more</color>\n");
            builder.Append("</size>");
            if (card.Verdict != null) builder.Append($"\n<size=110%><b><color={(card.Passed ? Good : Bad)}>{Escape(card.Verdict)}</color></b></size>");
            Caption(builder.ToString().TrimEnd('\n'));
        }

        private static string NowLabel => $"<color={Now}><b>>></b></color>";

        private static string Label(Outcome outcome)
        {
            switch (outcome)
            {
                case Outcome.Passed: return $"<color={Good}><b>PASS</b></color>";
                case Outcome.Failed: return $"<color={Bad}><b>FAIL</b></color>";
                case Outcome.FailedAsExpected: return $"<color={Warn}><b>FAIL</b></color>";
                case Outcome.Cancelled: return $"<color={Warn}><b>STOP</b></color>";
                case Outcome.Skipped: return $"<color={Dim}>skip</color>";
                default: return $"<color={Dim}>next</color>";
            }
        }

        private static string LabelText(Outcome outcome)
        {
            switch (outcome)
            {
                case Outcome.Passed: return "PASS";
                case Outcome.Failed: return "FAIL";
                case Outcome.FailedAsExpected: return "FAIL (expected)";
                case Outcome.Cancelled: return "STOP";
                case Outcome.Skipped: return "SKIP";
                default: return "OPEN";
            }
        }

        private static string Escape(string value) => string.IsNullOrEmpty(value) || !value.Contains('<') ? value : "<noparse>" + value + "</noparse>";

        // Console output of the Python suites must stay printable on legacy Windows code pages.
        private static string Plain(string value) => value.Replace("→", "->").Replace("•", "-").Replace("○", "...")
            .Replace("±", "+/-").Replace("×", "x").Replace("°", " deg").Replace("—", "-");

        private static string Shorten(string error)
        {
            if (string.IsNullOrWhiteSpace(error)) return "unknown error";
            var line = error.Split('\n')[0].Trim();
            int json = line.IndexOf(": [{", StringComparison.Ordinal);
            if (json > 0) line = line.Substring(0, json);
            return line.Length <= 160 ? line : line.Substring(0, 157) + "...";
        }

        private static string Evidence(CladJob job)
        {
            var mismatches = job.Evidence?.Mismatches;
            if (mismatches != null && mismatches.Length > 0)
                return string.Join("; ", mismatches.Select(m => $"{m.Property}: expected {Format(m.Expected)}, got {Format(m.Actual)}"));
            return Shorten(job.Error);
        }

        private static string Format(object value)
        {
            switch (value)
            {
                case null: return "nothing";
                case bool flag: return flag ? "true" : "false";
                case string text: return text;
                case float number: return F(number);
                case double number: return F((float)number);
                case IFormattable formattable: return formattable.ToString(null, Invariant);
                case Newtonsoft.Json.Linq.JObject json when json["x"] != null:
                    return $"({F((float)json["x"])}, {F((float)(json["y"] ?? 0))}, {F((float)(json["z"] ?? 0))})";
            }
            var type = value.GetType();
            var x = type.GetProperty("x");
            var y = type.GetProperty("y");
            var z = type.GetProperty("z");
            if (x != null && y != null && z != null)
                return $"({F(Convert.ToSingle(x.GetValue(value)))}, {F(Convert.ToSingle(y.GetValue(value)))}, {F(Convert.ToSingle(z.GetValue(value)))})";
            return JsonConvert.SerializeObject(value);
        }

        private static string F(float value) => value.ToString("0.###", Invariant);
        private static string Cm(float meters) => (meters * 100).ToString("0.#", Invariant) + " cm";
        private static string V(CladVector value) => $"({F(value.X)}, {F(value.Y)}, {F(value.Z)})";
        private static string HandName(CladHand hand) => hand == CladHand.Left ? "left" : "right";
        private static string Upper(string value) => string.IsNullOrEmpty(value) ? value : char.ToUpperInvariant(value[0]) + value.Substring(1);
        private static string Shape(HandshapeId shape) => Regex.Replace(shape.ToString(), "(?<!^)([A-Z])", " $1").ToLowerInvariant();

        /// <summary>A readable object name: "CLAD " prefixes dropped, text: targets shown as the button label.</summary>
        private static string Name(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "the scene";
            if (card != null && card.Names.TryGetValue(target, out var cached)) return cached;
            string name;
            if (target.StartsWith("text:", StringComparison.OrdinalIgnoreCase)) name = "\"" + target.Substring(5) + "\" button";
            else
            {
                var found = Resolve(target);
                name = found != null ? found.name : target.Substring(target.LastIndexOf('/') + 1);
                if (name.StartsWith("CLAD ", StringComparison.Ordinal)) name = name.Substring(5);
            }
            if (card != null) card.Names[target] = name;
            return name;
        }

        /// <summary>What a step verifies, in plain words, or null for steps that only act.</summary>
        private static string Expect(CladStep step)
        {
            string who = Name(step.Target);
            string hand = HandName(step.Hand);
            switch (step.Action)
            {
                case CladAction.Assert:
                    return who + " " + State(step);
                case CladAction.WaitUntil:
                    return $"Within {F(step.TimeoutSeconds)} s, {who} {State(step)}" +
                        (step.StableSeconds > 0 ? $", and stays so for {F(step.StableSeconds)} s" : string.Empty);
                case CladAction.Poke:
                    return $"{who} clicks exactly once when the {hand} index finger pushes it";
                case CladAction.Dwell:
                    return $"{who} clicks exactly once from looking at it for {F(step.Seconds ?? 3)} s";
                case CladAction.Grab:
                    return $"{who} is within near-grab reach of the {hand} hand";
                case CladAction.Drag:
                    return $"{who} follows the {hand} hand to {V(step.Position)} ±{Cm(step.Tolerance)}" +
                        (step.Rotation != null ? $", rotation {V(step.Rotation)} ±{F(step.AngleTolerance)}°" : string.Empty) +
                        ", and stays there after release";
                case CladAction.Scale:
                    return $"{who} scales ×{F(step.Factor ?? 1)} with two hands and keeps that size after release";
                case CladAction.Rotate:
                    return $"{who} turns {F(step.Degrees ?? 0)}° with two hands and keeps that rotation after release";
                case CladAction.SetSlider:
                    return $"{who} reads {F(step.SliderValue ?? 0)} ±{F(step.Tolerance)} after dragging its handle";
                case CladAction.Scroll:
                    return $"{who} scrolls to {(step.ScrollPosition == null ? "the requested position" : $"({F(step.ScrollPosition.X)}, {F(step.ScrollPosition.Y)})")} ±{F(step.Tolerance)}";
                default:
                    return null;
            }
        }

        private static string State(CladStep step)
        {
            if (step.Exists == false) return "does not exist";
            var parts = new List<string>();
            if (step.Active.HasValue) parts.Add(step.Active.Value ? "is active" : "is inactive");
            if (step.Toggled.HasValue) parts.Add(step.Toggled.Value ? "is toggled on" : "is toggled off");
            if (step.Selected.HasValue) parts.Add(step.Selected.Value ? "is selected" : "is not selected");
            if (step.Hovered.HasValue) parts.Add(step.Hovered.Value ? "is hovered" : "is not hovered");
            if (step.GazeHovered.HasValue) parts.Add(step.GazeHovered.Value ? "is looked at (gaze hover)" : "is not looked at");
            if (step.SelectionCount.HasValue) parts.Add($"is held by {step.SelectionCount.Value} interactor{(step.SelectionCount.Value == 1 ? string.Empty : "s")}");
            if (step.SelectionProgress.HasValue) parts.Add($"is pressed {(step.SelectionProgress.Value * 100).ToString("0", Invariant)}% ±{(step.Tolerance * 100).ToString("0.#", Invariant)}%");
            if (step.Clicks.HasValue) parts.Add($"has clicked exactly {step.Clicks.Value} time{(step.Clicks.Value == 1 ? string.Empty : "s")}");
            if (step.Position != null) parts.Add($"is at {V(step.Position)} ±{Cm(step.Tolerance)}");
            if (step.Rotation != null) parts.Add($"is rotated {V(step.Rotation)} ±{F(step.AngleTolerance)}°");
            if (step.Scale != null) parts.Add($"has scale {V(step.Scale)} ±{F(step.Tolerance)}");
            if (step.SliderValue.HasValue) parts.Add($"reads {F(step.SliderValue.Value)} ±{F(step.Tolerance)}");
            if (step.ScrollPosition != null) parts.Add($"is scrolled to ({F(step.ScrollPosition.X)}, {F(step.ScrollPosition.Y)}) ±{F(step.Tolerance)}");
            if (parts.Count == 0) return "exists";
            return parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        /// <summary>One plain sentence for what a step does.</summary>
        private static string Describe(CladStep step)
        {
            if (step == null) return "starting";
            string who = Name(step.Target);
            string hand = HandName(step.Hand);
            switch (step.Action)
            {
                case CladAction.Wait: return step.Seconds.HasValue ? $"Waits {F(step.Seconds.Value)} s" : $"Waits {step.Frames} frames";
                case CladAction.WaitUntil: return $"Waits until {who} reaches the expected state (at most {F(step.TimeoutSeconds)} s)";
                case CladAction.Assert: return $"Checks {who}";
                case CladAction.Hand:
                    if (step.Tracked == false) return $"Takes the {hand} hand out of tracking";
                    return $"Moves the {hand} hand" + (step.Shape.HasValue ? $" in a {Shape(step.Shape.Value)} shape" : string.Empty);
                case CladAction.Hands: return "Moves both hands";
                case CladAction.HideHand: return $"Takes the {hand} hand out of view (tracking lost)";
                case CladAction.AimHand: return $"Points the {hand} hand ray at {who}";
                case CladAction.Pinch: return $"The {hand} hand pinches and opens again (air tap)";
                case CladAction.PinchAmount: return $"The {hand} hand closes its pinch to {((step.Amount ?? 1) * 100).ToString("0", Invariant)}%";
                case CladAction.Release: return $"The {hand} hand opens its pinch";
                case CladAction.Camera: return "Moves the head (camera)";
                case CladAction.MoveCamera: return step.Position == null ? "Moves the head (camera)" : $"Moves the head (camera) by {V(step.Position)} m";
                case CladAction.LookAt: return $"Turns the head to look at {who}";
                case CladAction.Gaze:
                    if (step.Tracked == false) return "Eye tracking is lost";
                    if (step.FollowHead == true) return "The eyes follow the head again";
                    if (!string.IsNullOrWhiteSpace(step.Target)) return $"The eyes look at {who}";
                    return step.Position != null ? $"The eyes look at {V(step.Position)}" : "Eye tracking is on";
                case CladAction.Poke: return $"The {hand} index finger pushes {who}";
                case CladAction.Speech: return $"Says \"{step.Keyword}\" (simulated speech recognition)";
                case CladAction.Dwell: return $"The eyes rest on {who} for {F(step.Seconds ?? 3)} s (gaze dwell)";
                case CladAction.Grab: return $"The {hand} hand reaches for {who}";
                case CladAction.Drag: return $"The {hand} hand grabs {who}, moves it" + (step.Rotation != null ? ", turns it" : string.Empty) + " and lets go";
                case CladAction.Scale:
                    return $"Both hands grab {who} and {((step.Factor ?? 1) >= 1 ? "pull apart" : "push together")} to scale it ×{F(step.Factor ?? 1)}";
                case CladAction.Rotate: return $"Both hands grab {who} and turn it {F(step.Degrees ?? 0)}°";
                case CladAction.SetSlider: return $"The {hand} hand drags the handle of {who} to {F(step.SliderValue ?? 0)}";
                case CladAction.Scroll: return $"The {hand} hand ray drags {who} to scroll it";
                case CladAction.Screenshot: return "Takes a screenshot";
                default: return Upper(step.Action.ToString());
            }
        }

        /// <summary>The values a successful step produced, for the checked properties; null when there is nothing to measure.</summary>
        private static string Observe(CladStep step, TrackedJob tracked)
        {
            switch (step.Action)
            {
                case CladAction.Assert:
                case CladAction.WaitUntil:
                case CladAction.Scale:
                case CladAction.Rotate:
                case CladAction.SetSlider:
                case CladAction.Scroll:
                    break;
                default:
                    return null;
            }
            var target = Resolve(step.Target);
            if (target == null) return step.Exists == false ? "gone" : null;
            var transform = target.transform;
            var host = Host(target);
            var state = target.GetComponent<StatefulInteractable>();
            var parts = new List<string>();
            switch (step.Action)
            {
                case CladAction.Scale:
                    float before = tracked.StartScale.x;
                    return "scale " + Format(new { x = host.localScale.x, y = host.localScale.y, z = host.localScale.z }) +
                        (before > 0 ? $", ×{(host.localScale.x / before).ToString("0.00", Invariant)}" : string.Empty);
                case CladAction.Rotate:
                    return $"turned {Quaternion.Angle(tracked.StartRotation, host.rotation).ToString("0.#", Invariant)}°";
                case CladAction.SetSlider:
                    var slider = target.GetComponent<MrtkSlider>();
                    return slider == null ? null : "value " + F(slider.Value);
                case CladAction.Scroll:
                    var scroll = CladDiscovery.Scroll(target);
                    return scroll == null ? null : $"({F(scroll.normalizedPosition.x)}, {F(scroll.normalizedPosition.y)})";
            }
            if (step.Active.HasValue) parts.Add(target.activeInHierarchy ? "active" : "inactive");
            if (state != null)
            {
                if (step.Toggled.HasValue) parts.Add((bool)state.IsToggled ? "toggled on" : "toggled off");
                if (step.Selected.HasValue) parts.Add(state.isSelected ? "selected" : "not selected");
                if (step.Hovered.HasValue) parts.Add(state.isHovered ? "hovered" : "not hovered");
                if (step.GazeHovered.HasValue) parts.Add((bool)state.IsGazeHovered ? "looked at" : "not looked at");
                if (step.SelectionCount.HasValue) parts.Add($"{state.interactorsSelecting.Count} holding");
                if (step.SelectionProgress.HasValue) parts.Add($"pressed {(state.GetSelectionProgress() * 100).ToString("0", Invariant)}%");
                if (step.Clicks.HasValue)
                {
                    int clicks = CladScene.Clicks(state);
                    parts.Add($"{clicks} click{(clicks == 1 ? string.Empty : "s")}");
                }
            }
            if (step.Position != null) parts.Add(Cm(Vector3.Distance(step.Position.Value(), transform.position)) + " from target");
            if (step.Rotation != null) parts.Add(Quaternion.Angle(Quaternion.Euler(step.Rotation.Value()), transform.rotation).ToString("0.#", Invariant) + "° off");
            if (step.Scale != null) parts.Add("scale " + Format(new { x = transform.localScale.x, y = transform.localScale.y, z = transform.localScale.z }));
            if (step.SliderValue.HasValue && target.GetComponent<MrtkSlider>() is MrtkSlider value) parts.Add("value " + F(value.Value));
            if (step.ScrollPosition != null && CladDiscovery.Scroll(target) is UnityEngine.UI.ScrollRect rect)
                parts.Add($"({F(rect.normalizedPosition.x)}, {F(rect.normalizedPosition.y)})");
            return parts.Count == 0 ? (step.Exists == false ? "gone" : "exists") : string.Join(", ", parts);
        }

        private static double nextResolve;

        /// <summary>Outlines the object the running step acts on; red once the card has a failure.</summary>
        private static void UpdateHighlight()
        {
            var job = CladRunner.Current;
            bool ours = job != null && job.State == "running" && card.Jobs.Any(t => t.Job.Id == job.Id);
            string target = ours ? job.Step?.Target : null;
            if (!string.IsNullOrWhiteSpace(target) && target != highlightTarget)
            {
                highlightTarget = target;
                highlightObject = Resolve(target);
                nextResolve = EditorApplication.timeSinceStartup + 0.5;
            }
            else if (highlightTarget != null && highlightObject == null && EditorApplication.timeSinceStartup >= nextResolve)
            {
                highlightObject = Resolve(highlightTarget);
                nextResolve = EditorApplication.timeSinceStartup + 0.5;
            }
            if (highlightObject == null || !highlightObject.activeInHierarchy || !Corners(highlightObject))
            {
                if (highlight != null) highlight.SetActive(false);
                return;
            }
            if (highlight == null) CreateHighlight();
            highlight.SetActive(true);
            bool failed = card.Verdict != null ? !card.Passed : card.Jobs.Any(t => t.Job.State == "failed");
            var color = !failed ? HighlightColor : card.ExpectedFailure ? WarnColor : BadColor;
            for (int i = 0; i < EdgePath.Length; i++) outline.SetPosition(i, Box[EdgePath[i]]);
            outline.startColor = outline.endColor = color;
        }

        private static void CreateHighlight()
        {
            highlight = new GameObject(HighlightName) { layer = IgnoreRaycast };
            if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));
            outline = highlight.AddComponent<LineRenderer>();
            outline.sharedMaterial = lineMaterial;
            outline.useWorldSpace = true;
            outline.positionCount = EdgePath.Length;
            outline.widthMultiplier = 0.003f;
            outline.numCornerVertices = 2;
            outline.shadowCastingMode = ShadowCastingMode.Off;
            outline.receiveShadows = false;
        }

        // Oriented box for a single BoxCollider, else the world bounds of colliders, renderers or the RectTransform.
        private static bool Corners(GameObject target)
        {
            var colliders = target.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
            if (colliders.Length == 1 && colliders[0] is BoxCollider box)
            {
                for (int i = 0; i < 8; i++)
                    Box[i] = box.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            }
            else
            {
                Bounds? bounds = null;
                void Add(Bounds b) => bounds = bounds.HasValue ? Encapsulate(bounds.Value, b) : b;
                foreach (var collider in colliders) Add(collider.bounds);
                if (!bounds.HasValue)
                    foreach (var renderer in target.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.forceRenderingOff)) Add(renderer.bounds);
                if (!bounds.HasValue && target.transform is RectTransform rect)
                {
                    var corners = new Vector3[4];
                    rect.GetWorldCorners(corners);
                    var b = new Bounds(corners[0], Vector3.zero);
                    for (int i = 1; i < 4; i++) b.Encapsulate(corners[i]);
                    Add(b);
                }
                if (!bounds.HasValue) return false;
                Vector3 min = bounds.Value.min, max = bounds.Value.max;
                for (int i = 0; i < 8; i++)
                    Box[i] = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            }
            Vector3 middle = Vector3.zero;
            foreach (var corner in Box) middle += corner / Box.Length;
            for (int i = 0; i < Box.Length; i++)
            {
                var outward = Box[i] - middle;
                if (outward.sqrMagnitude > 1e-8f) Box[i] += outward.normalized * 0.004f;
            }
            return true;
        }

        private static Bounds Encapsulate(Bounds a, Bounds b)
        {
            a.Encapsulate(b);
            return a;
        }

        private static Transform Host(GameObject target)
        {
            if (target == null) return null;
            var manipulator = target.GetComponent<MixedReality.Toolkit.SpatialManipulation.ObjectManipulator>();
            return manipulator != null && manipulator.HostTransform != null ? manipulator.HostTransform : target.transform;
        }

        private static GameObject Resolve(string target)
        {
            try { return string.IsNullOrWhiteSpace(target) ? null : CladScene.Find(target, false); }
            catch (InvalidOperationException) { return null; }
        }

        private static bool IsRig(GameObject root) =>
            root.GetComponentInChildren<Camera>(true) != null || root.GetComponentInChildren<IXRInteractor>(true) != null;

        // A prop is the outermost interactable or canvas; scenery without either stays visible.
        private static IEnumerable<GameObject> Props(GameObject node)
        {
            if (node.GetComponent<StatefulInteractable>() != null || node.GetComponent<Canvas>() != null)
            {
                yield return node;
                yield break;
            }
            foreach (Transform child in node.transform)
                foreach (var prop in Props(child.gameObject))
                    yield return prop;
        }

        private static void RestoreCanvas(CanvasGroup group)
        {
            if (group != null && HiddenCanvases.TryGetValue(group, out var original))
            {
                if (original.added) UnityEngine.Object.Destroy(group);
                else group.alpha = original.alpha;
            }
            HiddenCanvases.Remove(group);
        }
    }
}
