using System;
using System.IO;
using MixedReality.Toolkit;
using MixedReality.Toolkit.UX;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LocalJoost.MRTKCLAD
{
    /// <summary>Creates the bare scene the live test suites run in: MRTK's standard rig, two toggle buttons and a light.</summary>
    public static class CladTestScene
    {
        public static string ScenePath => CladPaths.ProjectRoot + "/Scenes/CladTestScene.unity";
        private const string RigPath = "Packages/org.mixedrealitytoolkit.input/Assets/Prefabs/MRTK XR Rig.prefab";
        private const string ButtonPath = "Packages/org.mixedrealitytoolkit.uxcomponents/Button/Prefabs/PressableButton_Custom_Cube.prefab";

        [MenuItem("LocalJoost/MRTKCLAD/Create Test Scene")]
        private static void CreateFromMenu() { Create(); }

        [CliGroupCommand("clad", "Create an editable copy of the CLAD test scene (MRTK rig, ToggleButton, RotatedButton) in Assets/MRTKCLAD/Scenes without changing the open scenes. An existing copy is never overwritten.", Name = "clad_create_test_scene")]
        public static object Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Create the test scene in Edit Mode.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("CladTestScene already exists; open it instead. It will not be overwritten.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path))
                    throw new InvalidOperationException("Save the open untitled scene (or open a saved one) first: Unity cannot create the test scene next to a scene without a file.");
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            var buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPath);
            if (rigPrefab == null || buttonPrefab == null) throw new InvalidOperationException("The installed MRTK rig/button prefabs were not found.");
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            AssetDatabase.Refresh();
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
                var camera = rig.GetComponentInChildren<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.06f, 0.08f, 0.13f);
                CreateButton(buttonPrefab, scene, "ToggleButton", new Vector3(-0.09f, 0, 0.6f), Quaternion.identity);
                CreateButton(buttonPrefab, scene, "RotatedButton", new Vector3(0.09f, 0, 0.6f), Quaternion.Euler(0, -25, 0));
                var light = new GameObject("Light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(35, -30, 0);
                light.intensity = 1.2f;
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save the test scene.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            return new { path = ScenePath, targets = new[] { "ToggleButton", "RotatedButton" } };
        }

        private static void CreateButton(GameObject prefab, Scene scene, string name, Vector3 position, Quaternion rotation)
        {
            var buttonObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            buttonObject.name = name;
            buttonObject.transform.SetPositionAndRotation(position, rotation);
            buttonObject.transform.localScale = Vector3.one * 2;
            buttonObject.GetComponent<PressableButton>().ToggleMode = StatefulInteractable.ToggleType.Toggle;
        }
    }
}
