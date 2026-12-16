using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
#if MRTKCLAD_MRTK3
using MixedReality.Toolkit;
#endif

// XR Interaction Toolkit 3 (MRTK 4) moved interactors and interactables into their own namespaces; in XRI 2 (MRTK 3.x) they
// are in UnityEngine.XR.Interaction.Toolkit. Declaring the namespaces here lets every other file use the same using lines.
#if !MRTKCLAD_XRI3
namespace UnityEngine.XR.Interaction.Toolkit.Interactors { }
namespace UnityEngine.XR.Interaction.Toolkit.Interactables { }
#endif

namespace LocalJoost.MRTKCLAD
{
    /// <summary>
    /// The one place in this assembly that differs between MRTK 3.x on XR Interaction Toolkit 2 and MRTK 4 on XR Interaction
    /// Toolkit 3. MRTKCLAD_XRI3 is set by the assembly definition when XRI 3 is installed.
    /// </summary>
    internal static class CladCompat
    {
        /// <summary>Whether <paramref name="interactor"/> belongs to the given hand.</summary>
        internal static bool IsHand(IXRInteractor interactor, CladHand hand)
        {
#if MRTKCLAD_MRTK3
            // MRTK 3.x reports the hand through IHandedInteractor, also when it runs on XR Interaction Toolkit 3
            if (interactor is IHandedInteractor handed)
                return handed.Handedness == (hand == CladHand.Left ? Handedness.Left : Handedness.Right);
#endif
#if MRTKCLAD_XRI3
            return interactor.handedness == (hand == CladHand.Left ? InteractorHandedness.Left : InteractorHandedness.Right);
#else
            return false;
#endif
        }
    }
}
