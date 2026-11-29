using MixedReality.Toolkit.UX;
using TMPro;
using UnityEngine;

namespace LocalJoost.MRTKCLAD.Samples
{
    /// <summary>
    /// Station 2: a crate you can grab, move, rotate and scale with MRTK's ObjectManipulator. The rule under test: the pad lights up
    /// while the crate stands on it, and Reset puts the crate back exactly where, how and as big as it started.
    /// </summary>
    public class CrateStation : MonoBehaviour
    {
        [SerializeField] private Transform crate;
        [SerializeField] private Renderer pad;
        [SerializeField] private PressableButton reset;
        [SerializeField] private TMP_Text status;
        [SerializeField] private float padRadius = 0.06f;

        private static readonly Color Idle = new Color(0.25f, 0.27f, 0.32f);
        private static readonly Color Lit = new Color(0.3f, 0.9f, 0.35f);
        private Vector3 startPosition, startScale;
        private Quaternion startRotation;
        private bool? onPad;

        private void Awake()
        {
            startPosition = crate.position;
            startRotation = crate.rotation;
            startScale = crate.localScale;
        }

        private void OnEnable() => reset.OnClicked.AddListener(ResetCrate);
        private void OnDisable() => reset.OnClicked.RemoveListener(ResetCrate);

        private void ResetCrate()
        {
            crate.SetPositionAndRotation(startPosition, startRotation);
            crate.localScale = startScale;
        }

        private void Update()
        {
            Vector3 offset = crate.position - pad.transform.position;
            bool now = new Vector2(offset.x, offset.z).magnitude <= padRadius && offset.y >= 0 && offset.y <= crate.lossyScale.y;
            if (now == onPad) return;
            onPad = now;
            pad.material.color = now ? Lit : Idle;
            status.text = now ? "Crate is on the pad" : "Crate is off the pad";
        }
    }
}
