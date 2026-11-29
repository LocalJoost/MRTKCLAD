using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace LocalJoost.MRTKCLAD.Samples
{
    /// <summary>
    /// Station 4: shows, per hand, the shape MRTK's synthetic hands are in and what MRTK makes of the hand, read from MRTK's hands
    /// aggregator: not tracked, no pinch pose, ready to pinch, pinching partly or pinching fully. The labels are coarse on purpose,
    /// so a sequence can wait for their exact text and check that every simulated hand shape is recognised as it should be.
    /// </summary>
    public class GestureStation : MonoBehaviour
    {
        [SerializeField] private TMP_Text left;
        [SerializeField] private TMP_Text right;
        [SerializeField] private TMP_Text leftShape;
        [SerializeField] private TMP_Text rightShape;

        private SyntheticHandsSubsystem synthetic;

        private void Update()
        {
            if (synthetic == null || !synthetic.running)
                synthetic = XRSubsystemHelpers.GetFirstRunningSubsystem<SyntheticHandsSubsystem>();
            Show(left, leftShape, XRNode.LeftHand, "Left");
            Show(right, rightShape, XRNode.RightHand, "Right");
        }

        private void Show(TMP_Text label, TMP_Text shapeLabel, XRNode node, string name)
        {
            var hands = XRSubsystemHelpers.HandsAggregator;
            string state, shape;
            if (hands == null || !hands.TryGetJoint(TrackedHandJoint.Palm, node, out _)
                || !hands.TryGetPinchProgress(node, out bool ready, out bool pinching, out float amount))
            {
                state = "not tracked";
                shape = "none";
            }
            else
            {
                if (pinching) state = amount >= 0.95f ? "pinching fully" : "pinching partly";
                else state = ready ? "ready to pinch" : "no pinch pose";
                shape = ShapeName(node, pinching);
            }
            Set(label, name + ": " + state);
            Set(shapeLabel, name + " shape: " + shape);
        }

        private string ShapeName(XRNode node, bool pinching)
        {
            if (synthetic == null) return "unknown";
            var neutral = synthetic.GetNeutralHandshape(node);
            // A pinching hand blends from the neutral Open shape toward the selection shape (Pinch, PinchSteadyWrist or Grab).
            // Any other neutral shape is held as it is.
            return (neutral == HandshapeTypes.HandshapeId.Open && pinching ? synthetic.GetSelectionHandshape(node) : neutral).ToString();
        }

        private static void Set(TMP_Text label, string text)
        {
            if (label.text != text) label.text = text;
        }
    }
}
