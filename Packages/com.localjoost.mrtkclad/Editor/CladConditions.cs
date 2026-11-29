using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.UX;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LocalJoost.MRTKCLAD
{
    public sealed class CladMismatch
    {
        public string Property;
        public object Expected;
        public object Actual;
        public float? Tolerance;
    }

    internal sealed class CladAssertionException : InvalidOperationException
    {
        internal readonly CladMismatch[] Mismatches;
        internal CladAssertionException(string message, IEnumerable<CladMismatch> mismatches)
            : base(message + ": " + JsonConvert.SerializeObject(mismatches)) { Mismatches = mismatches.ToArray(); }
    }

    internal static class CladConditions
    {
        internal static CladMismatch[] Evaluate(CladStep step, Transform poseTarget = null, CladScene.TargetCache cache = null)
        {
            var mismatches = new List<CladMismatch>();
            void Check(string name, object expected, object actual, bool matches, float? tolerance = null)
            {
                if (!matches) mismatches.Add(new CladMismatch { Property = name, Expected = expected, Actual = actual, Tolerance = tolerance });
            }
            var target = cache != null ? cache.Find(step.Target) : CladScene.Find(step.Target, false);
            bool exists = target != null;
            Check("exists", step.Exists ?? true, exists, exists == (step.Exists ?? true));
            if (!exists || step.Exists == false) return mismatches.ToArray();
            var transform = poseTarget != null ? poseTarget : target.transform;
            if (step.Active.HasValue) Check("active", step.Active.Value, target.activeInHierarchy, target.activeInHierarchy == step.Active);
            if (step.Position != null) Check("position", CladScene.Vector(step.Position.Value()), CladScene.Vector(transform.position),
                Vector3.Distance(step.Position.Value(), transform.position) <= step.Tolerance, step.Tolerance);
            if (step.Rotation != null) Check("rotation", CladScene.Vector(step.Rotation.Value()), CladScene.Vector(transform.eulerAngles),
                Quaternion.Angle(Quaternion.Euler(step.Rotation.Value()), transform.rotation) <= step.AngleTolerance, step.AngleTolerance);
            if (step.Scale != null) Check("scale", CladScene.Vector(step.Scale.Value()), CladScene.Vector(transform.localScale),
                Vector3.Distance(step.Scale.Value(), transform.localScale) <= step.Tolerance, step.Tolerance);
            if (step.SliderValue.HasValue)
            {
                var slider = target.GetComponent<Slider>();
                if (slider == null) throw new InvalidOperationException("sliderValue requires an MRTK Slider on " + step.Target);
                Check("sliderValue", step.SliderValue.Value, slider.Value, Mathf.Abs(slider.Value - step.SliderValue.Value) <= step.Tolerance, step.Tolerance);
            }
            if (step.ScrollPosition != null)
            {
                var scroll = CladDiscovery.Scroll(target);
                if (scroll == null) throw new InvalidOperationException("scrollPosition requires a ScrollRect or MRTK Scrollable on " + step.Target);
                var actual = new Vector3(scroll.normalizedPosition.x, scroll.normalizedPosition.y, 0);
                Check("scrollPosition", CladScene.Vector(step.ScrollPosition.Value()), CladScene.Vector(actual),
                    Vector3.Distance(actual, step.ScrollPosition.Value()) <= step.Tolerance, step.Tolerance);
            }
            if (step.Toggled.HasValue || step.Selected.HasValue || step.Hovered.HasValue || step.GazeHovered.HasValue ||
                step.Clicks.HasValue || step.SelectionCount.HasValue || step.SelectionProgress.HasValue)
            {
                var state = target.GetComponent<StatefulInteractable>();
                if (state == null) throw new InvalidOperationException("State expectations require a StatefulInteractable on " + step.Target);
                if (step.Toggled.HasValue) Check("toggled", step.Toggled.Value, (bool)state.IsToggled, state.IsToggled == step.Toggled.Value);
                if (step.Selected.HasValue) Check("selected", step.Selected.Value, state.isSelected, state.isSelected == step.Selected.Value);
                if (step.Hovered.HasValue) Check("hovered", step.Hovered.Value, state.isHovered, state.isHovered == step.Hovered.Value);
                if (step.GazeHovered.HasValue) Check("gazeHovered", step.GazeHovered.Value, (bool)state.IsGazeHovered, state.IsGazeHovered == step.GazeHovered.Value);
                if (step.SelectionCount.HasValue) Check("selectionCount", step.SelectionCount.Value, state.interactorsSelecting.Count,
                    state.interactorsSelecting.Count == step.SelectionCount.Value);
                if (step.SelectionProgress.HasValue) Check("selectionProgress", step.SelectionProgress.Value, state.GetSelectionProgress(),
                    Mathf.Abs(state.GetSelectionProgress() - step.SelectionProgress.Value) <= step.Tolerance, step.Tolerance);
                if (step.Clicks.HasValue)
                {
                    int clicks = CladScene.Clicks(state);
                    Check("clicks", step.Clicks.Value, clicks, clicks == step.Clicks.Value);
                }
            }
            return mismatches.ToArray();
        }

        internal static IEnumerator Wait(CladStep step, Transform poseTarget = null)
        {
            double deadline = EditorApplication.timeSinceStartup + step.TimeoutSeconds;
            double? stableSince = null;
            bool hasHost = !ReferenceEquals(poseTarget, null);
            var cache = new CladScene.TargetCache();
            while (true)
            {
                if (hasHost && (poseTarget == null || !poseTarget.gameObject.activeInHierarchy))
                    throw new InvalidOperationException("The manipulation host disappeared or was disabled during convergence.");
                var mismatches = Evaluate(step, poseTarget, cache);
                double now = EditorApplication.timeSinceStartup;
                if (mismatches.Length == 0)
                {
                    stableSince ??= now;
                    if (now - stableSince.Value >= step.StableSeconds) yield break;
                }
                else stableSince = null;
                if (now >= deadline)
                    throw new CladAssertionException("WaitUntil timed out for " + step.Target + " (stableSeconds=" + step.StableSeconds + ")", mismatches);
                yield return null;
            }
        }
    }
}
