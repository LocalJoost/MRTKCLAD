using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.UX;
using MixedReality.Toolkit.SpatialManipulation;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using Object = UnityEngine.Object;

namespace LocalJoost.MRTKCLAD
{
    internal static class CladScene
    {
        private sealed class ClickWatch
        {
            public StatefulInteractable Target;
            public UnityAction Listener;
            public int Count;
        }

        private static readonly Dictionary<int, ClickWatch> Watches = new Dictionary<int, ClickWatch>();

        internal static IEnumerable<GameObject> Objects()
        {
            return Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.gameObject.scene.IsValid() && t.gameObject.scene.isLoaded)
                .Select(t => t.gameObject);
        }

        internal static string Path(GameObject target)
        {
            string path = target.name;
            for (var parent = target.transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }

        /// <summary>
        /// Resolves a target: #instanceId, text:label, then exact hierarchy path, exact name, and finally a path suffix
        /// ("Panel/Button" matches ".../Panel/Button"). Each level must be unambiguous; the first level with a match wins.
        /// </summary>
        internal static GameObject Find(string target, bool required = true)
        {
            if (string.IsNullOrWhiteSpace(target)) throw new ArgumentException("target cannot be empty.");
            GameObject[] matches;
            if (TextSelector(target, out string text, out bool contains)) matches = CladDiscovery.TextTargets(text, contains).Take(2).ToArray();
            else if (target[0] == '#') matches = Objects().Where(o => "#" + o.GetInstanceID() == target).Take(1).ToArray();
            else
            {
                var candidates = Objects().Where(o => target.EndsWith(o.name, StringComparison.Ordinal))
                    .Select(o => (o, path: Path(o))).ToArray();
                matches = Array.Empty<GameObject>();
                foreach (Func<(GameObject o, string path), bool> level in new Func<(GameObject o, string path), bool>[]
                {
                    c => c.path == target,
                    c => c.o.name == target,
                    c => target.Contains('/') && c.path.EndsWith("/" + target, StringComparison.Ordinal)
                })
                {
                    matches = candidates.Where(level).Select(c => c.o).Take(2).ToArray();
                    if (matches.Length > 0) break;
                }
            }
            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous target '" + target + "'. Use a longer path or #instanceId from clad_inspect.");
            if (matches.Length == 0 && required) throw new InvalidOperationException("Scene target not found: " + target);
            return matches.FirstOrDefault();
        }

        /// <summary>text:Label (exact) or text~:part (case-insensitive substring).</summary>
        internal static bool TextSelector(string target, out string text, out bool contains)
        {
            contains = target.StartsWith("text~:", StringComparison.OrdinalIgnoreCase);
            text = contains ? target.Substring(6) : target.StartsWith("text:", StringComparison.OrdinalIgnoreCase) ? target.Substring(5) : null;
            return text != null;
        }

        /// <summary>
        /// The interactable on <paramref name="target"/>. A text selector whose label has no interactable of its own falls back to
        /// the single interactable beside it (<see cref="CladDiscovery.LabelOwner"/>).
        /// </summary>
        internal static T Interactable<T>(string target) where T : StatefulInteractable
        {
            var found = Find(target);
            var own = found.GetComponent<T>();
            if (own != null || !TextSelector(target, out _, out _) || found.GetComponent<StatefulInteractable>() != null) return own;
            return CladDiscovery.LabelOwner(found) as T;
        }

        /// <summary>Whether a previously resolved object still answers to the target, so repeated evaluation can skip a full scene search.</summary>
        internal static bool Matches(GameObject candidate, string target)
        {
            if (candidate == null || string.IsNullOrWhiteSpace(target)) return false;
            if (TextSelector(target, out string text, out bool contains))
                return CladDiscovery.Labels(candidate).Any(l => CladDiscovery.TextMatches(l, text, contains));
            if (target[0] == '#') return "#" + candidate.GetInstanceID() == target;
            string path = Path(candidate);
            return path == target || candidate.name == target || target.Contains('/') && path.EndsWith("/" + target, StringComparison.Ordinal);
        }

        /// <summary>Caches a resolved target for polling loops; re-resolves when the object is destroyed or no longer matches.</summary>
        internal sealed class TargetCache
        {
            private string target;
            private GameObject resolved;

            internal GameObject Find(string name)
            {
                if (name == target && Matches(resolved, name)) return resolved;
                target = name;
                resolved = CladScene.Find(name, false);
                return resolved;
            }
        }

        private static readonly List<XRInteractionManager> Managers = new List<XRInteractionManager>();

        internal static void WatchAll()
        {
            foreach (var target in Objects().SelectMany(o => o.GetComponents<StatefulInteractable>())) Watch(target);
            // Count clicks on interactables spawned after the session started (dialogs, list items) from their first frame.
            foreach (var manager in Object.FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
            {
                if (Managers.Contains(manager)) continue;
                manager.interactableRegistered += OnRegistered;
                Managers.Add(manager);
            }
        }

        private static void OnRegistered(InteractableRegisteredEventArgs args)
        {
            if (args.interactableObject is StatefulInteractable target && target != null) Watch(target);
        }

        internal static void Watch(StatefulInteractable target)
        {
            int id = target.GetInstanceID();
            if (Watches.ContainsKey(id)) return;
            var watch = new ClickWatch { Target = target };
            watch.Listener = () => watch.Count++;
            Watches.Add(id, watch);
            target.OnClicked.AddListener(watch.Listener);
        }

        internal static int Clicks(StatefulInteractable target)
        {
            Watch(target);
            return Watches[target.GetInstanceID()].Count;
        }

        internal static Func<int> ClickCounter(StatefulInteractable target)
        {
            Watch(target);
            var watch = Watches[target.GetInstanceID()];
            return () => watch.Count;
        }

        internal static void ClearWatches()
        {
            foreach (var watch in Watches.Values)
                if (watch.Target != null) watch.Target.OnClicked.RemoveListener(watch.Listener);
            Watches.Clear();
            foreach (var manager in Managers)
                if (manager != null) manager.interactableRegistered -= OnRegistered;
            Managers.Clear();
        }

        internal static object Describe(GameObject target)
        {
            var interactable = target.GetComponent<StatefulInteractable>();
            var manipulation = target.GetComponent<ObjectManipulator>();
            var slider = target.GetComponent<Slider>();
            var scroll = CladDiscovery.Scroll(target);
            return new
            {
                target = "#" + target.GetInstanceID(), path = Path(target), scene = target.scene.name,
                active = target.activeInHierarchy, visible = CladDiscovery.Visible(target), position = Vector(target.transform.position),
                rotation = Vector(target.transform.eulerAngles), scale = Vector(target.transform.localScale),
                labels = CladDiscovery.Labels(target), capabilities = CladDiscovery.Capabilities(target), geometry = CladDiscovery.Geometry(target),
                sliderValue = slider == null ? (float?)null : slider.Value,
                scrollPosition = scroll == null ? null : Vector(new Vector3(scroll.normalizedPosition.x, scroll.normalizedPosition.y, 0)),
                manipulation = manipulation == null ? null : new
                {
                    host = "#" + manipulation.HostTransform.gameObject.GetInstanceID(), hostPath = Path(manipulation.HostTransform.gameObject),
                    position = Vector(manipulation.HostTransform.position), rotation = Vector(manipulation.HostTransform.eulerAngles),
                    scale = Vector(manipulation.HostTransform.localScale), smoothingNear = manipulation.SmoothingNear,
                    smoothingFar = manipulation.SmoothingFar, allowedInteractions = manipulation.AllowedInteractionTypes.ToString(),
                    selectionMode = manipulation.selectMode.ToString(),
                    constraints = manipulation.HostTransform.GetComponents<TransformConstraint>().Where(c => c.isActiveAndEnabled)
                        .Select(c => c.GetType().FullName).ToArray()
                },
                components = target.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().FullName).ToArray(),
                interactable = interactable == null ? null : new
                {
                    enabled = interactable.isActiveAndEnabled, selected = interactable.isSelected,
                    hovered = interactable.isHovered, gazeHovered = (bool)interactable.IsGazeHovered, toggled = (bool)interactable.IsToggled,
                    selectionProgress = interactable.GetSelectionProgress(), selectionCount = interactable.interactorsSelecting.Count,
                    speechKeyword = interactable.SpeechRecognitionKeyword, voiceEnabled = interactable.AllowSelectByVoice,
                    voiceRequiresFocus = interactable.VoiceRequiresFocus,
                    gazeDwellEnabled = interactable.UseGazeDwell, gazeDwellTime = interactable.GazeDwellTime,
                    clicks = CladSession.Active ? (int?)Clicks(interactable) : null
                }
            };
        }

        internal static object Vector(Vector3 value) => new { x = value.x, y = value.y, z = value.z };

        internal static void Assert(CladStep step)
        {
            var mismatches = CladConditions.Evaluate(step);
            if (mismatches.Length != 0) throw new CladAssertionException("Assertion failed for " + step.Target, mismatches);
        }

        internal static Vector3 ButtonPoint(PressableButton button, float distance)
        {
            return button.DistanceSpaceMode == PressableButton.SpaceMode.Local
                ? button.transform.TransformPoint(new Vector3(0, 0, distance))
                : button.transform.position + button.transform.forward * distance;
        }
    }
}
