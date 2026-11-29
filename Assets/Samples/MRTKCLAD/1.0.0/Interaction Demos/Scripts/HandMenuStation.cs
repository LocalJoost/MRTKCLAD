using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace LocalJoost.MRTKCLAD.Samples
{
    /// <summary>
    /// Station 3: MRTK's standard hand menu. Hold a flat hand up with the palm toward you and look at it: the menu appears next to that hand,
    /// and the other hand presses its buttons to pick the shape on display. The rule under test: the menu only shows while a palm is up and
    /// looked at, follows whichever hand raised it, and its buttons work from the opposite hand.
    /// </summary>
    public class HandMenuStation : MonoBehaviour
    {
        [SerializeField] private HandConstraintPalmUp menu;
        [SerializeField] private GameObject menuContent;
        [SerializeField] private PressableButton[] buttons;
        [SerializeField] private GameObject[] shapes;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text menuStatus;

        private UnityAction[] picks;

        private void Awake()
        {
            menuContent.SetActive(false);
            Pick(0);
            Hide();
        }

        private void OnEnable()
        {
            menu.OnHandActivate.AddListener(Show);
            menu.OnHandDeactivate.AddListener(Hide);
            picks = new UnityAction[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                picks[i] = () => Pick(index);
                buttons[i].OnClicked.AddListener(picks[i]);
            }
        }

        private void OnDisable()
        {
            menu.OnHandActivate.RemoveListener(Show);
            menu.OnHandDeactivate.RemoveListener(Hide);
            for (int i = 0; i < buttons.Length; i++) buttons[i].OnClicked.RemoveListener(picks[i]);
        }

        private void Show()
        {
            menuContent.SetActive(true);
            menuStatus.text = "Menu is on the " + menu.Handedness.ToString().ToLowerInvariant() + " hand";
        }

        private void Hide()
        {
            menuContent.SetActive(false);
            menuStatus.text = "Menu is hidden";
        }

        private void Pick(int index)
        {
            for (int i = 0; i < shapes.Length; i++) shapes[i].SetActive(i == index);
            status.text = "Showing the " + shapes[index].name.ToLowerInvariant();
        }
    }
}
