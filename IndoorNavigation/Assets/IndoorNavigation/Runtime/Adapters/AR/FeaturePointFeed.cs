using System.Collections.Generic;
using Unity.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace IndoorNavigation.Adapters.AR
{
    /// <summary>
    /// ARKit's feature points as dots on screen 1 and in F2 (build 24, the blueprint's positioning
    /// guide). They are the "notable features detected in the camera image" that ARKit's world tracking
    /// works from (Apple, ARFrame.rawFeaturePoints), and a world map records the same kind of points
    /// while it is made (Apple, ARWorldMap.rawFeaturePoints). Few dots mean the camera sees little that
    /// can be tracked or matched, such as a blank wall or a dark room (Apple, "Managing session life
    /// cycle and tracking quality": insufficient features), so the dots show the person where to point
    /// the phone. Apple does not promise a stable number or arrangement of the points, so they are shown
    /// only as a guide and never counted or used for a decision. The point clouds run only while a
    /// screen wants them, to save power; the map recorder switches them on for itself while recording.
    /// </summary>
    public sealed class FeaturePointFeed : MonoBehaviour
    {
        /// <summary>At most this many dots: enough to show the room is seen, few enough to stay readable.</summary>
        public const int MaxDots = 90;
        private const float SampleSeconds = 0.1f;

        private readonly List<Vector2> points = new List<Vector2>();
        private ARPointCloudManager clouds;
        private XROrigin origin;
        private bool wanted;
        private bool switchedOnHere;
        private float nextSampleAt;

        public void Init(XROrigin xrOrigin, ARPointCloudManager pointClouds)
        {
            origin = xrOrigin;
            clouds = pointClouds;
        }

        /// <summary>The dots, in the screen's fractions with (0, 0) at the top left; empty while not wanted.</summary>
        public IReadOnlyList<Vector2> Points => points;

        /// <summary>True while screen 1 shows the positioning guide.</summary>
        public bool Wanted => wanted;

        /// <summary>
        /// Says whether screen 1 wants the dots now. The point clouds are switched on if they were off,
        /// and switched off again only if this feed switched them on and nothing else uses them now:
        /// <paramref name="usedElsewhere"/> is true while the map recorder runs them for its live map.
        /// </summary>
        public void Want(bool value, bool usedElsewhere)
        {
            if (clouds == null) return;
            if (value == wanted)
            {
                if (usedElsewhere) switchedOnHere = false; // the recorder owns them now and switches them off itself
                return;
            }

            wanted = value;
            if (value) nextSampleAt = 0f;
            if (value && !clouds.enabled)
            {
                clouds.enabled = true;
                switchedOnHere = true;
            }
            else if (!value)
            {
                if (switchedOnHere && !usedElsewhere) clouds.enabled = false;
                switchedOnHere = false;
                points.Clear();
            }
        }

        private void LateUpdate()
        {
            if (!wanted || clouds == null || origin == null || origin.Camera == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextSampleAt) return;
            nextSampleAt = now + SampleSeconds;
            points.Clear();
            Camera camera = origin.Camera;
            int total = 0;
            foreach (ARPointCloud cloud in clouds.trackables)
            {
                if (cloud.positions.HasValue) total += cloud.positions.Value.Length;
            }

            if (total == 0) return;
            int step = Mathf.Max(1, Mathf.CeilToInt(total / (float)MaxDots));
            int n = 0;
            foreach (ARPointCloud cloud in clouds.trackables)
            {
                if (!cloud.positions.HasValue) continue;
                NativeSlice<Vector3> positions = cloud.positions.Value;
                Transform space = cloud.transform;
                for (int i = 0; i < positions.Length; i++, n++)
                {
                    if (n % step != 0) continue;
                    Vector3 viewport = camera.WorldToViewportPoint(space.TransformPoint(positions[i]));
                    if (viewport.z < 0.2f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) continue;
                    points.Add(new Vector2(viewport.x, 1f - viewport.y));
                }
            }
        }
    }
}
