#if !(MRTKCLAD_MRTK_INPUT && MRTKCLAD_MRTK_UX && MRTKCLAD_MRTK_SPATIAL)
using UnityEditor;
using UnityEngine;

namespace LocalJoost.MRTKCLAD.Setup
{
    // MRTK3 is deliberately not a package dependency, so the CLAD assemblies compile only when it is present.
    [InitializeOnLoad]
    internal static class MrtkRequirement
    {
        private const string Key = "MRTKCLAD.MissingMrtkReported";

        static MrtkRequirement()
        {
            if (SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, true);
            Debug.LogWarning("MRTKCLAD is inactive: it needs MRTK3 org.mixedrealitytoolkit.input and .uxcore 3.3.0 or later and " +
                ".spatialmanipulation 3.4.0 or later, or their 4.0.0-pre.2 or later versions. " +
                "Install them with the Mixed Reality Feature Tool; MRTKCLAD's commands appear after the next compile.");
        }
    }
}
#endif
