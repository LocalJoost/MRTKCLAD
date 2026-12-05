using System;
using System.IO;
using LocalJoost.MRTKCLAD.Samples;
using MixedReality.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LocalJoost.MRTKCLAD.Dev
{
    /// <summary>
    /// Development-only builder for the Interaction Demos sample scene (not shipped). Rebuilds the scene from MRTK's own rig and UX prefabs,
    /// so the layout stays reproducible: four stations one metre apart, each with an information panel and the objects under test placed
    /// so that no text ever covers what a sequence pokes, grabs or looks at. The far-ray demos use the Buttons and Hands stations from further back.
    /// Run it in this project (MRTK 4): it also writes the scene for MRTK 3.x, which differs only in the rig prefab it refers to.
    /// </summary>
    public static class SampleSceneBuilder
    {
        public const string SampleRoot = "Assets/Samples/MRTKCLAD/1.0.0/Interaction Demos";
        public const string ScenePath = SampleRoot + "/Scenes/InteractionDemos.unity";
        public const string Mrtk3ScenePath = SampleRoot + "/Scenes/InteractionDemos-MRTK3.unity";
        private const string MaterialRoot = SampleRoot + "/Materials";
        private const string RigPath = "Packages/org.mixedrealitytoolkit.input/Assets/Prefabs/MRTK XR Rig.prefab";
        private const string Mrtk3RigPath = "Packages/org.mixedrealitytoolkit.input/Assets/Prefabs/Obsolete MRTK XR Rig.prefab";
        private const string ButtonPath = "Packages/org.mixedrealitytoolkit.uxcomponents/Button/Prefabs/Action Button.prefab";
        private const string BackplatePath = "Packages/org.mixedrealitytoolkit.uxcomponents/Button/Prefabs/UIPanelBackplate_R16.prefab";
        private const string HandMenuPath = "Packages/org.mixedrealitytoolkit.uxcomponents/HandMenu/HandMenuBase.prefab";
        private const string Shader = "Graphics Tools/Standard";
        private static readonly Color StatusColor = new Color(1f, 0.8f, 0.35f);

        private static GameObject buttonPrefab, backplatePrefab;
        private static TMP_FontAsset font;

        [MenuItem("LocalJoost/MRTKCLAD Dev/Build Interaction Demos Scene")]
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build the sample scene in Edit Mode.");
            var rigPrefab = Load<GameObject>(RigPath);
            buttonPrefab = Load<GameObject>(ButtonPath);
            backplatePrefab = Load<GameObject>(BackplatePath);
            var handMenuPrefab = Load<GameObject>(HandMenuPath);
            font = buttonPrefab.transform.Find("Frontplate/AnimatedContent/Text").GetComponent<TMP_Text>().font;
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            Directory.CreateDirectory(MaterialRoot);
            var open = SceneManager.GetSceneByPath(ScenePath);
            bool reopen = open.IsValid() && open.isLoaded;
            if (reopen && open.isDirty) throw new InvalidOperationException("The sample scene has unsaved changes; save or discard them first.");
            // A loaded scene cannot be overwritten in place: build in a fresh single scene instead and reopen the result afterwards.
            // Otherwise build additively so whatever the user has open stays open.
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, reopen ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
                var camera = rig.GetComponentInChildren<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.06f, 0.08f, 0.13f);
                var sun = new GameObject("Light").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(35, -30, 0);
                sun.intensity = 1.1f;

                BuildButtons(Station("Buttons Station", 0));
                BuildHands(Station("Hands Station", 1));
                BuildHandMenu(Station("Hand Menu Station", 2), handMenuPrefab);
                BuildGestures(Station("Gestures Station", 3));

                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
            }
            finally
            {
                if (!reopen)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                }
            }
            if (reopen) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            WriteMrtk3Scene();
            return ScenePath;
        }

        /// <summary>
        /// MRTK 4 gave "MRTK XR Rig" a new prefab. The MRTK 3.x rig lives on in MRTK 4 as "Obsolete MRTK XR Rig": same prefab id as in
        /// 3.x and the same object ids inside. So the scene for MRTK 3.x is this scene with the rig's prefab id swapped.
        /// </summary>
        private static void WriteMrtk3Scene()
        {
            string rig = AssetDatabase.AssetPathToGUID(RigPath), mrtk3Rig = AssetDatabase.AssetPathToGUID(Mrtk3RigPath);
            if (string.IsNullOrEmpty(rig) || string.IsNullOrEmpty(mrtk3Rig))
                throw new InvalidOperationException("Build the sample scene in the MRTK 4 project: it needs both " + RigPath + " and " + Mrtk3RigPath + ".");
            string scene = File.ReadAllText(ScenePath);
            string mrtk3Prefab = File.ReadAllText(Path.GetFullPath(Mrtk3RigPath));
            // Every rig object the scene overrides must exist in the MRTK 3.x rig under the same id.
            foreach (System.Text.RegularExpressions.Match target in
                System.Text.RegularExpressions.Regex.Matches(scene, @"\{fileID: (\d+), guid: " + rig + @", type: 3\}"))
                if (target.Groups[1].Value != "100100000" && !mrtk3Prefab.Contains("&" + target.Groups[1].Value + "\n"))
                    throw new InvalidOperationException("The MRTK 3.x rig has no object " + target.Groups[1].Value + "; the scenes can no longer share one layout.");
            File.WriteAllText(Mrtk3ScenePath, scene.Replace(rig, mrtk3Rig));
            AssetDatabase.ImportAsset(Mrtk3ScenePath);
        }

        private static void BuildButtons(Transform station)
        {
            var panel = Panel(station, "Buttons", "Power switches the lamp on and off. The colour buttons only work while the power is on.", "Lamp is off");
            var lamp = Primitive(PrimitiveType.Sphere, station, "Lamp", new Vector3(0, 0.09f, 0.5f), 0.1f, "Lamp", new Color(0.18f, 0.18f, 0.2f));
            var power = Button(panel, "Power Button", "Power", -105, 64);
            power.ToggleMode = StatefulInteractable.ToggleType.Toggle;
            var red = Button(panel, "Red Button", "Red", -35, 60);
            var green = Button(panel, "Green Button", "Green", 35, 60);
            var blue = Button(panel, "Blue Button", "Blue", 105, 60);
            Wire(station.gameObject.AddComponent<LampPanel>(), ("power", power), ("red", red), ("green", green), ("blue", blue),
                ("lamp", lamp.GetComponent<Renderer>()), ("status", Status(panel)));
        }

        private static void BuildHands(Transform station)
        {
            var panel = Panel(station, "Hands", "Grab the crate and put it on the pad: the pad lights up. Reset puts the crate back as it started.", "Crate is off the pad");
            var crate = Primitive(PrimitiveType.Cube, station, "Crate", new Vector3(-0.1f, 0.08f, 0.45f), 0.07f, "Crate", new Color(0.75f, 0.55f, 0.3f));
            crate.AddComponent<ObjectManipulator>();
            var pad = Primitive(PrimitiveType.Cylinder, station, "Pad", new Vector3(0.1f, 0.03f, 0.45f), 1, "Pad", new Color(0.25f, 0.27f, 0.32f));
            pad.transform.localScale = new Vector3(0.11f, 0.006f, 0.11f);
            Object.DestroyImmediate(pad.GetComponent<Collider>());
            // An aim point just above the pad for the far-ray demo: a hand ray pointed here sets the crate down on the pad.
            var drop = new GameObject("Drop Point").transform;
            drop.SetParent(station, false);
            drop.localPosition = new Vector3(0.1f, 0.06f, 0.45f);
            var reset = Button(panel, "Reset Button", "Reset", 0, 64);
            Wire(station.gameObject.AddComponent<CrateStation>(), ("crate", crate.transform), ("pad", pad.GetComponent<Renderer>()),
                ("reset", reset), ("status", Status(panel)));
        }

        private static void BuildHandMenu(Transform station, GameObject handMenuPrefab)
        {
            // The hands work at chest height here, so the panel and the shape on display sit above them.
            var panel = Panel(station, "Hand menu", "Hold a flat hand up, palm toward you, and look at it: the menu appears. Pick a shape with the other hand.",
                "Showing the cube");
            panel.localPosition = new Vector3(-0.05f, 0.13f, 0.6f);
            var menuStatus = Label(panel, "Menu Status", "Menu is hidden", new Vector2(0, -16), new Vector2(300, 20), 13, FontStyles.Bold, StatusColor);
            var display = new GameObject("Shapes").transform;
            display.SetParent(station, false);
            display.localPosition = new Vector3(0.21f, 0.13f, 0.6f);
            var names = new[] { "Cube", "Sphere", "Capsule", "Cylinder" };
            var types = new[] { PrimitiveType.Cube, PrimitiveType.Sphere, PrimitiveType.Capsule, PrimitiveType.Cylinder };
            var sizes = new[] { 0.07f, 0.08f, 0.05f, 0.05f };
            var shapes = new Object[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var shape = Primitive(types[i], display, names[i], Vector3.zero, sizes[i], "Shape", new Color(0.35f, 0.6f, 0.95f));
                shape.transform.localRotation = Quaternion.Euler(20, 30, 0);
                Object.DestroyImmediate(shape.GetComponent<Collider>());
                shapes[i] = shape;
            }
            var menu = (GameObject)PrefabUtility.InstantiatePrefab(handMenuPrefab, station);
            menu.name = "Hand Menu";
            var content = menu.transform.Find("MenuContent-Canvas");
            // Wider cells so the buttons can carry a word instead of MRTK's placeholder icon.
            content.Find("Buttons-GridLayout").GetComponent<UnityEngine.UI.GridLayoutGroup>().cellSize = new Vector2(64, 32);
            var buttons = new Object[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var button = content.Find("Buttons-GridLayout/Action Button (" + (i + 1) + ")");
                button.name = names[i] + " Button";
                var text = button.Find("Frontplate/AnimatedContent/Text");
                text.gameObject.SetActive(true);
                text.GetComponent<TMP_Text>().text = names[i];
                button.Find("Frontplate/AnimatedContent/Icon").gameObject.SetActive(false);
                buttons[i] = button.GetComponent<PressableButton>();
            }
            content.gameObject.SetActive(false);
            var handMenu = station.gameObject.AddComponent<HandMenuStation>();
            Wire(handMenu, ("menu", menu.GetComponent<HandConstraintPalmUp>()), ("menuContent", content.gameObject), ("status", Status(panel)),
                ("menuStatus", menuStatus));
            WireArray(handMenu, "buttons", buttons);
            WireArray(handMenu, "shapes", shapes);
        }

        private static void BuildGestures(Transform station)
        {
            var panel = Panel(station, "Hand gestures", "Every hand shape CLAD can simulate. White: the shape each hand is in. Yellow: what MRTK reads from it.",
                "Left: not tracked");
            var leftShape = Label(panel, "Left Shape", "Left shape: none", new Vector2(0, 10), new Vector2(300, 20), 14, FontStyles.Bold, Color.white);
            Status(panel).rectTransform.anchoredPosition = new Vector2(0, -10);
            var rightShape = Label(panel, "Right Shape", "Right shape: none", new Vector2(0, -40), new Vector2(300, 20), 14, FontStyles.Bold, Color.white);
            var right = Label(panel, "Right Status", "Right: not tracked", new Vector2(0, -60), new Vector2(300, 20), 13, FontStyles.Bold, StatusColor);
            // A light backdrop: MRTK's dark hand visual is hard to see against the dark sky.
            var backdrop = Primitive(PrimitiveType.Quad, station, "Backdrop", new Vector3(0, 0.12f, 0.75f), 1, "Backdrop", new Color(0.78f, 0.8f, 0.85f));
            backdrop.transform.localScale = new Vector3(0.7f, 0.42f, 1);
            Object.DestroyImmediate(backdrop.GetComponent<Collider>());
            Wire(station.gameObject.AddComponent<GestureStation>(), ("left", Status(panel)), ("right", right), ("leftShape", leftShape),
                ("rightShape", rightShape));
        }

        private static Transform Station(string name, float x)
        {
            var station = new GameObject(name).transform;
            station.position = new Vector3(x, 0, 0);
            return station;
        }

        /// <summary>A world-space canvas (1 unit = 1 mm) below eye level with an MRTK backplate, a title, a one-line rule and a status label.</summary>
        private static RectTransform Panel(Transform station, string title, string rule, string status)
        {
            var canvasObject = new GameObject("Panel", typeof(RectTransform), typeof(Canvas));
            var canvas = (RectTransform)canvasObject.transform;
            canvas.SetParent(station, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.localPosition = new Vector3(0, -0.11f, 0.5f);
            canvas.localScale = Vector3.one * 0.001f;
            canvas.sizeDelta = new Vector2(320, 180);
            var backplate = (RectTransform)((GameObject)PrefabUtility.InstantiatePrefab(backplatePrefab, canvas)).transform;
            backplate.name = "Backplate";
            backplate.anchorMin = Vector2.zero;
            backplate.anchorMax = Vector2.one;
            backplate.offsetMin = backplate.offsetMax = Vector2.zero;
            backplate.localPosition = new Vector3(backplate.localPosition.x, backplate.localPosition.y, 1);
            Label(canvas, "Title", title, new Vector2(0, 66), new Vector2(300, 24), 17, FontStyles.Bold, Color.white);
            Label(canvas, "Rule", rule, new Vector2(0, 38), new Vector2(300, 30), 10, FontStyles.Normal, new Color(0.85f, 0.87f, 0.92f));
            Label(canvas, "Status", status, new Vector2(0, 8), new Vector2(300, 20), 13, FontStyles.Bold, StatusColor);
            return canvas;
        }

        private static TMP_Text Status(RectTransform panel) => panel.Find("Status").GetComponent<TMP_Text>();

        private static TextMeshProUGUI Label(RectTransform parent, string name, string text, Vector2 position, Vector2 size, float fontSize,
            FontStyles style, Color color)
        {
            var label = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            var rect = label.rectTransform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>An MRTK Action Button with a text label instead of the default icon.</summary>
        private static PressableButton Button(RectTransform panel, string name, string label, float x, float width)
        {
            var buttonObject = (GameObject)PrefabUtility.InstantiatePrefab(buttonPrefab, panel);
            buttonObject.name = name;
            var rect = (RectTransform)buttonObject.transform;
            rect.anchoredPosition = new Vector2(x, -56);
            rect.sizeDelta = new Vector2(width, 32);
            var text = buttonObject.transform.Find("Frontplate/AnimatedContent/Text");
            text.gameObject.SetActive(true);
            text.GetComponent<TMP_Text>().text = label;
            buttonObject.transform.Find("Frontplate/AnimatedContent/Icon").gameObject.SetActive(false);
            return buttonObject.GetComponent<PressableButton>();
        }

        private static GameObject Primitive(PrimitiveType type, Transform station, string name, Vector3 localPosition, float size, string material, Color color)
        {
            var primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.SetParent(station, false);
            primitive.transform.localPosition = localPosition;
            primitive.transform.localScale = Vector3.one * size;
            primitive.GetComponent<Renderer>().sharedMaterial = Material(material, color);
            return primitive;
        }

        private static Material Material(string name, Color color)
        {
            string path = MaterialRoot + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = UnityEngine.Shader.Find(Shader) ?? throw new InvalidOperationException("Shader not found: " + Shader);
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            EditorUtility.SetDirty(material);
            // Save only this material: MRTK marks its own package materials dirty in the editor, and those must never be written.
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static void Wire(Object component, params (string field, Object value)[] fields)
        {
            var serialized = new SerializedObject(component);
            foreach (var (field, value) in fields)
            {
                var property = serialized.FindProperty(field) ?? throw new InvalidOperationException(component.GetType().Name + " has no field " + field);
                property.objectReferenceValue = value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireArray(Object component, string field, Object[] values)
        {
            var serialized = new SerializedObject(component);
            var property = serialized.FindProperty(field) ?? throw new InvalidOperationException(component.GetType().Name + " has no field " + field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Not found: " + path);
    }
}
