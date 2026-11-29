using System;
using System.Collections.Generic;
using System.Linq;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.Subsystems;
using MixedReality.Toolkit.UX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace LocalJoost.MRTKCLAD.Tests
{
    // A recognition-result provider for tests only; never captures audio or changes an MRTK profile.
    public sealed class CladKeywordTestProvider : KeywordRecognitionSubsystem.Provider
    {
        public override UnityEvent CreateOrGetEventForKeyword(string keyword)
        {
            if (!keywordDictionary.TryGetValue(keyword, out var result))
                keywordDictionary.Add(keyword, result = new UnityEvent());
            return result;
        }
        public override void RemoveKeyword(string keyword) => keywordDictionary.Remove(keyword);
        public override void RemoveAllKeywords() => keywordDictionary.Clear();
        public override IReadOnlyDictionary<string, UnityEvent> GetAllKeywords() => keywordDictionary;
    }

    public static class CladInteractionFixtures
    {
        private const string Keyword = "clad fixture select";
        private const string Descriptor = "localjoost.clad.test.keyword";
        private static readonly Vector3 CubePosition = new Vector3(0, -0.15f, 0.65f);
        private const float CubeSize = 0.2f;
        private static KeywordRecognitionSubsystem ownedSpeech;
        private static IKeywordRecognitionSubsystem speech;
        private static bool cleanupKeyword, dwellCloses;
        private static PressableButton voice, dwell;
        private static GameObject cube;
        private static readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

        public static object Create()
        {
            if (!EditorApplication.isPlaying || created.Count != 0)
                throw new InvalidOperationException("Create fixtures once in the isolated CladTestScene Play session.");
            var source = GameObject.Find("ToggleButton");
            if (source == null) throw new InvalidOperationException("Open CladTestScene before creating fixtures.");
            try
            {
                speech = XRSubsystemHelpers.KeywordRecognitionSubsystem;
                if (speech == null)
                {
                    var descriptors = new List<KeywordRecognitionSubsystemDescriptor>();
                    SubsystemManager.GetSubsystemDescriptors(descriptors);
                    if (!descriptors.Any(d => d.id == Descriptor))
                    {
                        if (!KeywordRecognitionSubsystem.Register(new KeywordRecognitionSubsystemCinfo
                        {
                            Name = Descriptor, DisplayName = "CLAD test recognition", Author = "LocalJoost",
                            ProviderType = typeof(CladKeywordTestProvider), SubsystemTypeOverride = typeof(KeywordRecognitionSubsystem)
                        })) throw new InvalidOperationException("Could not register test speech provider.");
                        SubsystemManager.GetSubsystemDescriptors(descriptors);
                    }
                    ownedSpeech = descriptors.Single(d => d.id == Descriptor).Create();
                    ownedSpeech.Start();
                    speech = ownedSpeech;
                }
                if (speech.GetAllKeywords().ContainsKey(Keyword))
                    throw new InvalidOperationException("The fixture keyword already exists.");
                cleanupKeyword = true;
                if (!UnityEngine.Object.FindObjectsByType<SpeechInteractor>(FindObjectsSortMode.None).Any(s => s.isActiveAndEnabled))
                {
                    var interactor = new GameObject("CLAD Speech Fixture Interactor");
                    created.Add(interactor);
                    interactor.AddComponent<SpeechInteractor>();
                }
                voice = Clone(source, "CLAD Voice Fixture", new Vector3(-0.25f, 0.15f, 0.7f));
                voice.SpeechRecognitionKeyword = Keyword;
                voice.AllowSelectByVoice = true;
                voice.VoiceRequiresFocus = true;
                voice.UseGazeDwell = false;
                voice.gameObject.SetActive(true);
                dwell = CreateDwell(source);
                var gazeInteractors = UnityEngine.Object.FindObjectsByType<FuzzyGazeInteractor>(FindObjectsSortMode.None);
                if (gazeInteractors.Length == 0) throw new InvalidOperationException("Lab has no FuzzyGazeInteractor.");
                foreach (var gaze in gazeInteractors)
                    if (gaze.GetComponent<InteractorDwellManager>() == null)
                        created.Add(gaze.gameObject.AddComponent<InteractorDwellManager>());
                cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                created.Add(cube);
                cube.name = "CLAD Manipulation Fixture";
                cube.transform.position = CubePosition;
                cube.transform.localScale = Vector3.one * CubeSize;
                var manipulation = cube.AddComponent<ObjectManipulator>();
                manipulation.SmoothingNear = manipulation.SmoothingFar = false;
                manipulation.selectMode = InteractableSelectMode.Multiple;
                manipulation.AllowedInteractionTypes = InteractionFlags.Near;
                return new { voice = voice.gameObject.name, dwell = dwell.gameObject.name, manipulation = cube.name, keyword = Keyword };
            }
            catch
            {
                Cleanup();
                throw;
            }
        }

        /// <summary>
        /// Puts the fixtures back in their initial state, so every scenario starts clean: the cube at its start pose and size,
        /// both buttons toggled off and a fresh dwell button if a scenario closed it. Run it while no CLAD session is active;
        /// the next session start resets the click counters.
        /// </summary>
        public static object Reset()
        {
            if (!EditorApplication.isPlaying || cube == null || voice == null)
                throw new InvalidOperationException("Create the fixtures before resetting them.");
            cube.transform.SetPositionAndRotation(CubePosition, Quaternion.identity);
            cube.transform.localScale = Vector3.one * CubeSize;
            voice.ForceSetToggled(false, false);
            if (dwell == null || dwellCloses)
            {
                if (dwell != null) UnityEngine.Object.DestroyImmediate(dwell.gameObject);
                var source = GameObject.Find("ToggleButton");
                if (source == null) throw new InvalidOperationException("CladTestScene's ToggleButton is gone.");
                dwell = CreateDwell(source);
            }
            else dwell.ForceSetToggled(false, false);
            return new { voice = voice.gameObject.name, dwell = dwell.gameObject.name, manipulation = cube.name };
        }

        /// <summary>Makes the dwell button close (destroy itself) when it is clicked, like a dialog's dismiss button.</summary>
        public static string CloseOnClick()
        {
            if (dwell == null) throw new InvalidOperationException("Create the fixtures before changing the dwell button.");
            var target = dwell.gameObject;
            dwell.OnClicked.AddListener(() => UnityEngine.Object.Destroy(target));
            dwellCloses = true;
            return target.name;
        }

        private static PressableButton CreateDwell(GameObject source)
        {
            var button = Clone(source, "CLAD Dwell Fixture", new Vector3(0.25f, 0.15f, 0.7f));
            button.AllowSelectByVoice = false;
            button.UseGazeDwell = true;
            button.GazeDwellTime = 0.5f;
            button.gameObject.SetActive(true);
            dwellCloses = false;
            return button;
        }

        private static PressableButton Clone(GameObject source, string name, Vector3 position)
        {
            var result = UnityEngine.Object.Instantiate(source);
            created.Add(result);
            result.SetActive(false);
            result.name = name;
            result.transform.position = position;
            return result.GetComponent<PressableButton>();
        }

        public static void Cleanup()
        {
            foreach (var item in created.AsEnumerable().Reverse())
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
            created.Clear();
            voice = dwell = null;
            cube = null;
            dwellCloses = false;
            if (cleanupKeyword) speech?.RemoveKeyword(Keyword);
            cleanupKeyword = false;
            ownedSpeech?.Destroy();
            ownedSpeech = null;
            speech = null;
        }
    }
}
