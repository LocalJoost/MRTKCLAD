using MixedReality.Toolkit.UX;
using TMPro;
using UnityEngine;

namespace LocalJoost.MRTKCLAD.Samples
{
    /// <summary>
    /// Station 1: a lamp with a Power toggle and three colour buttons. The rule under test: colour buttons only work while Power is on,
    /// and switching Power off turns the lamp off. The status label always says what the lamp shows, so a sequence can assert it as text.
    /// </summary>
    public class LampPanel : MonoBehaviour
    {
        [SerializeField] private PressableButton power;
        [SerializeField] private PressableButton red;
        [SerializeField] private PressableButton green;
        [SerializeField] private PressableButton blue;
        [SerializeField] private Renderer lamp;
        [SerializeField] private TMP_Text status;

        private static readonly Color Off = new Color(0.18f, 0.18f, 0.2f);
        private bool powered;

        private void OnEnable()
        {
            power.IsToggled.OnEntered.AddListener(PowerOn);
            power.IsToggled.OnExited.AddListener(PowerOff);
            red.OnClicked.AddListener(Red);
            green.OnClicked.AddListener(Green);
            blue.OnClicked.AddListener(Blue);
            Show(power.IsToggled ? "white" : null, Color.white);
        }

        private void OnDisable()
        {
            power.IsToggled.OnEntered.RemoveListener(PowerOn);
            power.IsToggled.OnExited.RemoveListener(PowerOff);
            red.OnClicked.RemoveListener(Red);
            green.OnClicked.RemoveListener(Green);
            blue.OnClicked.RemoveListener(Blue);
        }

        private void PowerOn(float _) => Show("white", Color.white);
        private void PowerOff(float _) => Show(null, Off);
        private void Red() => Pick("red", new Color(1f, 0.25f, 0.2f));
        private void Green() => Pick("green", new Color(0.3f, 0.9f, 0.35f));
        private void Blue() => Pick("blue", new Color(0.3f, 0.5f, 1f));

        private void Pick(string name, Color color)
        {
            if (powered) Show(name, color);
        }

        private void Show(string name, Color color)
        {
            powered = name != null;
            lamp.material.color = powered ? color : Off;
            status.text = powered ? "Lamp is " + name : "Lamp is off";
        }
    }
}
