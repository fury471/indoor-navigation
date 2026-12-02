using System;
using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Venue;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine.XR.ARKit;
#endif

#pragma warning disable 0414, 0169, 0067, 0649 // some fields and events are only used on the iPhone

namespace IndoorNavigation.Adapters.AR
{
    /// <summary>
    /// The real position (decision record 11). Two ways to the first fix, then ARKit's own tracking:
    /// <list type="bullet">
    /// <item>Automatic: StartLocating loads the floor's world map (Apple, ARWorldMap) and lets ARKit
    /// relocalise against it. "Relocalising" must be seen first, then two seconds of normal tracking,
    /// as in the localisation lab. While ARKit is relocalising, the app keeps waiting instead of
    /// applying the map again (<see cref="RelocalisationPolicy"/>).</item>
    /// <item>Door fix: the person stands at a known door and marks its two floor corners
    /// (<see cref="DoorFix"/>). Choosing a door stops trying the map, so tracking starts afresh
    /// without one; during navigation it keeps the running session.</item>
    /// </list>
    /// Either way, the camera's pose in the session is turned into a plan pose with a
    /// <see cref="PlanAlignment"/>. Corners whose plan positions the package does not list yet are
    /// placed in their recording's own frame, so a floor's recording serves as its plan until the
    /// package exists. Works only on the iPhone; in the Editor the composition root uses the placeholder.
    /// </summary>
    public sealed class WorldMapPositionSource : MonoBehaviour, IPositionSource
    {
        /// <summary>
        /// How long tracking must stay normal after relocalising before the match is checked and used:
        /// 1 s since build 29 (2 s before, decision record 13). The match check (<see cref="CheckMatch"/>)
        /// still rejects an implausible pose, so a shorter wait only makes a good match count sooner.
        /// </summary>
        public const float StableTrackingSeconds = 1f;

        /// <summary>While relocalising, a progress line goes to the log this often.</summary>
        public const float ProgressLogSeconds = 30f;
        public const float LostAfterSeconds = 1f;

        /// <summary>A new pose is reported only after this much movement or turning.</summary>
        public const double ReportMetres = 0.1;

        public const double ReportDegrees = 3.0; // the view cone on the 2D map follows turns this finely

        /// <summary>A hit must be at least this far below the camera to count as the floor, not a table.</summary>
        public const float MinimumDropToFloorMetres = 0.6f;

        /// <summary>1c without a floor plane: the floor is taken this far below the camera (a phone held at chest height).</summary>
        public const float AssumedPhoneHeightMetres = 1.3f;

        /// <summary>
        /// 0b: camera access refused or restricted in iOS Settings. Read directly from AVFoundation
        /// (<c>AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo</c>) because Unity's
        /// legacy <see cref="Application.HasUserAuthorization"/> returns false on iOS when the WebCam
        /// module is unused under AR Foundation. ARKit itself triggers the permission prompt on screen 1.
        /// </summary>
        public bool CameraDenied => lastCameraDenied ?? ReadCameraDenied();

        public event Action CameraChanged;

        private bool? lastCameraDenied;
        private bool manualOnly;
        private float nextPermissionCheckAt;
        private const float PermissionCheckSeconds = 1f;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int INCamera_AuthorizationStatus();
#endif

        private static bool ReadCameraDenied()
        {
#if UNITY_IOS && !UNITY_EDITOR
            int status = INCamera_AuthorizationStatus();
            return status == 1 || status == 2; // AVAuthorizationStatusRestricted (1) or Denied (2)
#else
            return false;
#endif
        }

        private void RefreshCameraPermission()
        {
            bool denied = ReadCameraDenied();
            if (lastCameraDenied.HasValue && lastCameraDenied.Value == denied) return;
            bool hadPrevious = lastCameraDenied.HasValue;
            lastCameraDenied = denied;
            if (!denied) manualOnly = false;
            if (denied || hadPrevious)
            {
                Report("position", denied ? "camera access is off" : "camera access is on");
            }

            if (hadPrevious)
            {
                CameraChanged?.Invoke();
            }
        }

        private ARSession arSession;
        private XROrigin origin;
        private Transform cameraTransform;
        private ARRaycastManager raycasts;
        private ARPlaneManager planes;
        private AreaMapStore store;
        private Func<string, AreaInfo> areas;
        private Func<IReadOnlyList<AreaInfo>> packageAreas;
        private ARAnchorManager anchorManager;
        private AlignmentRecord mapRecord;
        private bool useAnchorAlignment;
        private readonly Dictionary<string, ArMark> anchorPoseBuffer = new Dictionary<string, ArMark>(StringComparer.Ordinal);
        private readonly Dictionary<string, ArMark> lastFittedAnchors = new Dictionary<string, ArMark>(StringComparer.Ordinal);
        private readonly List<ARRaycastHit> doorFixHits = new List<ARRaycastHit>();
        private int loadFailuresInRotation;

        private int floor;
        private PlanAlignment alignment;
        private PlanAlignment pendingAlignment;

        // Build 22: the walls ARKit sees keep the plan in register sideways (WallCorrection).
        private readonly WallCorrection wallCorrection = new WallCorrection();
        private readonly List<PlanSegment> seenWalls = new List<PlanSegment>();
        private PlanAlignment wallBase;   // the alignment the correction is measured against
        private PlanAlignment corrected;  // wallBase moved by the correction
        private bool wantsWalls;
        private float nextWallsAt;
        private float nextWallLogAt;
        private double loggedWallMetres;

        /// <summary>How often the seen walls are read: twice a second is enough for a walking pace.</summary>
        public const float WallSeconds = 0.5f;
        private bool loadPending;
        private bool waitingForRelocalisation;
        private bool observedRelocalising;
        private int appliedFrame;
        private float loadStartedAt;
        private float trackingSince = -1f;
        private float notTrackingSince = -1f;
        private int attempts;
        private int checkPoints;
        private string lastTracking;
        private bool hasTrackingSample;
        private TrackingState lastTrackingState;
        private NotTrackingReason lastNotTrackingReason;
        private ARSessionState lastArSessionState;
        private float trackingChangedAt;
        private float lastProgressLog;

        /// <summary>True once the session is in the current map's own frame (relocalised, or just recorded).</summary>
        private bool inMapFrame;

        private List<DoorInfo> doors;
        private SubmapRotation rotation;
        private ArMark fixLeft;
        private float fixStartedAt;

        public PositionState State { get; private set; } = PositionState.Searching;
        public PlanPose Pose { get; private set; }

        /// <summary>The map being located or recorded, or the area of the door last fixed at; null when stopped.</summary>
        public string CurrentArea { get; private set; }

