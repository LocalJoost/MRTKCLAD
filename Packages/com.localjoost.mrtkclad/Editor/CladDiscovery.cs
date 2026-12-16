using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using MixedReality.Toolkit.UX.Experimental;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Slider = MixedReality.Toolkit.UX.Slider;

namespace LocalJoost.MRTKCLAD
{
    internal static class CladDiscovery
    {
        /// <summary>
        /// Objects showing <paramref name="text"/> (exact, or a substring with <paramref name="contains"/>), each resolved to its
        /// owning interactable/control. When several match, those whose text is clipped away (other list pages) are left out.
        /// </summary>
        internal static IEnumerable<GameObject> TextTargets(string text, bool contains = false)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("text: requires a nonempty label.");
            var matches = CladScene.Objects().Where(o => OwnText(o).Any(t => TextMatches(t, text, contains)))
                .Select(o => (label: o, owner: o.GetComponentInParent<XRBaseInteractable>(true)?.gameObject ??
                    o.GetComponentInParent<Selectable>(true)?.gameObject ?? o)).ToArray();
            if (matches.Select(m => m.owner).Distinct().Count() > 1 && matches.Any(m => Visible(m.label)))
                matches = matches.Where(m => Visible(m.label)).ToArray();
            return matches.Select(m => m.owner).Distinct();
        }

