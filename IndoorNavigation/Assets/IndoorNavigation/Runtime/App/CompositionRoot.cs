using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Adapters;
using IndoorNavigation.Adapters.AR;
using IndoorNavigation.Adapters.Data;
using IndoorNavigation.Adapters.Device;
using IndoorNavigation.Adapters.Placeholders;
using IndoorNavigation.Adapters.Search;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Search;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using IndoorNavigation.UI;
using IndoorNavigation.UI.Developer;
using IndoorNavigation.UI.Screens;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;

namespace IndoorNavigation.App
{
    /// <summary>
    /// The one place where the app is put together (Seemann 2011): it reads RunConfig, creates
    /// one adapter per port, hands them to the core, and connects the screens. Nothing else
    /// creates adapters, and nothing looks them up later. No logic lives here beyond wiring.
    /// </summary>
    public sealed class CompositionRoot : MonoBehaviour
    {
        private const string LastVenueKey = "IndoorNavigation.LastVenue";

        /// <summary>Where the placeholder position is "found": floor 1, by node j-vr-lab in the sample package.</summary>
        private static readonly PlanPose SampleStartPose = new PlanPose(1, 11.9, 15.0, 0);

        /// <summary>The same for the IKDC package: inside the VR lab, 3 m from its door (node n-vr-lab), where the tests start.</summary>
        private static readonly PlanPose IkdcStartPose = new PlanPose(1, 42.94, 61.96, 0);

        /// <summary>Doors of the IKDC package for a door fix in the Editor, at the corners in its manifest.</summary>
        private static readonly DoorInfo[] IkdcDoors =
        {
            new DoorInfo("d1", "inside-vrlab", 1, "VR lab", 39.956, 60.812, 39.932, 63.1, leadsToRoom: true),
            new DoorInfo("d1", "inside-vrlab", 1, "VR lab", 39.956, 60.812, 39.932, 63.1, leadsToRoom: true).FromInside(),
            new DoorInfo("d3", "stairs-elevator-zone", 1, "Electrical room, by stairs S1", 32.336, 37.456, 32.752, 36.256),
            new DoorInfo("d1", "toilet-zone", 1, "Toilet 1", 43.473, 77.701, 42.643, 77.678, leadsToRoom: true),
        };

        /// <summary>Doors of the sample package for a door fix in the Editor: the VR lab (also from inside), the stairs and the lifts.</summary>
        private static readonly DoorInfo[] SampleDoors =
        {
            new DoorInfo("d1", "area-1", 1, "VR lab (sample)", 11.45, 14.0, 12.35, 14.0, leadsToRoom: true),
            new DoorInfo("d1", "area-1", 1, "VR lab (sample)", 11.45, 14.0, 12.35, 14.0, leadsToRoom: true).FromInside(),
            new DoorInfo("d2", "area-1", 1, "Stairs (sample)", 19.55, 2.8, 20.45, 2.8),
            new DoorInfo("d1", "area-2", 2, "Lift (sample)", 11.45, 33.0, 12.35, 33.0),
            new DoorInfo("d2", "area-2", 2, "Stairs (sample)", 19.55, 2.8, 20.45, 2.8),
        };

        /// <summary>The AR overlay is updated this often, not every frame.</summary>
        private const float OverlaySeconds = 0.2f;
        // Frame rates come from RunConfig (build 28); these are the values when it is missing.
        private const int DefaultUiFps = 30;
        private int UiFps => config != null ? config.uiFps : DefaultUiFps;
        private int CameraFps => config != null ? config.cameraFps : DefaultUiFps;
        private int GestureFps => config != null ? config.gestureFps : 60;

        /// <summary>Build 29: draws a quiet 2D screen less often (RunConfig idleSeconds, idleRenderInterval).</summary>
        private IdleRenderPolicy idleRendering;
        private int appliedRenderInterval = 1;
        private static readonly Color OpaqueClearColour = new Color32(0xEE, 0xF0, 0xF2, 0xFF);

        [SerializeField] private RunConfig config;
        [SerializeField] private UIDocument document;

        [Tooltip("XR Origin > Camera Offset > Main Camera. Needed when attitude is Real.")]
        [SerializeField] private Transform arCamera;

        [Tooltip("The AR Session object, left inactive in the scene. Started when the app first needs the camera (screen 1).")]
        [SerializeField] private GameObject arSession;

        [Tooltip("The XR Origin. Needed when position is Real.")]
        [SerializeField] private XROrigin xrOrigin;