        /// <summary>One line for the developer panel.</summary>
        public string Status { get; private set; } = "Not started";

        /// <summary>The current alignment with the wall correction, or null while the position is not known.</summary>
        public PlanAlignment Alignment => Current;

        /// <summary>
        /// The alignment in use: the fix's alignment moved by the wall correction. A new fix brings a new
        /// alignment object, and the correction starts again from zero.
        /// </summary>
        private PlanAlignment Current
        {
            get
            {
                if (alignment == null) return null;
                if (!ReferenceEquals(alignment, wallBase))
                {
                    wallBase = alignment;
                    corrected = alignment;
                    wallCorrection.Reset();
                }

                return corrected;
            }
        }

        /// <summary>The floor plans, for the wall correction; set by the composition root.</summary>
        public Func<int, FloorPlan> PlanOf { get; set; }

        /// <summary>How far the wall correction moves the plan now, in metres.</summary>
        public double WallCorrectionMetres => Math.Sqrt((wallCorrection.OffsetX * wallCorrection.OffsetX) + (wallCorrection.OffsetZ * wallCorrection.OffsetZ));

        /// <summary>
        /// True while route guidance runs: ARKit then also looks for vertical planes, which the wall
        /// correction reads. Leaves any horizontal plane search (door fix, recording) as it is.
        /// </summary>
        public bool WantsWalls
        {
            get => wantsWalls;
            set
            {
                if (wantsWalls == value) return;
                wantsWalls = value;
                if (planes == null) return;
                PlaneDetectionMode mode = value
                    ? planes.requestedDetectionMode | PlaneDetectionMode.Vertical
                    : planes.requestedDetectionMode & ~PlaneDetectionMode.Vertical;
                planes.requestedDetectionMode = mode;
                planes.enabled = mode != PlaneDetectionMode.None;
            }
        }

        /// <summary>True once the session is in the current map's frame, so the map can be continued.</summary>
        public bool InMapFrame => inMapFrame;

        /// <summary>Tracked corners in the loaded map's frame; null when a manual door fix owns the alignment.</summary>
        public IReadOnlyList<ArMark> MapCorners => inMapFrame && useAnchorAlignment && mapRecord != null
            ? mapRecord.ResolveMarks(ReadAnchorPoses()) : null;

        private Dictionary<string, ArMark> ReadAnchorPoses()
        {
            anchorPoseBuffer.Clear();
            if (anchorManager == null || origin.TrackablesParent == null) return anchorPoseBuffer;
            foreach (ARAnchor anchor in anchorManager.trackables)
            {
                if (anchor == null || anchor.trackingState != TrackingState.Tracking) continue;
                string id = anchor.trackableId.ToString();
                Vector3 p = origin.TrackablesParent.InverseTransformPoint(anchor.transform.position);
                anchorPoseBuffer[id] = new ArMark(id, p.x, p.y, p.z);
            }
            return anchorPoseBuffer;
        }

        /// <summary>
        /// How often the corners' anchors are read again (build 28): ARKit moves them only when it corrects
        /// its map, so five times a second follows those corrections without reading every anchor each frame.
        /// </summary>
        public const float AnchorSeconds = 0.2f;

        private float nextAnchorsAt;

        private void RefreshAnchorAlignment()
        {
            if (!useAnchorAlignment || !inMapFrame || mapRecord == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextAnchorsAt) return;
            nextAnchorsAt = now + AnchorSeconds;
            Dictionary<string, ArMark> poses = ReadAnchorPoses();
            if (!AnchorsMoved(poses)) return;
            List<ArMark> live = mapRecord.ResolveMarks(poses);
            // Do not change the fit's marker set when a corner temporarily loses tracking.
            if (live.Count != mapRecord.markers.Length) return;
            IReadOnlyList<MarkerInfo> fallback = mapRecord.RecordedPlanMarkers();
            // Without a published plan, the saved coordinates define a stable plan frame.
            if (fallback.Count < PlanAlignment.MinimumMarkers) fallback = DoorList.RecordingFrame(mapRecord.ToArMarks());
            PlanAlignment updated = MarkerPairing.TryFit(areas(CurrentArea)?.Markers, fallback, live, out _);
            if (updated != null)
            {
                alignment = updated;
                lastFittedAnchors.Clear();
                foreach (KeyValuePair<string, ArMark> kv in poses) lastFittedAnchors[kv.Key] = kv.Value;
            }
        }

        private bool AnchorsMoved(Dictionary<string, ArMark> current)
        {
            if (lastFittedAnchors.Count != current.Count) return true;
            const double epsilon2 = 1e-8; // 0.1 mm
            foreach (KeyValuePair<string, ArMark> kv in current)
            {
                if (!lastFittedAnchors.TryGetValue(kv.Key, out ArMark prev)) return true;
                double dx = kv.Value.X - prev.X, dy = kv.Value.Y - prev.Y, dz = kv.Value.Z - prev.Z;
                if ((dx * dx) + (dy * dy) + (dz * dz) > epsilon2) return true;
            }

            return false;
        }

        /// <summary>True while the area's map is waiting for the AR session before it is applied.</summary>
        public bool IsLoading => loadPending;

        /// <summary>True while ARKit is trying to match the applied map.</summary>
        public bool IsRelocalising => waitingForRelocalisation;

        /// <summary>Seconds since the map was applied, while relocalising.</summary>
        public float RelocalisingSeconds => waitingForRelocalisation ? Time.realtimeSinceStartup - loadStartedAt : 0f;

        public bool TryingMap => loadPending || waitingForRelocalisation;

        /// <summary>Screen 1's progress (build 24): the map tried now, its place in the floor's order, and its time.</summary>
        public LocateProgress Progress
        {
            get
            {
                if (!TryingMap) return LocateProgress.Idle;
                int count = rotation?.Count ?? 1, index = rotation?.Index ?? 0, round = rotation?.Round ?? 0;
                double dwell = rotation != null && rotation.Count > 1 ? rotation.DwellSeconds : 0;
                if (loadPending) return new LocateProgress(LocateStage.LoadingMap, CurrentArea, index, count, round, 0, dwell);
                double seconds = Time.realtimeSinceStartup - loadStartedAt;
                LocateStage stage = observedRelocalising && trackingSince >= 0f ? LocateStage.Checking : LocateStage.Matching;
                return new LocateProgress(stage, CurrentArea, index, count, round, seconds, dwell);
            }
        }

        public DoorInfo FixingDoor { get; private set; }

        public int CornersMarked { get; private set; }

        public string FixMessage { get; private set; }

        /// <summary>The doors of every saved map and of the package's areas; read once, until <see cref="RefreshDoors"/>.</summary>
        public IReadOnlyList<DoorInfo> Doors => doors ?? (doors = BuildDoors());

