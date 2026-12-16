using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using MixedReality.Toolkit.UX.Experimental;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Slider = MixedReality.Toolkit.UX.Slider;

namespace LocalJoost.MRTKCLAD.Tests
{
    public static class CladAdvancedFixtures
    {
        private static readonly List<GameObject> Created = new List<GameObject>();
        private static Action scheduled;
        private static double due;
        private static Transform moving;
        private static Vector3 movingOrigin;
        private static double movementStart;

        public static object Create()
        {
            if (!EditorApplication.isPlaying || Created.Count != 0) throw new InvalidOperationException("Use a fresh CladTestScene Play session.");
            try
            {
                var host = new GameObject("CLAD Offset Host");
                Created.Add(host);
                host.transform.position = new Vector3(-0.2f, -0.15f, 0.65f);
                var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
                child.name = "CLAD Offset Handle";
                child.transform.SetParent(host.transform, false);
                child.transform.localPosition = new Vector3(0.06f, 0, 0);
                child.transform.localScale = Vector3.one * 0.1f;
                var manipulation = child.AddComponent<ObjectManipulator>();
                manipulation.HostTransform = host.transform;
                manipulation.AllowedInteractionTypes = InteractionFlags.Near;
                manipulation.SmoothingNear = true;
                manipulation.MoveLerpTime = manipulation.RotateLerpTime = 0.04f;

                var constrained = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Created.Add(constrained);
                constrained.name = "CLAD Constrained Fixture";
                constrained.transform.position = new Vector3(0.25f, -0.2f, 0.65f);
                constrained.transform.localScale = Vector3.one * .12f;
                var constraint = constrained.AddComponent<MoveAxisConstraint>();
                constraint.ConstraintOnMovement = AxisFlags.XAxis;
                var constrainedManipulation = constrained.AddComponent<ObjectManipulator>();
                constrainedManipulation.SmoothingNear = false;
                constrainedManipulation.AllowedInteractionTypes = InteractionFlags.Near;

                var source = GameObject.Find("ToggleButton") ?? throw new InvalidOperationException("CladTestScene ToggleButton was not found.");
                var labelled = UnityEngine.Object.Instantiate(source);
                Created.Add(labelled);
                labelled.name = "CLAD Labelled Fixture";
                labelled.transform.position = new Vector3(0, .2f, .7f);
                var texts = labelled.GetComponentsInChildren<TMP_Text>(true);
                if (texts.Length == 0)
                {
                    var caption = new GameObject("CLAD Caption", typeof(TextMeshPro));
                    caption.transform.SetParent(labelled.transform, false);
                    texts = caption.GetComponents<TMP_Text>();
                }
                foreach (var text in texts) text.text = "CLAD Confirm";

                var cards = CardList(source);
                Created.Add(cards);

                var sliderParent = new GameObject("CLAD Slider Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                Created.Add(sliderParent);
                sliderParent.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                sliderParent.transform.localScale = Vector3.one * .001f;
                sliderParent.transform.position = new Vector3(0, -.05f, .65f);
                var sliderObject = InstantiatePrefab("f64620d502cdf0f429efa27703913cb7");
                sliderObject.transform.SetParent(sliderParent.transform, false);
                var sliderRect = (RectTransform)sliderObject.transform;
                sliderRect.sizeDelta = new Vector2(200, sliderRect.sizeDelta.y);
                var slider = sliderObject.GetComponentInChildren<Slider>();
                slider.name = "CLAD Slider Fixture";
                slider.IsTouchable = false;
                slider.Value = .5f;
                sliderParent.SetActive(false);

                var scrolling = InstantiatePrefab("5fded42d542378f4c9d2991767eb039b");
                Created.Add(scrolling);
                scrolling.name = "CLAD Scroll Canvas";
                scrolling.transform.position = new Vector3(0, 0, .75f);
                var scroll = scrolling.GetComponentInChildren<Scrollable>();
                if (scroll == null || scroll.ScrollRect == null) throw new InvalidOperationException("Installed scroll test prefab has no configured Scrollable.");
                scroll.name = "CLAD Scroll Fixture";
                scroll.ScrollRect.inertia = false;
                scrolling.SetActive(false);
                return new { handle = child.name, host = host.name, constrained = constrained.name, label = labelled.name, cards = cards.name,
                    slider = slider.name, sliderParent = sliderParent.name, scroll = scroll.name, scrollParent = scrolling.name };
            }
            catch { Cleanup(); throw; }
        }

