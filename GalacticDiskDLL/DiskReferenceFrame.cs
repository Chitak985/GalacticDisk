using UnityEngine;

namespace GalacticDisk
{
    // Configured disk orientations live in the inertial sky frame. KSP rotates
    // Unity's world frame with the loaded body's surface; the stock skybox uses
    // Planetarium.Rotation to map inertial directions into that current frame.
    internal static class DiskReferenceFrame
    {
        internal static Quaternion Rotation
        {
            get
            {
                // Menu placement is deliberately in menu-scene coordinates.
                // The property dereferences fetch, which can be absent in transitions.
                return HighLogic.LoadedScene == GameScenes.MAINMENU || Planetarium.fetch == null
                    ? Quaternion.identity : (Quaternion)Planetarium.Rotation;
            }
        }
    }
}