        public event Action<PositionState> StateChanged;
        public event Action<PlanPose> PoseChanged;

        /// <summary>Events worth a line in the session log: event name and detail.</summary>
        public event Action<string, string> Diagnostic;

        public void Init(
            ARSession session, XROrigin xrOrigin, Transform arCamera, ARRaycastManager raycastManager, ARPlaneManager planeManager,
            AreaMapStore mapStore, Func<string, AreaInfo> areaLookup, Func<IReadOnlyList<AreaInfo>> packageAreaList)
        {
            arSession = session ? session : throw new ArgumentNullException(nameof(session));
            origin = xrOrigin ? xrOrigin : throw new ArgumentNullException(nameof(xrOrigin));
            cameraTransform = arCamera ? arCamera : throw new ArgumentNullException(nameof(arCamera));
            raycasts = raycastManager ? raycastManager : throw new ArgumentNullException(nameof(raycastManager));
            planes = planeManager; // optional: helps the raycast find the floor sooner
            store = mapStore ?? throw new ArgumentNullException(nameof(mapStore));
            areas = areaLookup ?? throw new ArgumentNullException(nameof(areaLookup));
            packageAreas = packageAreaList ?? throw new ArgumentNullException(nameof(packageAreaList));
            anchorManager = xrOrigin.GetComponent<ARAnchorManager>();
            if (anchorManager == null) anchorManager = xrOrigin.gameObject.AddComponent<ARAnchorManager>();
            anchorManager.enabled = true;
        }

        public void StartLocating(string areaId)
        {
            string map = ChooseMap(areaId);
            SavedMapInfo? saved = map == null ? null : store.TryReadInfo(map);
            int mapFloor = (map == null ? null : areas(map))?.Floor ?? saved?.Floor
                ?? (areaId == null ? null : areas(areaId))?.Floor ?? 0;
            rotation = NewRotation(mapFloor, map);
            Begin(rotation.Current ?? map, areaId, mapFloor, areaId ?? "this floor");
        }

        /// <summary>Tries every saved map of the floor in turn, the likeliest first (decision record 13).</summary>
        public void StartLocatingOnFloor(int floorNumber)
        {
            rotation = NewRotation(floorNumber, null);
            Begin(rotation.Current, null, floorNumber, "floor " + floorNumber.ToString(CultureInfo.InvariantCulture));
        }

        private const string LastFoundKey = "IndoorNavigation.LastFoundMap";

        /// <summary>The floor's saved maps, ordered: requested, last found, nearest the last pose, then the package's order.</summary>
        private SubmapRotation NewRotation(int floorNumber, string requested)
        {
            string lastFound = PlayerPrefs.GetString(LastFoundKey, "");
            bool poseKnown = State != PositionState.Searching || Pose.Floor == floorNumber && (Pose.X != 0 || Pose.Z != 0);
            var listed = new List<string>();
            foreach (AreaInfo area in packageAreas?.Invoke() ?? Array.Empty<AreaInfo>()) listed.Add(area.Id);

            var candidates = new List<SubmapCandidate>();
            foreach (string id in store.SavedIds())
            {
                SavedMapInfo? info = store.TryReadInfo(id);
                if (!info.HasValue) continue;
                AreaInfo area = areas?.Invoke(id);
                if ((area?.Floor ?? info.Value.Floor) != floorNumber) continue;

                double? metres = null;
                if (poseKnown && area != null && area.Markers.Count > 0)
                {
                    double best = double.MaxValue;
                    foreach (MarkerInfo marker in area.Markers) best = Math.Min(best, Math.Sqrt(Square(marker.X - Pose.X) + Square(marker.Z - Pose.Z)));
                    metres = best;
                }

                int order = listed.IndexOf(id);
                candidates.Add(new SubmapCandidate(id, id == requested, id == lastFound, metres, order < 0 ? int.MaxValue : order));
            }

            var made = new SubmapRotation(candidates);
            if (made.Count > 0) Report("position", "maps to try on floor " + floorNumber.ToString(CultureInfo.InvariantCulture) + ": " + made.Describe());
            return made;
        }

        private static double Square(double v) => v * v;

        private void Begin(string map, string areaId, int floorNumber, string what)
        {
            CurrentArea = map ?? areaId;
            floor = floorNumber;
            alignment = null;
            pendingAlignment = null;
            mapRecord = null;
            useAnchorAlignment = false;
            lastFittedAnchors.Clear();
            loadFailuresInRotation = 0;
            waitingForRelocalisation = false;
            inMapFrame = false;
            attempts = 0;
            EndDoorFix();
            RefreshDoors();
            SetState(PositionState.Searching);

            loadPending = map != null;
            Status = map != null
                ? $"{map}: loading the world map"
                : "No world map to try here; start at a door";
            Report("position", map != null
                ? "world map " + map + " chosen for " + what
                : "no world map for " + what + "; doors only");
        }

        public void Stop()
        {
            rotation = null;
            mapRecord = null;
            useAnchorAlignment = false;
            if (waitingForRelocalisation) AbandonMap();
            EndDoorFix();
            CurrentArea = null;
            loadPending = false;
            waitingForRelocalisation = false;
            alignment = null;
            inMapFrame = false;
            Status = "Stopped";
        }

        /// <summary>Reads the doors again: after a map was saved or deleted.</summary>
        public void RefreshDoors() => doors = null;

        /// <summary>
        /// Called before a new map is recorded: stops any relocalisation or door fix in progress, so
        /// the recording starts in a clean session.
        /// </summary>
        public void PauseForRecording(bool startFresh, string areaId)
        {
            rotation = null;
            mapRecord = null;
            useAnchorAlignment = false;
            loadPending = false;
            if (waitingForRelocalisation && !startFresh)
            {
                AbandonMap();
            }
            // The recorder clears the initial map and resets once for a fresh recording.
            // Resetting here as well races the old map's relocalisation state.
            waitingForRelocalisation = false;
            pendingAlignment = null;
            CurrentArea = areaId;

            EndDoorFix();
            alignment = null;
            inMapFrame = false;
            SetState(PositionState.Searching);
            Status = $"{CurrentArea}: recording";
        }

