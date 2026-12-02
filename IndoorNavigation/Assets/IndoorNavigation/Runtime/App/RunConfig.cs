using IndoorNavigation.Core.Session;
using UnityEngine;

namespace IndoorNavigation.App
{
    public enum PortVersion { Placeholder, Real }

    /// <summary>
    /// Which version of each port the app uses, and a few development switches. One asset,
    /// read once by <see cref="CompositionRoot"/> at start. Switching a port from placeholder
    /// to real is a change here, not in the code (decision record 3).
    /// </summary>
    [CreateAssetMenu(fileName = "RunConfig", menuName = "Indoor Navigation/Run Config")]
    public sealed class RunConfig : ScriptableObject
    {
        [Header("Ports")]
        [Tooltip("Placeholder: the sample package in StreamingAssets. Real: the venue service (week 4).")]
        public PortVersion venueData = PortVersion.Placeholder;

        [Tooltip("Placeholder: set by the developer panel or keys. Real: ARKit world maps (week 3).")]
        public PortVersion position = PortVersion.Placeholder;

        [Tooltip("Placeholder: canned charger answers. Real: the venue service's search (week 5).")]
        public PortVersion search = PortVersion.Placeholder;

        [Tooltip("Placeholder: Raise and Lower buttons. Real: the AR camera's pitch (lesson 6).")]
        public PortVersion attitude = PortVersion.Placeholder;

        [Header("Development")]
        [Tooltip("Shows the developer panel (W) and enables the Editor keys.")]
        public bool developerPanel = true;

        [Tooltip("Off (build 26, the blueprint's flow): every start shows 0 Welcome, then V1. On: later starts skip the building list and open the last building.")]
        public bool rememberBuilding = false;

        [Header("Power (build 28)")]
        [Tooltip("Frames a second on 2D screens and while smart search runs.")]
        [Range(15, 60)] public int uiFps = 30;

        [Tooltip("Frames a second while the camera feed shows (screens 1 and A). 30 halves Unity's drawing work against 60; ARKit still tracks at its own rate.")]
        [Range(15, 60)] public int cameraFps = 30;

        [Tooltip("Frames a second while a finger pans, pinches or turns a map or the 3D view, and while something animates (build 29), so both move smoothly.")]
        [Range(15, 60)] public int gestureFps = 60;

        [Tooltip("Build 29: seconds without a touch, a change on screen or any motion before a 2D screen is drawn less often.")]
        [Range(0.5f, 10f)] public float idleSeconds = 2f;

        [Tooltip("Build 29: while idle on a 2D screen, draw 1 frame in this many (2 at 30 fps: 15 drawn frames a second). 1 turns it off. Touch input is still read every frame.")]
        [Range(1, 4)] public int idleRenderInterval = 2;

        [Header("Study (until the Study group in the developer panel arrives in week 7)")]
        public string participantCode = "dev";
        public StudyCondition condition = StudyCondition.TwoDPlusAr;
    }
}