        internal static bool TextMatches(string shown, string text, bool contains)
        {
            return contains ? shown.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 : string.Equals(shown, text, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Active and, for UI, not clipped away by a RectMask2D or Mask (such as another page of a scrolled list).</summary>
        internal static bool Visible(GameObject target)
        {
            if (!target.activeInHierarchy) return false;
            if (!(target.transform is RectTransform rect)) return true;
            Vector3 center = rect.TransformPoint(rect.rect.center);
            return rect.GetComponentsInParent<RectMask2D>().Select(m => m.rectTransform)
                .Concat(rect.GetComponentsInParent<Mask>().Where(m => m.enabled).Select(m => m.rectTransform))
                .All(mask => mask.rect.Contains(mask.InverseTransformPoint(center)));
        }

        /// <summary>
        /// The one active interactable that a label without its own belongs to: the label's nearest ancestor that contains exactly
        /// one, as with a card whose caption sits beside its button. Null when the first ancestor with any contains several.
        /// </summary>
        internal static StatefulInteractable LabelOwner(GameObject label)
        {
            for (var parent = label.transform.parent; parent != null; parent = parent.parent)
            {
                var candidates = parent.GetComponentsInChildren<StatefulInteractable>().Where(i => i.isActiveAndEnabled).Take(2).ToArray();
                if (candidates.Length > 0) return candidates.Length == 1 ? candidates[0] : null;
            }
            return null;
        }

        private static IEnumerable<string> OwnText(GameObject target)
        {
            return target.GetComponents<TMP_Text>().Select(t => t.text)
                .Concat(target.GetComponents<Text>().Select(t => t.text)).Where(t => !string.IsNullOrEmpty(t));
        }

        /// <summary>
        /// Whether the object shows text containing <paramref name="label"/> itself or, for an interactable or UI control, in its
        /// caption. Plain containers do not match on the texts below them.
        /// </summary>
        internal static bool ShowsLabel(GameObject target, string label)
        {
            bool control = target.GetComponent<XRBaseInteractable>() != null || target.GetComponent<Selectable>() != null;
            return (control ? Labels(target) : OwnText(target)).Any(t => TextMatches(t, label, true));
        }

        internal static string[] Labels(GameObject target)
        {
            return target.GetComponentsInChildren<Transform>(true)
                .Where(t => (t.GetComponentInParent<XRBaseInteractable>(true)?.gameObject ?? target) == target)
                .SelectMany(t => OwnText(t.gameObject)).Distinct().ToArray();
        }

        internal static string[] Capabilities(GameObject target)
        {
            var result = new List<string>();
            var state = target.GetComponent<StatefulInteractable>();
            if (target.GetComponent<XRBaseInteractable>() != null) result.Add("interactable");
            if (target.GetComponent<PressableButton>() != null) result.Add("poke");
            if (state != null) result.Add("grab");
            if (target.GetComponent<ObjectManipulator>() != null) result.Add("drag");
            if (target.GetComponent<Slider>() != null) result.Add("slider");
            if (Scroll(target) != null) result.Add("scroll");
            if (state != null && state.AllowSelectByVoice) result.Add("speech");
            if (state != null && state.UseGazeDwell) result.Add("dwell");
            return result.ToArray();
        }

        internal static ScrollRect Scroll(GameObject target)
        {
            return target.GetComponent<ScrollRect>() ?? target.GetComponent<Scrollable>()?.ScrollRect;
        }

        internal static Collider[] Colliders(GameObject target)
        {
            var interactable = target.GetComponent<XRBaseInteractable>();
            var candidates = interactable != null && interactable.colliders.Count > 0
                ? interactable.colliders : target.GetComponentsInChildren<Collider>().ToList();
            return candidates.Where(c => c != null && c.enabled && c.gameObject.activeInHierarchy &&
                (interactable == null || c.GetComponentInParent<XRBaseInteractable>() == interactable || interactable.colliders.Contains(c)))
                .Distinct().ToArray();
        }

        internal static Collider PrimaryCollider(GameObject target)
        {
            var collider = Colliders(target).OrderByDescending(c => c.bounds.size.sqrMagnitude).FirstOrDefault();
            if (collider == null) throw new InvalidOperationException("No enabled interaction collider for " + CladScene.Path(target));
            if (collider is MeshCollider mesh && !mesh.convex)
                throw new InvalidOperationException("Automatic contact requires a primitive or convex collider; supply an explicit Grab contact for " + CladScene.Path(target));
            return collider;
        }

        /// <summary>
        /// Default grab points stay this far outside the collider surface so a pinching hand does not sink into the object.
        /// MRTK's grab interactor detects targets with a 5 cm trigger sphere, so the target is still near-hovered.
        /// </summary>
        internal const float GrabClearance = 0.015f;

        /// <summary>Grab point on the side of the target's primary collider that faces <paramref name="from"/>.</summary>
        internal static Vector3 Contact(GameObject target, Vector3 from)
        {
            var collider = PrimaryCollider(target);
            return Surface(collider, from - collider.bounds.center);
        }

        /// <summary>Collider surface point on the line from its centre in the <paramref name="outward"/> direction, lifted <see cref="GrabClearance"/> off the surface.</summary>
        internal static Vector3 Surface(Collider collider, Vector3 outward)
        {
            var bounds = collider.bounds;
            Vector3 direction = outward.sqrMagnitude > 0.000001f ? outward.normalized : Vector3.back;
            float reach = bounds.extents.magnitude * 2 + 1;
            // Cast inward through the centre: unlike ClosestPoint from outside, this stays on that line for rotated colliders instead of snapping to an edge or corner.
            Vector3 surface = collider.Raycast(new Ray(bounds.center + direction * reach, -direction), out var hit, reach)
                ? hit.point
                : collider.ClosestPoint(bounds.center + direction * reach);
            return surface + direction * GrabClearance;
        }

        /// <summary>Whether a ray from <paramref name="origin"/> reaches <paramref name="point"/> without first hitting an unrelated collider.</summary>
        internal static object LineOfSight(GameObject target, Vector3 origin, Vector3 point)
        {
            Vector3 direction = point - origin;
            float distance = direction.magnitude;
            if (distance < 0.0001f) return new { clear = true, blocker = (string)null };
            var hits = Physics.RaycastAll(origin, direction / distance, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)
                .OrderBy(h => h.distance);
            foreach (var hit in hits)
            {
                var hitObject = hit.collider.gameObject;
                if (hitObject == target || hitObject.transform.IsChildOf(target.transform) || target.transform.IsChildOf(hitObject.transform)) continue;
                return new { clear = false, blocker = CladScene.Path(hitObject) };
            }
            return new { clear = true, blocker = (string)null };
        }

        internal static object Geometry(GameObject target)
        {
            var colliders = Colliders(target);
            if (colliders.Length == 0) return null;
            var bounds = colliders[0].bounds;
            foreach (var collider in colliders.Skip(1)) bounds.Encapsulate(collider.bounds);
            var primary = colliders.OrderByDescending(c => c.bounds.size.sqrMagnitude).First();
            bool supported = !(primary is MeshCollider mesh) || mesh.convex;
            var camera = Camera.main;
            Vector3? viewport = camera == null ? (Vector3?)null : camera.WorldToViewportPoint(bounds.center);
            return new
            {
                center = CladScene.Vector(bounds.center), size = CladScene.Vector(bounds.size),
                grabContact = supported ? CladScene.Vector(Surface(primary, camera == null ? Vector3.back : camera.transform.position - primary.bounds.center)) : null,
                viewport = viewport.HasValue ? CladScene.Vector(viewport.Value) : null,
                centerInView = viewport.HasValue && viewport.Value.z > 0 && viewport.Value.x >= 0 && viewport.Value.x <= 1 &&
                    viewport.Value.y >= 0 && viewport.Value.y <= 1,
                colliderCount = colliders.Length,
                lineOfSight = camera == null ? null : LineOfSight(target, camera.transform.position, bounds.center)
            };
        }
    }
}