        /// <summary>
        /// Called after a map was recorded in the running session. The session is already in the
        /// map's frame, so the area counts as located at once: on the plan when the package lists the
        /// corners, otherwise in the recording's own frame.
        /// </summary>
        public void UseRecordedMap(string areaId, PlanAlignment fitted)
        {
            ForgetPrepared(areaId); // the map on disk is new
            RefreshDoors();
            CurrentArea = areaId; // the session holds this map now, whatever was being located before
            loadPending = false;
            waitingForRelocalisation = false;
            inMapFrame = true;
            mapRecord = store.ReadAlignment(areaId, checked((int)store.TryReadInfo(areaId).Value.Bytes));
            useAnchorAlignment = true;
            lastFittedAnchors.Clear();
            alignment = fitted ?? RecordingFrameFit(store.ReadMarks(areaId));
            if (alignment == null)
            {
                Status = $"{areaId}: map saved; mark both corners of two doors to place it";
                return;
            }

            Status = fitted != null ? $"{areaId}: located with the map just recorded" : $"{areaId}: located in the recording's own frame (no plan yet)";
            floor = areas(areaId)?.Floor ?? store.TryReadInfo(areaId)?.Floor ?? floor;
            Track(force: true);
        }

        public void BeginDoorFix(DoorInfo door)
        {
            if (door == null) return;
            manualOnly = false;
            useAnchorAlignment = false; // do not overwrite a deliberate manual fix with an automatic refit
            rotation = null;
            if (loadPending || waitingForRelocalisation)
            {
                // Stop trying the map. A reset without a map gives a fresh session to mark in.
                loadPending = false;
                if (waitingForRelocalisation) AbandonMap();
                alignment = null;
                inMapFrame = false;
                Report("position", "stopped trying the world map for a door fix");
            }

            FixingDoor = door;
            CornersMarked = 0;
            FixMessage = null;
            fixStartedAt = Time.realtimeSinceStartup;
            SetPlaneDetection(true);
            Status = "Door fix at " + door.DisplayName + ": mark the left corner";
            Report("position", string.Format(CultureInfo.InvariantCulture, "door fix started at {0} ({1}, floor {2}, {3:F2} m wide)", door.Key, door.DisplayName, door.Floor, door.WidthMetres));
        }

        public void CancelDoorFix()
        {
            if (FixingDoor == null) return;
            Report("position", "door fix cancelled at " + FixingDoor.Key);
            EndDoorFix();
            Status = alignment != null ? "Located" : "Not located; start at a door";
        }

        private void EndDoorFix()
        {
            if (FixingDoor != null) SetPlaneDetection(false);
            FixingDoor = null;
            CornersMarked = 0;
            FixMessage = null;
        }

        /// <summary>
        /// The map to try for an area: its own, else the latest saved map on the same floor (before the
        /// package names the floors' areas, recordings carry their own names). Null when there is none.
        /// </summary>
        private string ChooseMap(string areaId)
        {
            if (!string.IsNullOrEmpty(areaId) && store.Has(areaId)) return areaId;
            int? wanted = string.IsNullOrEmpty(areaId) ? null : areas(areaId)?.Floor;
            return wanted == null ? null : LatestMapOnFloor(wanted.Value);
        }

        /// <summary>The most recently saved map on this floor, or null.</summary>
        private string LatestMapOnFloor(int wanted)
        {
            string best = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (string id in store.SavedIds())
            {
                SavedMapInfo? info = store.TryReadInfo(id);
                if (!info.HasValue) continue;
                int mapFloor = areas(id)?.Floor ?? info.Value.Floor;
                DateTime saved = info.Value.SavedUtc ?? DateTime.MinValue;
                if (mapFloor == wanted && (best == null || saved > bestTime))
                {
                    best = id;
                    bestTime = saved;
                }
            }

            return best;
        }

        /// <summary>
        /// The doors Fix position offers (build 23). With a package that lists areas, only its areas'
        /// doors, on its one plan, named by the package (decision record 18); the labels saved with
        /// a map on this phone fill in names the package lacks. Maps on this phone that the package
        /// does not list (test recordings) have their own frames, so their doors are not offered then.
        /// The same doorway held by several maps is offered once (<see cref="DoorList.Distinct"/>),
        /// taken from a map on this phone when there is one.
        /// </summary>
        private List<DoorInfo> BuildDoors()
        {
            var list = new List<DoorInfo>();
            IReadOnlyList<AreaInfo> listed = packageAreas() ?? Array.Empty<AreaInfo>();
            var saved = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in store.SavedIds()) saved.Add(id);

            if (listed.Count > 0)
            {
                // Maps on this phone first, so a doorway in several maps is taken from one the phone holds.
                foreach (bool onPhone in new[] { true, false })
                {
                    foreach (AreaInfo area in listed)
                    {
                        if (saved.Contains(area.Id) != onPhone) continue;
                        try
                        {
                            list.AddRange(onPhone
                                ? DoorList.FromArea(area, store.ReadDoorLabels(area.Id), store.ReadRoomDoors(area.Id))
                                : DoorList.FromArea(area));
                        }
                        catch (Exception e)
                        {
                            Report("position", "doors of " + area.Id + " unreadable: " + e.Message);
                        }
                    }
                }

                List<DoorInfo> distinct = DoorList.Distinct(list);
                Report("position", string.Format(CultureInfo.InvariantCulture, "doors offered: {0} of {1} in {2} areas", distinct.Count, list.Count, listed.Count));
                return distinct;
            }

            // No package areas (early recordings): each saved map's doors in its own recording frame.
            foreach (string id in saved)
            {
                try
                {
                    AreaInfo area = areas(id) ?? store.TryReadArea(id) ?? new AreaInfo(id, 0, id);
                    IReadOnlyList<MarkerInfo> markers = area.Markers.Count >= PlanAlignment.MinimumMarkers
                        ? area.Markers
                        : DoorList.RecordingFrame(store.ReadMarks(id));
                    list.AddRange(DoorList.FromMarkers(id, area.Floor, markers, store.ReadDoorLabels(id), store.ReadRoomDoors(id)));
                }
                catch (Exception e)
                {
                    Report("position", "doors of " + id + " unreadable: " + e.Message);
                }
            }

            return list;
        }

        /// <summary>
        /// The recording aligned to itself, for maps whose corners the package does not list: no
        /// rotation, no shift, the floor at the marks' mean height. Works with any marks, however
        /// close together (a map that relocalised must always count as located); null only without marks.
        /// </summary>
        private static PlanAlignment RecordingFrameFit(IReadOnlyList<ArMark> marks)
        {
            if (marks == null || marks.Count == 0) return null;
            double floorHeight = 0;
            foreach (ArMark mark in marks) floorHeight += mark.Y;
            return PlanAlignment.Identity(floorHeight / marks.Count, marks.Count);
        }