        /// <summary>
        /// A paged list as apps build it: two cards whose caption sits beside the button instead of on it, the same caption on
        /// both, and the second card scrolled out of the RectMask2D viewport.
        /// </summary>
        private static GameObject CardList(GameObject buttonSource)
        {
            var canvas = new GameObject("CLAD Card List", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var canvasRect = (RectTransform)canvas.transform;
            canvasRect.sizeDelta = new Vector2(200, 300);
            canvasRect.localScale = Vector3.one * .001f;
            canvasRect.position = new Vector3(-.4f, 0, .7f);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            var viewportRect = (RectTransform)viewport.transform;
            viewportRect.SetParent(canvasRect, false);
            viewportRect.sizeDelta = new Vector2(200, 120);
            viewportRect.anchoredPosition = new Vector2(0, 80);
            Card(viewportRect, "CLAD Card A", Vector2.zero, buttonSource);
            Card(viewportRect, "CLAD Card B", new Vector2(0, -150), buttonSource);
            return canvas;
        }

        private static void Card(RectTransform viewport, string name, Vector2 position, GameObject buttonSource)
        {
            var card = new GameObject(name, typeof(RectTransform));
            var cardRect = (RectTransform)card.transform;
            cardRect.SetParent(viewport, false);
            cardRect.sizeDelta = new Vector2(180, 100);
            cardRect.anchoredPosition = position;
            var caption = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
            var captionRect = (RectTransform)caption.transform;
            captionRect.SetParent(cardRect, false);
            captionRect.sizeDelta = new Vector2(180, 30);
            captionRect.anchoredPosition = new Vector2(0, 30);
            var text = caption.GetComponent<TextMeshProUGUI>();
            text.text = "CLAD Card Caption";
            text.fontSize = 18;
            var button = UnityEngine.Object.Instantiate(buttonSource, cardRect.position + Vector3.down * .015f, buttonSource.transform.rotation);
            button.name = name.Replace("Card", "Card Button");
            foreach (var label in button.GetComponentsInChildren<TMP_Text>(true)) label.text = "";
            button.transform.SetParent(cardRect, true);
        }

        private static GameObject InstantiatePrefab(string guid)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab == null) throw new InvalidOperationException("Installed MRTK test/sample prefab unavailable: " + guid);
            return UnityEngine.Object.Instantiate(prefab);
        }

        public static void Activate(string name, bool active)
        {
            Created.Single(o => o != null && o.name == name).SetActive(active);
        }

        public static void OccludeLabel(bool enabled)
        {
            var blocker = Created.FirstOrDefault(o => o != null && o.name == "CLAD Gaze Occluder");
            if (blocker == null)
            {
                blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Created.Add(blocker);
                blocker.name = "CLAD Gaze Occluder";
                blocker.transform.position = new Vector3(0, .14f, .49f);
                blocker.transform.localScale = Vector3.one * .12f;
                blocker.AddComponent<StatefulInteractable>();
            }
            blocker.SetActive(enabled);
        }

        public static object SliderPose()
        {
            var slider = Created.SelectMany(o => o.GetComponentsInChildren<Slider>(true)).Single();
            Vector3 destination = Vector3.Lerp(slider.SliderStart.position, slider.SliderEnd.position, .8f);
            return new { start = CladScene.Vector(slider.HandleTransform.position), destination = CladScene.Vector(destination) };
        }

        public static object ScrollPose()
        {
            var scroll = Created.SelectMany(o => o.GetComponentsInChildren<Scrollable>(true)).Single();
            var button = scroll.GetComponentInChildren<PressableButton>();
            return new { target = "#" + button.gameObject.GetInstanceID(), start = CladScene.Vector(button.transform.position),
                destination = CladScene.Vector(button.transform.position - Vector3.right * (scroll.DeadZone + .08f)),
                initial = CladScene.Vector(new Vector3(scroll.ScrollRect.normalizedPosition.x, scroll.ScrollRect.normalizedPosition.y, 0)) };
        }

        public static void DelayedVisibility(string name, bool active, double seconds)
        {
            var target = Created.Single(o => o != null && o.name == name);
            scheduled = () => { if (target != null) target.SetActive(active); };
            due = EditorApplication.timeSinceStartup + seconds;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void MoveGazeTarget(string name)
        {
            moving = GameObject.Find(name).transform;
            movingOrigin = moving.position;
            movementStart = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) { Cleanup(); return; }
            if (scheduled != null && EditorApplication.timeSinceStartup >= due)
            {
                var action = scheduled;
                scheduled = null;
                action();
            }
            if (moving != null)
                moving.position = movingOrigin + Vector3.right * (.015f * Mathf.Sin((float)(EditorApplication.timeSinceStartup - movementStart)));
        }

        public static void Cleanup()
        {
            EditorApplication.update -= Tick;
            scheduled = null;
            moving = null;
            foreach (var item in Created.AsEnumerable().Reverse()) if (item != null) UnityEngine.Object.DestroyImmediate(item);
            Created.Clear();
        }
    }
}