        [Tooltip("The AR Raycast Manager on the XR Origin. Needed to mark door corners when recording a world map.")]
        [SerializeField] private ARRaycastManager raycastManager;

        [Tooltip("Optional: the AR Plane Manager on the XR Origin, left disabled. Switched on only while recording or marking a door.")]
        [SerializeField] private ARPlaneManager planeManager;

        [Tooltip("An unlit material (URP > Unlit) for the route and door posts drawn in the camera view.")]
        [SerializeField] private Material routeMaterial;

        private AppSession session;
        private AreaMapStore mapStore;
        private WorldMapPositionSource realPositionSource;
        private ARSession arSessionComponent;
        private Camera mainArCamera;
        private ARCameraBackground cameraBackground;
        private AROcclusionManager occlusionManager;
        private CameraClearFlags savedClearFlags;
        private Color savedBackgroundColour;
        private int savedCullingMask;
        private bool cameraRenderingSuspended;
        private int appliedTargetFps;
        private MapLibraryPresenter mapLibraryPresenter;
        private MapRecorderPresenter mapRecorderPresenter;
        private IosAltimeter altimeterSource;
        private Action<string> altimeterDiagnostic;
        private ArRouteOverlay overlay;
        private readonly List<DoorInfo> visibleDoors = new List<DoorInfo>();
        private bool showDoorsInAr;
        private float nextOverlayAt;

        private void Awake()
        {
            // Keep the app strictly portrait even when iOS Portrait Orientation Lock is off.
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = ScreenOrientation.Portrait;
        }