        private void SetState(PositionState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private void Report(string eventName, string detail) => Diagnostic?.Invoke(eventName, detail);

        private static bool Moved(PlanPose from, PlanPose to)
        {
            double dx = to.X - from.X, dz = to.Z - from.Z;
            double turn = Math.Abs(((to.HeadingDegrees - from.HeadingDegrees) % 360 + 540) % 360 - 180);
            return dx * dx + dz * dz >= ReportMetres * ReportMetres || turn >= ReportDegrees || to.Floor != from.Floor;
        }

#if UNITY_IOS && !UNITY_EDITOR
        private ARKitSessionSubsystem Session => arSession.subsystem as ARKitSessionSubsystem;

        private bool SessionReady =>
            arSession.isActiveAndEnabled &&
            Session != null &&
            Session.running &&
            ARKitSessionSubsystem.worldMapSupported &&
            origin.TrackablesParent != null &&
            (origin.TrackablesParent.lossyScale - Vector3.one).sqrMagnitude < 0.000001f;

        private void OnApplicationPause(bool paused)
        {
            if (!paused)
            {
                nextPermissionCheckAt = 0f;
                RefreshCameraPermission();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                nextPermissionCheckAt = 0f;
                RefreshCameraPermission();
            }
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now >= nextPermissionCheckAt)
            {
                nextPermissionCheckAt = now + PermissionCheckSeconds;
                RefreshCameraPermission();
            }

            if (Session == null) return;
            ReportTrackingChanges();

            if (loadPending && !SessionReady) Prepare(CurrentArea); // start reading while the session starts

            if (loadPending && SessionReady)
            {
                // Build 29: the map's file is read and its corners fitted on a worker thread; the frame
                // only deserialises and applies it once the bytes are in memory, so the camera never stalls
                // on the disk.
                PreparedMap map = TakePrepared(CurrentArea);
                if (map != null) LoadMap(map);
            }
            else if (waitingForRelocalisation)
            {
                PollRelocalisation();
            }
            else if (alignment != null)
            {
                Track(force: false);
            }
        }

        /// <summary>
        /// A map read from disk off the main thread (build 29): its bytes, its corner record and the
        /// corners' fit to the plan. Kept for the current area and the next one to try, so applying the
        /// map again, or moving on to the next, does not read the disk again.
        /// </summary>
        private sealed class PreparedMap
        {
            public string Area;
            public byte[] Bytes;
            public AlignmentRecord Record;
            public PlanAlignment Alignment;
            public string Problem;
            public CoverageRecord Coverage;
            public Exception Error;
        }

        /// <summary>The map last given to ARKit, so the match check needs no disk read either.</summary>
        private PreparedMap appliedMap;

        private readonly Dictionary<string, System.Threading.Tasks.Task<PreparedMap>> preparing =
            new Dictionary<string, System.Threading.Tasks.Task<PreparedMap>>(StringComparer.Ordinal);

        /// <summary>Starts reading <paramref name="area"/>'s map in the background, unless it is read or being read.</summary>
        private void Prepare(string area)
        {
            if (string.IsNullOrEmpty(area) || preparing.ContainsKey(area)) return;
            IReadOnlyList<MarkerInfo> markers = areas(area)?.Markers; // venue data, read here on the main thread
            AreaMapStore mapStore = store;
            preparing[area] = System.Threading.Tasks.Task.Run(() =>
            {
                var map = new PreparedMap { Area = area };
                try
                {
                    map.Bytes = mapStore.ReadMap(area);
                    map.Record = mapStore.ReadAlignment(area, map.Bytes.Length);
                    map.Alignment = MarkerPairing.TryFit(markers, map.Record.RecordedPlanMarkers(), map.Record.ToArMarks(), out map.Problem);
                    map.Coverage = mapStore.ReadCoverage(area); // JsonUtility may be used from a background thread
                }
                catch (Exception e)
                {
                    map.Error = e;
                }

                return map;
            });

            // Keep the current and the next map only: each can be tens of megabytes.
            if (preparing.Count > 2)
            {
                foreach (string other in new List<string>(preparing.Keys))
                    if (other != area && other != CurrentArea) preparing.Remove(other);
            }
        }

        /// <summary>Drops what was read for <paramref name="area"/>: its map was recorded again.</summary>
        private void ForgetPrepared(string area)
        {
            if (area == null) return;
            preparing.Remove(area);
            if (appliedMap != null && appliedMap.Area == area) appliedMap = null;
        }

        /// <summary>The map for <paramref name="area"/> once it has been read; null while it is still being read.</summary>
        private PreparedMap TakePrepared(string area)
        {
            Prepare(area);
            if (!preparing.TryGetValue(area, out System.Threading.Tasks.Task<PreparedMap> task) || !task.IsCompleted) return null;
            PreparedMap map = task.Result;
            if (map.Error != null) preparing.Remove(area); // a later try reads the file again
            return map;
        }

        /// <summary>The map rotation's next candidate after the current one, to read ahead while this one is tried.</summary>
        private string NextInRotation()
        {
            if (rotation == null || rotation.Count < 2) return null;
            IReadOnlyList<string> order = rotation.Order;
            return order[(rotation.Index + 1) % order.Count];
        }

        private void LoadMap(PreparedMap map)
        {
            loadPending = false;
            attempts++;
            try
            {
                if (map.Error != null) throw map.Error;
                byte[] bytes = map.Bytes;
                AlignmentRecord record = map.Record;
                mapRecord = record;
                pendingAlignment = map.Alignment;
                string problem = map.Problem;
                if (pendingAlignment != null)
                {
                    Report("position", string.Format(CultureInfo.InvariantCulture, "aligned from {0} corners, fit {1:F2} m", pendingAlignment.MarkerCount, pendingAlignment.RmsErrorMetres));
                }
                else
                {
                    pendingAlignment = RecordingFrameFit(record.ToArMarks());
                    Report("position", pendingAlignment != null
                        ? "no plan positions yet (" + problem + "); using the recording's own frame"
                        : "not aligned: " + problem);
                }

                using (var nativeBytes = new NativeArray<byte>(bytes, Allocator.Temp))
                {
                    if (!ARWorldMap.TryDeserialize(nativeBytes, out ARWorldMap worldMap))
                    {
                        throw new InvalidOperationException("The saved world map could not be read.");
                    }

                    using (worldMap)
                    {
                        if (!worldMap.valid) throw new InvalidOperationException("The saved world map is invalid.");

                        // Give ARKit the map, then restart tracking so it relocalises against it.
                        Session.ApplyWorldMap(worldMap);
                        arSession.Reset();
                    }
                }

                appliedMap = map;
                appliedFrame = Time.frameCount;
                loadStartedAt = Time.realtimeSinceStartup;
                lastProgressLog = 0f;
                observedRelocalising = false;
                trackingSince = -1f;
                waitingForRelocalisation = true;
                Status = $"{CurrentArea}: relocalising (try {attempts})";
                Report("position", $"map applied for {CurrentArea}, {bytes.Length / (1024f * 1024f):F1} MiB, try {attempts}");
                Prepare(NextInRotation()); // read the next map while ARKit matches this one
            }
            catch (Exception e)
            {
                Status = $"{CurrentArea}: map failed: {e.Message}; start at a door";
                Report("position", "map failed: " + e.Message);
                if (rotation != null && rotation.Count > 1 && ++loadFailuresInRotation < rotation.Count)
                {
                    TryNextMap(rotation.Next(), "after a load error");
                }
            }
        }

