// See CladCompat in the Editor assembly: with XR Interaction Toolkit 2 (MRTK 3.x) these namespaces do not exist yet.
// Declaring them lets the test files use the same using lines for XRI 2 and XRI 3.
#if !MRTKCLAD_XRI3
namespace UnityEngine.XR.Interaction.Toolkit.Interactors { }
namespace UnityEngine.XR.Interaction.Toolkit.Interactables { }
#endif