        private void Start()
        {
            Debug.Log("[IndoorNavigation] Composition root started");
            QualitySettings.vSyncCount = 0;
            SetTargetFrameRate(UiFps);
            if (config == null || document == null)
            {
                Debug.LogError("[IndoorNavigation] Set RunConfig and UIDocument on CompositionRoot in the Inspector.");
                enabled = false;
                return;
            }

            // 1. Adapters: one per port, as RunConfig says.
            var clock = new SystemClock();
            string packageFolder = ChoosePackageFolder();
            var log = new JsonLinesSessionLog(
                Path.Combine(Application.persistentDataPath, "SessionLogs"), clock.UtcNow, echoToConsole: Application.isEditor);

            // A real port that is not built yet stops the app at once, with a clear message.
            if (config.venueData == PortVersion.Real) throw NotBuiltYet("venue data", "week 4");
            var placeholderDirectory = new PlaceholderVenueDirectory(packageFolder);
            var placeholderRepository = new PlaceholderVenueRepository(packageFolder, Path.Combine(Application.persistentDataPath, "installed-venues.txt"));

            // Real ports that read the phone's sensors use their placeholder in the Editor, so the
            // Editor keys keep working. The session log says when that happened.
            bool onPhone = !Application.isEditor;
            var editorFallbacks = new List<string>();

            PlaceholderPositionSource placeholderPosition = null;
            WorldMapPositionSource realPosition = null;
            AreaMapRecorder recorder = null;
            IPositionSource position;
            if (config.position == PortVersion.Real && onPhone)
            {
                arSessionComponent = RequireArReferences();
                CacheCameraComponents();
                mapStore = new AreaMapStore(Path.Combine(Application.persistentDataPath, "WorldMaps"));
                realPosition = gameObject.AddComponent<WorldMapPositionSource>();
                realPosition.Init(arSessionComponent, xrOrigin, arCamera, raycastManager, planeManager, mapStore, AreaById, PackageAreas);
                recorder = gameObject.AddComponent<AreaMapRecorder>();
                ARPointCloudManager pointClouds = PointCloudsForRecording();
                recorder.Init(arSessionComponent, xrOrigin, raycastManager, planeManager, mapStore, realPosition, AreaById, pointClouds, AnchorsForRecording());
                featurePoints = gameObject.AddComponent<FeaturePointFeed>();
                featurePoints.Init(xrOrigin, pointClouds);
                mapRecorder = recorder;
                position = realPosition;
                realPositionSource = realPosition;
                overlay = gameObject.AddComponent<ArRouteOverlay>();
                overlay.Init(xrOrigin, routeMaterial);
                occlusionManager = DepthOcclusion.Enable(arCamera); // switched on only when 3D AR content is visible (decision record 12)
            }
            else
            {
                CacheCameraComponents();
                if (config.position == PortVersion.Real) editorFallbacks.Add("position");
                bool ikdc = IsIkdc(packageFolder);
                placeholderPosition = new PlaceholderPositionSource(ikdc ? IkdcStartPose : SampleStartPose, ikdc ? IkdcDoors : SampleDoors);
                position = placeholderPosition;
            }

            // Searches the package's catalogue; the sample package keeps its scripted answers.
            var placeholderSearch = new PlaceholderPlaceSearch(() => session?.Venue);
            // Build 26 (decision record 20): Real is Apple's on-device language model, with the
            // keyword search above as its fallback. Off the iPhone the model is never available,
            // so the Editor answers with keywords and shows the keyword banner.
            IPlaceSearch search = placeholderSearch;
            if (config.search == PortVersion.Real)
            {
                onDeviceSearch = new OnDevicePlaceSearch(() => session?.Venue, new IosOnDeviceModel(), placeholderSearch, (e, d) => session?.LogExternal(e, d));
                search = onDeviceSearch;
                if (!onPhone) editorFallbacks.Add("search");
            }

            PlaceholderDeviceAttitude placeholderAttitude = null;
            IDeviceAttitude attitude;
            if (config.attitude == PortVersion.Real && onPhone)
            {
                if (arCamera == null) throw new InvalidOperationException("Attitude is Real, so set AR Camera on CompositionRoot.");
                var cameraAttitude = gameObject.AddComponent<ArCameraAttitude>();
                cameraAttitude.Init(arCamera);
                attitude = cameraAttitude;
            }
            else
            {
                if (config.attitude == PortVersion.Real) editorFallbacks.Add("attitude");
                placeholderAttitude = gameObject.AddComponent<PlaceholderDeviceAttitude>();
                attitude = placeholderAttitude;
            }

            // The barometer notices a floor change after a lift ride or the stairs (build 21). Only a phone has one.
            IosAltimeter altimeter = onPhone ? gameObject.AddComponent<IosAltimeter>() : null;
            altimeterSource = altimeter;

            // 2. The core, with the ports plugged in.
            var study = new StudySettings { ParticipantCode = config.participantCode, Condition = config.condition };
            string rememberedVenue = config.rememberBuilding ? PlayerPrefs.GetString(LastVenueKey, "") : "";
            session = new AppSession(
                placeholderDirectory, placeholderRepository, position, search,
                attitude, log, clock, study, rememberedVenue, altimeter);
            session.Changed += OnSessionChanged;
            idleRendering = new IdleRenderPolicy(config.idleSeconds > 0 ? config.idleSeconds : 2f, config.idleRenderInterval);
            if (realPosition != null)
            {
                realPosition.Diagnostic += session.LogExternal;
                realPosition.PlanOf = floor => session.Venue?.PlanOf(floor); // for the wall correction (build 22)
            }
            if (altimeter != null)
            {
                altimeterDiagnostic = detail => session.LogExternal("barometer", detail);
                altimeter.Diagnostic += altimeterDiagnostic;
                altimeter.Begin();
            }
            if (recorder != null) recorder.Diagnostic += session.LogExternal;

            // Build 25: can Apple's on-device language model run here (the RQ2 search)? Asked once at start.
            string onDeviceModel = OnDeviceModel.Availability();
            onDeviceModelStatus = onDeviceModel;

            // 3. The screens: one presenter per screen code (screen index in the blueprint).
            VisualElement root = document.rootVisualElement;
            // Build 29: any touch counts as activity, so drawing is at full rate before the finger lifts.
            root.RegisterCallback<PointerDownEvent>(_ => MarkActive(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(_ => MarkActive(), TrickleDown.TrickleDown);
            root.RegisterCallback<WheelEvent>(_ => MarkActive(), TrickleDown.TrickleDown);
            var host = new ScreenHost(session);
            host.AttachToast(root.Q<VisualElement>("app"));
            Func<IReadOnlyList<Vector2>> dots = featurePoints == null ? null : (Func<IReadOnlyList<Vector2>>)(() => featurePoints.Points);
            host.Add(ScreenCodes.ChooseBuilding, new BuildingSearchPresenter(ScreenElement(root, "V1"), session));
            host.Add(ScreenCodes.GettingData, new DownloadingPresenter(ScreenElement(root, "V3"), session));
            host.Add(ScreenCodes.Locate, new LocatePresenter(ScreenElement(root, "1"), session, dots));
            host.Add(ScreenCodes.MarkDoor, new MarkDoorPresenter(ScreenElement(root, "1b"), session));
            host.Add(ScreenCodes.SetOnMap, new SetOnMapPresenter(ScreenElement(root, "1c"), session));
            host.Add(ScreenCodes.Ask, new AskPresenter(ScreenElement(root, "2"), session));
            ScreenElement(root, "2")?.Q<TextField>("request")?.RegisterCallback<FocusInEvent>(_ => onDeviceSearch?.Prewarm());
            host.Add(ScreenCodes.Clarify, new ClarifyPresenter(ScreenElement(root, "3"), session));
            host.Add(ScreenCodes.Suggestions, new SuggestionsPresenter(ScreenElement(root, "4"), session));
            host.Add(ScreenCodes.Preview, new PreviewPresenter(ScreenElement(root, "5"), session));
            var mapPresenter = new NavigateMapPresenter(ScreenElement(root, "B"), session);
            host.Add(ScreenCodes.Map2D, mapPresenter);
            host.Add(ScreenCodes.OtherFloor, mapPresenter);
            PinLookup pin = overlay == null ? null : (PinLookup)overlay.TryGetPinViewport;
            host.Add(ScreenCodes.ArGuidance, new NavigateArPresenter(ScreenElement(root, "A"), session, pin, dots));
            host.Add(ScreenCodes.Arrived, new ArrivedPresenter(ScreenElement(root, "G"), session, path => LoadPhoto(packageFolder, path)));

            // D · the 3D miniature, drawn by its own camera into a texture (decision record 8).
            var miniature = new GameObject("Miniature").AddComponent<MiniatureRenderer>();
            miniature.Init(routeMaterial);
            host.Add(ScreenCodes.Miniature3D, new MiniaturePresenter(ScreenElement(root, "D"), session, miniature));

            // 4. The developer panel (W), only in development builds of the config.
            //    With the real position, it also opens the world-map recorder.
            VisualElement panelElement = root.Q<VisualElement>("developer-panel");
            VisualElement hotspot = root.Q<VisualElement>("developer-hotspot");
            VisualElement recorderElement = root.Q<VisualElement>("map-recorder");
            if (recorderElement != null) ScreenPresenter.SetVisible(recorderElement, false);
            VisualElement libraryElement = root.Q<VisualElement>("map-library");
            if (libraryElement != null) ScreenPresenter.SetVisible(libraryElement, false);
            if (config.developerPanel)
            {
                MapRecordingActions recording = recorder == null ? null : new MapRecordingActions(recorder, realPosition, mapStore, () => session.Venue, overlay);
                var cover = new AppCover(root.Q<VisualElement>("app"));
                MapRecorderPresenter recorderPresenter = recording == null ? null : new MapRecorderPresenter(recorderElement, recording, session, cover);
                MapLibraryPresenter maps = recording == null ? null : new MapLibraryPresenter(libraryElement, recording, recorderPresenter, session, cover);
                mapRecorderPresenter = recorderPresenter;
                mapLibraryPresenter = maps;
                Func<string> positionStatus = realPosition == null ? (Func<string>)null : () => realPosition.Status + "\nOn-device model: " + onDeviceModel;
                Func<string> checkPoint = realPosition == null ? (Func<string>)null : realPosition.LogCheckPoint;
                var actions = new DeveloperActions(session, placeholderRepository, placeholderPosition, placeholderAttitude, placeholderSearch);
                Func<bool> doorsInAr = overlay == null ? (Func<bool>)null : () => showDoorsInAr = !showDoorsInAr;
                Func<IProgress<string>, Task<string>> searchTest = onDeviceSearch == null ? (Func<IProgress<string>, Task<string>>)null : RunSearchTestAsync;
                var panel = new DeveloperPanelPresenter(panelElement, hotspot, session, actions, maps, positionStatus, checkPoint, doorsInAr, searchTest);
                gameObject.AddComponent<DeveloperKeys>().Init(actions, panel, root);
            }
            else
            {
                if (panelElement != null) ScreenPresenter.SetVisible(panelElement, false);
                if (hotspot != null) ScreenPresenter.SetVisible(hotspot, false);
            }

            // 5. Go.
            Debug.Log("[IndoorNavigation] Session log: " + log.FilePath);
            session.LogExternal("venue", "package folder " + packageFolder);
            session.LogExternal("model", "on-device language model: " + onDeviceModel);
            foreach (string port in editorFallbacks)
            {
                session.LogExternal("config", port + " is Real but needs the iPhone; the Editor uses the placeholder");
            }
            host.Refresh();
            Run(session.StartAsync());
        }

        /// <summary>
        /// Draws the route ahead in the camera view on screen A, and the door posts when switched on in
        /// panel W, through the current alignment. Five times a second is smooth enough, as the lines
        /// stay put in the room between updates.
        /// </summary>
        private AreaMapRecorder mapRecorder;

        /// <summary>RQ2's search on the on-device model (build 26), or null with the placeholder search.</summary>
        private OnDevicePlaceSearch onDeviceSearch;

        /// <summary>What the on-device model answered when asked at start (build 25), for the logs.</summary>
        private string onDeviceModelStatus;

        /// <summary>
        /// RQ2's offline test list (build 28, decision record 22): the building's requests from
        /// Resources/RQ2/&lt;venue&gt;-requests.txt go to the on-device model's search and to the keyword search,
        /// one at a time. The results are written as CSV beside the session logs (Files app) and the summary
        /// to the session log. The visitor's session is not touched.
        /// </summary>
        private async Task<string> RunSearchTestAsync(IProgress<string> progress)
        {
            VenuePackage venue = session?.Venue;
            if (venue == null || onDeviceSearch == null) return "Choose a building first.";
            string listName = "RQ2/" + venue.Id.ToLowerInvariant() + "-requests";
            var list = Resources.Load<TextAsset>(listName);
            if (list == null) return "No RQ2 test list for " + venue.Name + " (Resources/" + listName + ".txt).";
            IReadOnlyList<SearchCase> cases = SearchBenchmark.Parse(list.text);
            OnDevicePlaceSearch model = onDeviceSearch;
            var systems = new List<(string Name, Func<SearchRequest, CancellationToken, Task<SearchAnswer>> Search)>
            {
                ("model", (r, c) => model.SearchAsync(r, c)),
                ("keywords", (r, c) => Task.FromResult(PlaceholderPlaceSearch.SearchCatalogue(venue, r))),
            };
            session.LogExternal("rq2test", "start: " + cases.Count + " requests, package " + venue.PackageVersion + ", " + onDeviceModelStatus);
            IReadOnlyList<SearchCaseResult> results = await SearchBenchmark.RunAsync(cases, systems,
                text => new SearchRequest(venue.Id, venue.PackageVersion, text, null, false), progress, CancellationToken.None);
            string summary = SearchBenchmark.Summary(results);
            string folder = Path.Combine(Application.persistentDataPath, "SessionLogs");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "rq2-test-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".csv");
            File.WriteAllText(file, SearchBenchmark.Csv(results));
            foreach (string line in summary.Split('\n')) session.LogExternal("rq2test", line);
            session.LogExternal("rq2test", "saved " + Path.GetFileName(file));
            return summary + "\nSaved " + Path.GetFileName(file) + " with the session logs (Files app).";
        }

        /// <summary>ARKit's feature points for screen 1's positioning guide (build 24); null in the Editor.</summary>
        private FeaturePointFeed featurePoints;

        private void LateUpdate()
        {
            if (session == null) return;
            UpdatePowerAndCameraState();
            if (overlay == null) return;
            // Always show the corner just marked, including the first half of a door. No saved
            // alignment or developer toggle is needed. LateUpdate follows AR trackable updates.
            // Build 22: ARKit looks for walls only while the route is followed and the camera is tilted up enough to see walls.
            bool recording = mapRecorder != null && (mapRecorder.IsRecording || mapRecorder.IsTesting);
            bool seesWalls = arCamera == null || ArCameraAttitude.PitchFromForward(arCamera.forward) >= 25.0;
            realPositionSource.WantsWalls = !recording && !session.CameraDenied && !session.AwaitingFloorChange
                && session.State == SessionState.Navigating && seesWalls;
            // Build 24: the dots only while the room is being matched on screen 1, or the position is uncertain in AR (F2).
            bool matching = session.Screen == ScreenCodes.Locate && !session.CameraDenied && session.TryingMap
                && !session.ChoosingFloor && session.LocateHint != LocateHint.UseDoor;
            bool uncertainInAr = session.Screen == ScreenCodes.ArGuidance && !session.CameraDenied && session.PositionState != PositionState.Found;
            featurePoints?.Want(!recording && (matching || uncertainInAr), recording);

            if (mapRecorder != null && mapRecorder.IsRecording)
            {
                overlay.HidePath();
                overlay.ShowCorners(mapRecorder.VisibleMarks);
                nextOverlayAt = 0f;
                return;
            }
            if (mapRecorder != null && mapRecorder.IsTesting)
            {
                overlay.HidePath();
                overlay.ShowCorners(realPositionSource.MapCorners);
                nextOverlayAt = 0f;
                return;
            }
            if (Time.realtimeSinceStartup < nextOverlayAt) return;
            nextOverlayAt = Time.realtimeSinceStartup + OverlaySeconds;

            PlanAlignment alignment = realPositionSource.Alignment;
            bool found = session.PositionState == PositionState.Found && alignment != null;
            if (found && session.Route != null && session.Screen == ScreenCodes.ArGuidance && !session.AwaitingFloorChange)
            {
                ArGuidanceFrame guidance = ArGuidance.Plan(
                    session.Route, session.NextNodeIndex, session.Pose, session.Venue?.PlanOf(session.Pose.Floor), session.Tuning, session.Steps);
                overlay.ShowPath(alignment, guidance.Points, guidance.MetresToDestination, guidance.ReachesDestination, guidance.PinAt);
                overlay.ShowTurn(alignment, guidance.TurnAt, TurnSignDegrees(guidance.Turn), IsRightTurn(guidance.Turn));
            }
            else
            {
                overlay.HidePath();
            }

            if (showDoorsInAr && found && realPositionSource.MapCorners != null)
            {
                overlay.ShowCorners(realPositionSource.MapCorners);
            }
            else if (showDoorsInAr && found)
            {
                // Only the doors in the frame the position is in now: before the package places every
                // recording on one plan, each recording has its own.
                visibleDoors.Clear();
                foreach (DoorInfo door in realPositionSource.Doors)
                {
                    if (door.AreaId == realPositionSource.CurrentArea) visibleDoors.Add(door);
                }

                overlay.ShowDoors(alignment, visibleDoors);
            }
            else
            {
                overlay.HideDoors();
            }
        }

        /// <summary>Leaving the app interrupts the AR session; the log says when, for reading relocalisation and recording results.</summary>
        private void OnApplicationPause(bool paused)
        {
            session?.LogExternal("app", paused ? "left the screen" : "back on screen");
        }

        private void OnDestroy()
        {
            SetRenderInterval(1); // the next scene draws every frame
            if (session != null)
            {
                session.Changed -= OnSessionChanged;
                if (realPositionSource != null) realPositionSource.Diagnostic -= session.LogExternal;
                if (mapRecorder != null) mapRecorder.Diagnostic -= session.LogExternal;
                if (altimeterSource != null && altimeterDiagnostic != null) altimeterSource.Diagnostic -= altimeterDiagnostic;
                session.Dispose();
            }
        }

        private void MarkActive()
        {
            idleRendering?.MarkActive(Time.realtimeSinceStartupAsDouble);
            SetRenderInterval(1);
        }

        private void SetRenderInterval(int interval)
        {
            if (appliedRenderInterval == interval) return;
            appliedRenderInterval = interval;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
        }

        /// <summary>Two small platform jobs that follow the session: the camera and the remembered building.</summary>
        private void OnSessionChanged()
        {
            if (!session.LastChangeFromPose) MarkActive(); // a new screen, state or answer: draw it at once
            if (session.State == SessionState.Locating)
            {
                if (arSession != null && !arSession.activeSelf)
                {
                    arSession.SetActive(true); // iOS asks for camera permission here, after the download (V3)
                }

                if (config.rememberBuilding && session.Venue != null && PlayerPrefs.GetString(LastVenueKey, "") != session.Venue.Id)
                {
                    PlayerPrefs.SetString(LastVenueKey, session.Venue.Id);
                    PlayerPrefs.Save();
                }
            }

            UpdatePowerAndCameraState();
        }

        private void CacheCameraComponents()
        {
            mainArCamera = arCamera != null ? arCamera.GetComponent<Camera>() : Camera.main;
            if (mainArCamera == null) return;
            mainArCamera.allowHDR = false;
            mainArCamera.allowMSAA = false;
            savedClearFlags = mainArCamera.clearFlags;
            savedBackgroundColour = mainArCamera.backgroundColor;
            savedCullingMask = mainArCamera.cullingMask & ~(1 << MiniatureRenderer.Layer);
            mainArCamera.cullingMask = savedCullingMask;
            cameraBackground = mainArCamera.GetComponent<ARCameraBackground>();
        }

        private void SetTargetFrameRate(int fps)
        {
            if (appliedTargetFps == fps && Application.targetFrameRate == fps) return;
            appliedTargetFps = fps;
            Application.targetFrameRate = fps;
        }

        /// <summary>
        /// Thermal & battery budget:
        /// - Frame rates from RunConfig (build 28): 60 fps only while a map or 3D gesture is in flight; 30 fps
        ///   on 2D screens, while on-device smart search runs, and with the camera feed (it was 60 there in
        ///   c350ed2; halving it was the largest cut left in Unity's own drawing).
        /// - Behind opaque screens, skips the 4K ARCameraBackground video/depth blit and 3D culling while
        ///   keeping the Camera's solid clear (for UI Toolkit) and ARSession 6DoF tracking alive.
        /// - LiDAR environment depth (AROcclusionManager) runs only when 3D AR geometry is visible.
        /// - ARSession itself pauses when back on V1/V2/V3 or when camera access is off (0b).
        /// </summary>
        private void UpdatePowerAndCameraState()
        {
            if (session == null) return;
            bool recorderOpen = mapRecorderPresenter != null && mapRecorderPresenter.IsOpen;
            bool libraryOpen = mapLibraryPresenter != null && mapLibraryPresenter.IsOpen;
            string screen = session.Screen;

            bool needsArSession = recorderOpen || libraryOpen
                || (!session.CameraDenied && session.State != SessionState.ChoosingBuilding && session.State != SessionState.GettingData);
            if (arSessionComponent != null && arSession != null && arSession.activeSelf && arSessionComponent.enabled != needsArSession)
            {
                arSessionComponent.enabled = needsArSession;
            }

            bool cameraVisible = recorderOpen || (!libraryOpen && !session.CameraDenied
                && (screen == ScreenCodes.Locate || screen == ScreenCodes.MarkDoor || screen == ScreenCodes.ArGuidance));

            bool needsDepth = cameraVisible && (recorderOpen || screen == ScreenCodes.ArGuidance || showDoorsInAr);
            if (occlusionManager != null && occlusionManager.enabled != needsDepth)
            {
                occlusionManager.enabled = needsDepth;
            }

            if (mainArCamera != null)
            {
                bool suspendCameraPass = !cameraVisible;
                if (suspendCameraPass != cameraRenderingSuspended)
                {
                    cameraRenderingSuspended = suspendCameraPass;
                    if (cameraBackground != null) cameraBackground.enabled = !suspendCameraPass;
                    if (suspendCameraPass)
                    {
                        mainArCamera.cullingMask = 0;
                        mainArCamera.clearFlags = CameraClearFlags.SolidColor;
                        mainArCamera.backgroundColor = OpaqueClearColour;
                    }
                    else
                    {
                        savedCullingMask &= ~(1 << MiniatureRenderer.Layer);
                        mainArCamera.cullingMask = savedCullingMask;
                        mainArCamera.clearFlags = savedClearFlags;
                        mainArCamera.backgroundColor = savedBackgroundColour;
                    }
                }
            }

            // Build 29: motion runs at the gesture rate too, so a 0.22 s entrance has about 13 frames, not 7;
            // while the on-device model runs on 3b (session.Searching), step down to 15 fps so the GPU yields
            // thermal headroom to the Neural Engine (3b's dots step once every 300 ms).
            bool interactive = session.View.Interacting || UiMotion.Running;
            bool quietModelRun = session.Searching && !interactive && !cameraVisible && KeyboardAvoidance.Cover() <= 0.001f;
            SetTargetFrameRate(interactive ? GestureFps : cameraVisible ? CameraFps : quietModelRun ? 15 : UiFps);

            // Build 29: a quiet 2D screen is drawn every second frame (RunConfig); touch and session keep every frame.
            if (idleRendering != null)
            {
                bool spinning = session.State == SessionState.GettingData;
                bool busy = cameraVisible || recorderOpen || spinning || interactive
                    || KeyboardAvoidance.Cover() > 0.001f;
                SetRenderInterval(idleRendering.Interval(Time.realtimeSinceStartupAsDouble, busy));
            }
        }

        private static VisualElement ScreenElement(VisualElement root, string code) => root.Q<VisualElement>("screen-" + code);

        /// <summary>
        /// The venue's area with this id, else the saved map's own area; read when needed, because the
        /// venue loads after start-up.
        /// </summary>
        private IReadOnlyList<AreaInfo> PackageAreas() => session?.Venue?.Manifest.Areas;

        private AreaInfo AreaById(string areaId) => RecordingAreas.Find(session?.Venue, areaId, mapStore == null ? null : (Func<string, AreaInfo>)mapStore.TryReadArea);

        /// <summary>The real position needs the AR objects from the scene; says which one is missing.</summary>
        private ARSession RequireArReferences()
        {
            ARSession component = arSession != null ? arSession.GetComponent<ARSession>() : null;
            if (component == null) throw new InvalidOperationException("Position is Real, so set AR Session on CompositionRoot.");
            if (xrOrigin == null) throw new InvalidOperationException("Position is Real, so set XR Origin on CompositionRoot.");
            if (arCamera == null) throw new InvalidOperationException("Position is Real, so set AR Camera on CompositionRoot.");
            if (raycastManager == null) throw new InvalidOperationException("Position is Real, so add an AR Raycast Manager to the XR Origin and set it on CompositionRoot.");
            // Keep Unity's render loop under our own thermal frame-rate policy instead of ARKit forcing 60 fps.
            component.matchFrameRateRequested = false;
            return component;
        }

        /// <summary>
        /// ARKit's feature points, for the recorder's live map. Added to the XR Origin if the scene has no
        /// AR Point Cloud Manager, and switched off until a recording starts.
        /// </summary>
        private ARPointCloudManager PointCloudsForRecording()
        {
            ARPointCloudManager manager = xrOrigin.GetComponent<ARPointCloudManager>();
            if (manager == null) manager = xrOrigin.gameObject.AddComponent<ARPointCloudManager>();
            manager.enabled = false;
            return manager;
        }

        /// <summary>
        /// The recorder puts an ARKit anchor on every marked corner, so the corners move with ARKit's
        /// corrections while the map is recorded (decision record 7, amended 30 Oct). Added here like
        /// the point clouds, so the scene needs no change. It stays enabled: anchors are tracked only
        /// while their manager runs.
        /// </summary>
        private ARAnchorManager AnchorsForRecording()
        {
            ARAnchorManager manager = xrOrigin.GetComponent<ARAnchorManager>();
            if (manager == null) manager = xrOrigin.gameObject.AddComponent<ARAnchorManager>();
            manager.enabled = true;
            return manager;
        }

        /// <summary>
        /// A package copied into the app's Documents folder, as VenuePackage/, wins over the
        /// packages built into the app, so new venue data reaches the phone without a rebuild.
        /// Built in: IKDC floor 1 (the demo zone, 31 Oct), else the sample package.
        /// </summary>
        private static string ChoosePackageFolder()
        {
            string copied = Path.Combine(Application.persistentDataPath, "VenuePackage");
            if (File.Exists(Path.Combine(copied, "manifest.json"))) return copied;
            string ikdc = Path.Combine(Application.streamingAssetsPath, "IKDC");
            return File.Exists(Path.Combine(ikdc, "manifest.json")) ? ikdc : Path.Combine(Application.streamingAssetsPath, "SamplePackage");
        }

        /// <summary>How far the AR turn sign's arrow bends for a step (slight 45, turn 90, sharp 135, around 180).</summary>
        private static double TurnSignDegrees(Manoeuvre turn)
        {
            if (turn == null) return 0;
            switch (turn.Kind)
            {
                case ManoeuvreKind.SlightLeft:
                case ManoeuvreKind.SlightRight: return 45;
                case ManoeuvreKind.SharpLeft:
                case ManoeuvreKind.SharpRight: return 135;
                case ManoeuvreKind.TurnAround: return 180;
                default: return 90;
            }
        }

        private static bool IsRightTurn(Manoeuvre turn) =>
            turn != null && (turn.Kind == ManoeuvreKind.SlightRight || turn.Kind == ManoeuvreKind.Right || turn.Kind == ManoeuvreKind.SharpRight);

        /// <summary>
        /// G: a place's photo from the package folder. Only paths inside the folder are read, so a
        /// catalogue entry cannot point the app at another file.
        /// </summary>
        private static Texture2D LoadPhoto(string packageFolder, string relativePath)
        {
            string root = Path.GetFullPath(packageFolder);
            string full = Path.GetFullPath(Path.Combine(root, relativePath));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full)) return null;
            var texture = new Texture2D(2, 2);
            if (texture.LoadImage(File.ReadAllBytes(full))) return texture;
            Destroy(texture);
            return null;
        }

        /// <summary>Whether the package in this folder is IKDC's, for the Editor's placeholder start and doors.</summary>
        private static bool IsIkdc(string packageFolder)
        {
            try
            {
                return File.ReadAllText(Path.Combine(packageFolder, "manifest.json")).Contains("\"ikdc\"");
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static NotSupportedException NotBuiltYet(string port, string when) =>
            new NotSupportedException($"The real {port} adapter arrives in {when}. Set {port} to Placeholder in RunConfig.");

        private static async void Run(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