        private void PollRelocalisation()
        {
            if (Time.frameCount <= appliedFrame) return; // ignore the frame in which the map was applied

            float now = Time.realtimeSinceStartup;
            if (Session.running)
            {
                if (Session.notTrackingReason == NotTrackingReason.Relocalizing && !observedRelocalising)
                {
                    observedRelocalising = true;
                    Report("position", "relocalising");
                }

                if (observedRelocalising && TrackingNormally())
                {
                    if (trackingSince < 0f) trackingSince = now;
                    if (now - trackingSince >= StableTrackingSeconds)
                    {
                        string problem = CheckMatch();
                        if (problem != null && rotation != null && rotation.Count > 1)
                        {
                            Report("position", "rejected a match in " + CurrentArea + ": " + problem);
                            TryNextMap(rotation.Reject(), "after a rejected match");
                            return;
                        }

                        if (problem != null) Report("position", "match in " + CurrentArea + " looks doubtful (" + problem + "); no other map to try");
                        waitingForRelocalisation = false;
                        inMapFrame = true;
                        useAnchorAlignment = true;
                        Report("position", string.Format(CultureInfo.InvariantCulture, "relocalised in {0} after {1:F1} s", CurrentArea, now - loadStartedAt));
                        PlayerPrefs.SetString(LastFoundKey, CurrentArea);
                        PlayerPrefs.Save();
                        rotation = null;
                        foreach (string other in new List<string>(preparing.Keys))
                            if (other != CurrentArea) preparing.Remove(other); // the read-ahead map is not needed now
                        if (pendingAlignment == null)
                        {
                            Status = $"{CurrentArea}: relocalised, but its corners can't place it; start at a door";
                            return;
                        }

                        alignment = pendingAlignment;
                        Status = string.Format(CultureInfo.InvariantCulture, "{0}: located by the world map (fit {1:F2} m)", CurrentArea, alignment.RmsErrorMetres);
                        Track(force: true);
                        return;
                    }
                }
                else
                {
                    trackingSince = -1f;
                }
            }

            float waited = now - loadStartedAt;
            if (rotation != null && rotation.ShouldMoveOn(waited))
            {
                Report("position", string.Format(CultureInfo.InvariantCulture, "no match in {0} after {1:F0} s", CurrentArea, waited));
                TryNextMap(rotation.Next(), "next in turn");
                return;
            }

            if (RelocalisationPolicy.ShouldApplyAgain(waited, observedRelocalising))
            {
                Report("position", "relocalising never started; applying the map again");
                AbandonMap();
                loadPending = true;
                return;
            }

            Status = $"{CurrentArea}: {RelocalisationPolicy.Progress(waited)} (try {attempts})";
            if (waited - lastProgressLog >= ProgressLogSeconds)
            {
                lastProgressLog = waited;
                Report("position", string.Format(CultureInfo.InvariantCulture, "still relocalising after {0:F0} s", waited));
            }
        }

        /// <summary>Drops the current map and loads <paramref name="next"/> on the next frame.</summary>
        private void TryNextMap(string next, string why)
        {
            // No reset here: LoadMap applies the next map and resets once. A reset without a map in
            // between would restart tracking twice per switch.
            useAnchorAlignment = false;
            lastFittedAnchors.Clear();
            mapRecord = null;
            waitingForRelocalisation = false;
            CurrentArea = next;
            pendingAlignment = null;
            loadPending = next != null;
            if (next == null) return;
            Status = $"{next}: loading the world map ({why})";
            Report("position", "trying world map " + next + " (" + why + "), " + rotation.Describe());
        }

        /// <summary>
        /// Null when the relocalised pose is plausible for the current map (decision record 13): the
        /// camera near floor the recording covered, at a hand-held height above the map's floor.
        /// </summary>
        private string CheckMatch()
        {
            try
            {
                Vector3 camera = origin.TrackablesParent.InverseTransformPoint(cameraTransform.position);
                CoverageRecord coverage = appliedMap != null && appliedMap.Area == CurrentArea
                    ? appliedMap.Coverage
                    : store.ReadCoverage(CurrentArea);
                var cells = new List<(int I, int J)>();
                if (coverage != null && coverage.cellI != null && coverage.cellJ != null && coverage.cellPoints != null)
                {
                    int n = Math.Min(coverage.cellI.Length, Math.Min(coverage.cellJ.Length, coverage.cellPoints.Length));
                    for (int k = 0; k < n; k++)
                    {
                        if (coverage.cellPoints[k] >= MapCoverage.CoveredPoints) cells.Add((coverage.cellI[k], coverage.cellJ[k]));
                    }
                }

                double? floorHeight = pendingAlignment != null ? pendingAlignment.FloorHeight : (double?)null;
                return MatchCheck.Problem(cells, camera.x, camera.y, camera.z, floorHeight);
            }
            catch (Exception e)
            {
                Report("position", "match check skipped: " + e.Message);
                return null;
            }
        }

        private void AbandonMap()
        {
            useAnchorAlignment = false;
            mapRecord = null;
            waitingForRelocalisation = false;
            if (Session != null) Session.ApplyWorldMap(default(ARWorldMap));
            arSession.Reset();
        }

        /// <summary>
        /// 1c (build 23): the user tapped where they stand on the plan and turned the arrow the way the
        /// phone faces. The camera's place and heading in the AR session are matched to that point and
        /// heading (<see cref="PlanAlignment.FromPose"/>); the floor height comes from the floor plane
        /// under the phone, or a hand-held height below the camera when ARKit has none yet.
        /// </summary>
        public bool SetPosition(PlanPose pose)
        {
            if (CameraDenied)
            {
                // 0b, "Continue without camera": a dot that stays where it was put. Nothing tracks it;
                // the user sets it again further on (Fix position).
                EndDoorFix();
                loadPending = false;
                alignment = null;
                manualOnly = true;
                floor = pose.Floor;
                CurrentArea = null;
                FixMessage = null;
                Pose = pose;
                Status = "Position set on the map (no camera)";
                Report("position", "position set on the map without the camera: " + pose);
                if (State != PositionState.Found) SetState(PositionState.Found);
                PoseChanged?.Invoke(pose);
                return true;
            }

            manualOnly = false;
            if (!TrackingNormally())
            {
                FixMessage = "The camera is still getting ready. Move the phone slowly, then set your position again.";
                return false;
            }

            EndDoorFix();
            useAnchorAlignment = false;
            rotation = null;
            if (loadPending || waitingForRelocalisation)
            {
                loadPending = false;
                if (waitingForRelocalisation) AbandonMap();
                inMapFrame = false;
            }

            Transform frame = origin.TrackablesParent;
            Vector3 camera = frame.InverseTransformPoint(cameraTransform.position);
            Vector3 facing = frame.InverseTransformDirection(cameraTransform.forward + cameraTransform.up);
            double floorHeight = camera.y - AssumedPhoneHeightMetres;
            doorFixHits.Clear();
            if (raycasts.Raycast(new Ray(cameraTransform.position, -frame.up), doorFixHits, TrackableType.PlaneWithinPolygon) && doorFixHits.Count > 0)
            {
                Vector3 hit = frame.InverseTransformPoint(doorFixHits[0].pose.position);
                if (camera.y - hit.y >= MinimumDropToFloorMetres) floorHeight = hit.y;
            }

            try
            {
                alignment = PlanAlignment.FromPose(camera.x, camera.z, facing.x, facing.z, floorHeight, pose.X, pose.Z, pose.HeadingDegrees);
            }
            catch (ArgumentException e)
            {
                FixMessage = e.Message;
                return false;
            }

            floor = pose.Floor;
            CurrentArea = null;
            FixMessage = null;
            Status = "Located on the map (set by hand)";
            Report("position", string.Format(CultureInfo.InvariantCulture, "position set on the map: {0}; floor {1:F2} m below the camera", pose, camera.y - floorHeight));
            Track(force: true);
            return true;
        }

        public bool MarkDoorCorner()
        {
            DoorInfo door = FixingDoor;
            if (door == null) return false;
            if (!TrackingNormally())
            {
                FixMessage = "The camera is still getting ready. Move the phone slowly over the floor near the door, then mark.";
                return false;
            }

            doorFixHits.Clear();
            var middle = new Vector2(Screen.width / 2f, Screen.height / 2f);
            bool hit = raycasts.Raycast(middle, doorFixHits, TrackableType.PlaneWithinPolygon) && doorFixHits.Count > 0;
            if (!hit) hit = raycasts.Raycast(middle, doorFixHits, TrackableType.PlaneEstimated) && doorFixHits.Count > 0;
            if (!hit)
            {
                FixMessage = "No floor found under the circle yet. Move the phone slowly over the floor by the door, then mark.";
                return false;
            }

            Vector3 world = doorFixHits[0].pose.position; // hits are sorted nearest first
            if (cameraTransform.position.y - world.y < MinimumDropToFloorMetres)
            {
                FixMessage = "That looks higher than the floor. Aim at the corner where the door frame meets the floor.";
                return false;
            }

            Vector3 p = origin.TrackablesParent.InverseTransformPoint(world);
            var mark = new ArMark(CornersMarked == 0 ? door.Id + "-left" : door.Id + "-right", p.x, p.y, p.z);
            if (CornersMarked == 0)
            {
                fixLeft = mark;
                CornersMarked = 1;
                FixMessage = null;
                Status = "Door fix at " + door.DisplayName + ": mark the right corner";
                return false;
            }

            PlanAlignment fit = DoorFix.TryFit(door, fixLeft, mark, out string problem);
            if (fit == null)
            {
                CornersMarked = 0;
                FixMessage = problem;
                Report("position", "door fix refused at " + door.Key + ": " + problem);
                return false;
            }

            float seconds = Time.realtimeSinceStartup - fixStartedAt;
            Report("position", string.Format(CultureInfo.InvariantCulture,
                "door fix at {0}: corners {1:F2} m apart for a {2:F2} m door, {3:F0} s after choosing it",
                door.Key, DoorFix.MarkedWidth(fixLeft, mark), door.WidthMetres, seconds));
            EndDoorFix();
            alignment = fit;
            floor = door.Floor;
            CurrentArea = door.AreaId;
            Status = "Located at " + door.DisplayName + " (door fix)";
            Track(force: true);
            return true;
        }

        /// <summary>
        /// Logs every change of ARKit's tracking state with its reason and how long the previous state
        /// lasted, in every view. With the phone held flat the camera sees only the floor, and ARKit
        /// reports "insufficientFeatures" when it shows too little detail (decision record 9); this
        /// measures how often that happens.
        /// </summary>
        private void ReportTrackingChanges()
        {
            TrackingState tracking = Session.trackingState;
            NotTrackingReason reason = Session.notTrackingReason;
            ARSessionState arState = ARSession.state;
            if (hasTrackingSample && tracking == lastTrackingState && reason == lastNotTrackingReason && arState == lastArSessionState) return;
            hasTrackingSample = true;
            lastTrackingState = tracking;
            lastNotTrackingReason = reason;
            lastArSessionState = arState;

            string now = TrackingText();
            if (now == lastTracking) return;
            float t = Time.realtimeSinceStartup;
            string before = lastTracking == null
                ? ""
                : string.Format(CultureInfo.InvariantCulture, " (was {0} for {1:F1} s)", lastTracking, t - trackingChangedAt);
            Report("tracking", now + before);
            lastTracking = now;
            trackingChangedAt = t;
        }

        private string TrackingText() => TrackingNormally()
            ? "normal"
            : Session.trackingState + " " + Session.notTrackingReason;

        /// <summary>The camera's angle from straight down: about 0° with the phone flat, about 90° held upright.</summary>
        private float CameraTiltDegrees() => Vector3.Angle(cameraTransform.forward, -origin.TrackablesParent.up);

        private bool TrackingNormally() =>
            Session != null &&
            Session.trackingState == TrackingState.Tracking &&
            Session.notTrackingReason == NotTrackingReason.None &&
            ARSession.state == ARSessionState.SessionTracking;

        private void Track(bool force)
        {
            if (manualOnly) return; // 0b: the dot stays where the user put it
            float now = Time.realtimeSinceStartup;
            if (!TrackingNormally())
            {
                if (notTrackingSince < 0f) notTrackingSince = now;
                if (State == PositionState.Found && now - notTrackingSince >= LostAfterSeconds)
                {
                    Status = $"{CurrentArea}: tracking lost ({Session.notTrackingReason})";
                    SetState(PositionState.Lost);
                }

                return;
            }

            notTrackingSince = -1f;
            RefreshAnchorAlignment();
            UpdateWalls();

            // The camera in session coordinates. Facing uses forward + up, which points where the top
            // of the phone points when it lies flat and where the camera looks when it is held upright.
            Transform frame = origin.TrackablesParent;
            Vector3 position = frame.InverseTransformPoint(cameraTransform.position);
            Vector3 facing = frame.InverseTransformDirection(cameraTransform.forward + cameraTransform.up);
            PlanPose pose = Current.ToPlanPose(floor, position.x, position.z, facing.x, facing.z);

            bool found = State == PositionState.Found;
            if (!found || force || Moved(Pose, pose))
            {
                Pose = pose; // set before Found is raised, so listeners read the new pose
                if (!found) SetState(PositionState.Found);
                PoseChanged?.Invoke(pose);
            }
        }

        private void SetPlaneDetection(bool on)
        {
            if (planes == null) return;
            PlaneDetectionMode mode = on ? PlaneDetectionMode.Horizontal : PlaneDetectionMode.None;
            if (wantsWalls) mode |= PlaneDetectionMode.Vertical; // route guidance keeps reading the walls
            planes.requestedDetectionMode = mode;
            planes.enabled = mode != PlaneDetectionMode.None;
        }

        /// <summary>
        /// Lays the vertical planes ARKit tracks on the plan (with the uncorrected alignment) and lets the
        /// wall correction pair them with the plan's walls. Twice a second, only while guiding.
        /// </summary>
        private void UpdateWalls()
        {
            if (!wantsWalls || planes == null || PlanOf == null || alignment == null || FixingDoor != null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextWallsAt) return;
            nextWallsAt = now + WallSeconds;
            if (Current == null) return; // also restarts the correction after a new fix
            FloorPlan plan = PlanOf(floor);
            if (plan == null) return;

            seenWalls.Clear();
            Transform frame = origin.TrackablesParent;
            foreach (ARPlane plane in planes.trackables)
            {
                if (plane == null || plane.trackingState != TrackingState.Tracking || plane.subsumedBy != null || !plane.alignment.IsVertical()) continue;
                if (!TryWallSegment(plane, frame, out Vector3 a, out Vector3 b)) continue;
                (double ax, double az) = wallBase.ToPlan(a.x, a.z);
                (double bx, double bz) = wallBase.ToPlan(b.x, b.z);
                seenWalls.Add(new PlanSegment(ax, az, bx, bz));
            }

            if (!wallCorrection.Update(plan, seenWalls)) return;
            corrected = wallBase.Shifted(wallCorrection.OffsetX, wallCorrection.OffsetZ);
            double metres = WallCorrectionMetres;
            if (Math.Abs(metres - loggedWallMetres) >= 0.1 && now >= nextWallLogAt)
            {
                nextWallLogAt = now + 5f;
                loggedWallMetres = metres;
                Report("walls", string.Format(CultureInfo.InvariantCulture,
                    "correction {0:F2} m (x {1:F2}, z {2:F2}) from {3} of {4} walls seen",
                    metres, wallCorrection.OffsetX, wallCorrection.OffsetZ, wallCorrection.LastPairs, seenWalls.Count));
            }
        }

        /// <summary>
        /// A vertical plane as a floor-level segment in session coordinates: its horizontal extent through
        /// its centre, measured on its boundary. False for a plane that is not upright or has no extent.
        /// </summary>
        private static bool TryWallSegment(ARPlane plane, Transform frame, out Vector3 a, out Vector3 b)
        {
            a = default;
            b = default;
            NativeArray<Vector2> boundary = plane.boundary;
            if (!boundary.IsCreated || boundary.Length < 3) return false;
            Vector3 normal = frame.InverseTransformDirection(plane.normal);
            var along = new Vector3(-normal.z, 0f, normal.x); // horizontal, in the wall
            if (along.sqrMagnitude < 0.81f) return false;      // tilted more than about 25°: not a wall
            along.Normalize();
            Vector3 centre = frame.InverseTransformPoint(plane.center);
            float min = float.MaxValue, max = float.MinValue;
            Transform local = plane.transform;
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector3 p = frame.InverseTransformPoint(local.TransformPoint(new Vector3(boundary[i].x, 0f, boundary[i].y)));
                float t = Vector3.Dot(p - centre, along);
                if (t < min) min = t;
                if (t > max) max = t;
            }

            if (max - min < 0.01f) return false;
            a = centre + (along * min);
            b = centre + (along * max);
            return true;
        }

        /// <summary>
        /// Writes where the phone is now to the log, for checking accuracy afterwards: stand in the middle
        /// of a marked doorway, hold the phone above the threshold and tap. Returns a line for the panel.
        /// </summary>
        public string LogCheckPoint()
        {
            if ((alignment == null && !inMapFrame) || Session == null)
            {
                return "Not located yet: let the map relocalise, or start at a door.";
            }

            // Logged even while tracking is limited, with the tracking state and the phone's tilt,
            // so a walk with the phone held flat can be compared with one held upright.
            checkPoints++;
            Vector3 p = origin.TrackablesParent.InverseTransformPoint(cameraTransform.position);
            string detail = string.Format(CultureInfo.InvariantCulture, "{0} {1}: ar {2:F2}, {3:F2}, {4:F2}", CurrentArea, checkPoints, p.x, p.y, p.z);
            if (alignment != null)
            {
                (double x, double z) = Current.ToPlan(p.x, p.z);
                detail += string.Format(CultureInfo.InvariantCulture, "; plan floor {0} {1:F2}, {2:F2}", floor, x, z);
            }

            detail += string.Format(CultureInfo.InvariantCulture, "; tracking {0}; camera {1:F0}° from straight down", TrackingText(), CameraTiltDegrees());
            Report("check", detail);
            return "Logged check point " + checkPoints.ToString(CultureInfo.InvariantCulture) + (TrackingNormally() ? "." : " (tracking " + TrackingText() + ").");
        }
#else
        private void Update()
        {
            // ARKit world maps need the iPhone. The composition root does not use this class in the Editor.
        }

        public bool MarkDoorCorner()
        {
            FixMessage = "A door fix needs the iPhone.";
            return false;
        }

        public string LogCheckPoint() => "Check points need the iPhone.";

        public bool SetPosition(PlanPose pose)
        {
            FixMessage = "Setting the position needs the iPhone.";
            return false;
        }

        private void AbandonMap() => waitingForRelocalisation = false;

        private void ForgetPrepared(string area)
        {
        }

        private void Track(bool force)
        {
        }

        private void SetPlaneDetection(bool on)
        {
            if (planes != null) planes.enabled = on;
        }
#endif
    }
}
