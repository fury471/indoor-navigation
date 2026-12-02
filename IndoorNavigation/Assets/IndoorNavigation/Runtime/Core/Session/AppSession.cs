using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Ready;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Search;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Session
{
    /// <summary>
    /// The heart of the app. It owns the session state machine and the view mode, talks to
    /// the world only through ports, and raises <see cref="Changed"/> whenever something a
    /// screen shows has changed. Screens call its public methods (requests) and read its
    /// properties; they never open each other (decision record 2).
    /// </summary>
    public sealed class AppSession : IDisposable
    {
        /// <summary>The position is logged at most this often, for counting wrong turns afterwards.</summary>
        public const double PoseLogIntervalSeconds = 1.0;

        private readonly IVenueDirectory directory;
        private readonly IVenueRepository repository;
        private readonly IPositionSource position;
        private readonly IPlaceSearch search;
        private readonly ISessionLog log;
        private readonly IClock clock;
        private readonly SessionMachine machine;
        private readonly TiltSwitch tilt = new TiltSwitch();
        private readonly LocateGuide guide = new LocateGuide();

        private CancellationTokenSource downloadCancel;
        private DateTime lastPoseLogUtc = DateTime.MinValue;
        private int searchNumber; // tells the latest search apart from older ones still running
        private int lastLocateSecond = -1;
        private PlanPose? lastFound;
        private readonly IDeviceAttitude attitude;
        private readonly IAltimeter altimeter;
        private readonly FloorChangeDetector floorChange = new FloorChangeDetector();
        private int floorChangeBase; // the floor the barometer counts from
        private PlanPose? plannedFrom;
        private bool replanWhenFound;
        private readonly OffRouteMonitor offRoute = new OffRouteMonitor();

        /// <param name="altimeter">The barometer, or null: floor changes are then confirmed by the user alone (screen E).</param>
        public AppSession(
            IVenueDirectory directory,
            IVenueRepository repository,
            IPositionSource position,
            IPlaceSearch search,
            IDeviceAttitude attitude,
            ISessionLog log,
            IClock clock,
            StudySettings study,
            string rememberedVenueId = null,
            IAltimeter altimeter = null,
            NavigationTuning tuning = null,
            RouteChoiceSettings routeChoices = null)
        {
            Tuning = tuning ?? NavigationTuning.Default;
            RouteChoices = routeChoices ?? RouteChoiceSettings.Default;
            this.directory = directory ?? throw new ArgumentNullException(nameof(directory));
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            this.position = position ?? throw new ArgumentNullException(nameof(position));
            this.search = search ?? throw new ArgumentNullException(nameof(search));
            this.log = log ?? throw new ArgumentNullException(nameof(log));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.attitude = attitude ?? throw new ArgumentNullException(nameof(attitude));
            Study = study ?? new StudySettings();

            // First start: choose a building. Later starts: check the remembered building for updates.
            SelectedVenueId = string.IsNullOrEmpty(rememberedVenueId) ? null : rememberedVenueId;
            machine = new SessionMachine(SelectedVenueId == null ? SessionState.ChoosingBuilding : SessionState.GettingData);

            machine.StateChanged += OnStateChanged;
            position.StateChanged += OnPositionStateChanged;
            position.PoseChanged += OnPoseChanged;
            position.CameraChanged += OnCameraChanged;
            attitude.PitchChanged += OnPitchChanged;
            tilt.PoseChanged += OnTiltPoseChanged;
            this.altimeter = altimeter;
            if (altimeter != null) altimeter.AltitudeChanged += OnAltitudeChanged;
        }

        public void Dispose()
        {
            machine.StateChanged -= OnStateChanged;
            position.StateChanged -= OnPositionStateChanged;
            position.PoseChanged -= OnPoseChanged;
            position.CameraChanged -= OnCameraChanged;
            attitude.PitchChanged -= OnPitchChanged;
            tilt.PoseChanged -= OnTiltPoseChanged;
            if (altimeter != null) altimeter.AltitudeChanged -= OnAltitudeChanged;
            downloadCancel?.Cancel();
            downloadCancel?.Dispose();
            downloadCancel = null;
        }

        /// <summary>True when the barometer can notice a floor change, so screen E can say it will.</summary>
        public bool DetectsFloorChanges => altimeter?.Available ?? false;

        /// <summary>Raised after anything a screen shows has changed. Presenters re-read the properties.</summary>
        public event Action Changed;

        // ------------------------------------------------------------------
        // What screens read
        // ------------------------------------------------------------------

        public SessionState State => machine.State;
        public ViewMode View { get; } = new ViewMode();

        /// <summary>North-up or heading-up on the 2D map (blueprint: Orientation, screens B and C). Kept for the whole session.</summary>
        public MapOrientation MapOrientation { get; private set; } = MapOrientation.NorthUp;

        /// <summary>The camera's horizontal field of view, for the view cone on the 2D map.</summary>
        public double CameraFovDegrees => attitude.HorizontalFovDegrees;
        public StudySettings Study { get; }

        /// <summary>True when AR guidance is allowed by both the study condition and camera access.</summary>
        public bool ArAvailable => Study.Condition == StudyCondition.TwoDPlusAr && !CameraDenied;

        /// <summary>The blueprint code of the screen to show now.</summary>
        public string Screen => ScreenCodes.Resolve(State, View, UserFloor, Study.Condition, Panel, CameraDenied);

        /// <summary>Which part of finding the position is open, if any.</summary>
        public LocatePanel Panel =>
            position.FixingDoor != null ? LocatePanel.MarkDoor
            : SettingOnMap && (Relocating || State == SessionState.Locating) ? LocatePanel.SetOnMap
            : Relocating ? LocatePanel.Locate
            : LocatePanel.None;

        /// <summary>
        /// True while the position is being found again during the visit: after "Fix position" or
        /// a floor change. Screen 1 is shown over the session until the position is found.
        /// </summary>
        public bool Relocating { get; private set; }

        /// <summary>True while screen 1 asks "Which floor are you on?".</summary>
        public bool ChoosingFloor { get; private set; }

        /// <summary>
        /// The floors to choose from: the package's, and any floor with doors recorded on this phone
        /// (named "Floor N"), by number.
        /// </summary>
        public IReadOnlyList<FloorInfo> Floors
        {
            get
            {
                var byNumber = new SortedDictionary<int, FloorInfo>();
                if (Venue != null)
                {
                    foreach (FloorInfo floor in Venue.Manifest.Floors) byNumber[floor.Number] = floor;
                }

                foreach (DoorInfo door in position.Doors)
                {
                    if (!byNumber.ContainsKey(door.Floor))
                    {
                        byNumber[door.Floor] = new FloorInfo(door.Floor, "Floor " + door.Floor.ToString(CultureInfo.InvariantCulture));
                    }
                }

                return new List<FloorInfo>(byNumber.Values);
            }
        }

        /// <summary>True when the position must be found again because the user changed floor.</summary>
        public bool RelocatingAfterFloorChange { get; private set; }

        /// <summary>What screen 1 asks the person to do now.</summary>
        public LocateHint LocateHint => guide.Hint;

        /// <summary>Seconds spent finding the position so far.</summary>
        public double LocateSeconds => guide.Seconds;

        /// <summary>True while a world map is being tried automatically.</summary>
        public bool TryingMap => position.TryingMap;

        /// <summary>Screen 1's progress: which saved map is matched now, out of how many (build 24).</summary>
        public LocateProgress LocateProgress => position.Progress;

        /// <summary>
        /// An area's name for screen 1, without the floor ("Floor 1, inside the VR lab" becomes
        /// "Inside the VR lab"); the id when the package does not know it.
        /// </summary>
        public string AreaName(string areaId)
        {
            if (string.IsNullOrEmpty(areaId)) return null;
            string name = Venue?.Area(areaId)?.Name ?? areaId;
            int comma = name.IndexOf(", ", StringComparison.Ordinal);
            if (comma >= 0 && name.StartsWith("Floor", StringComparison.Ordinal)) name = name.Substring(comma + 2);
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
        }

        /// <summary>
        /// 1b · Try again: the floor's maps are tried again from the start (the hinted area first), and
        /// the guide starts over, so the reminder comes back only after another full wait.
        /// </summary>
        public void RetryLocating()
        {
            if ((State != SessionState.Locating && !Relocating) || ChoosingFloor || position.FixingDoor != null || SettingOnMap) return;
            if (HintedArea != null) position.StartLocating(HintedArea);
            else position.StartLocatingOnFloor(UserFloor);
            Log("locate", "try again on floor " + UserFloor.ToString(CultureInfo.InvariantCulture) + (HintedArea == null ? "" : ", " + HintedArea + " first"));
            StartGuide();
            NotifyChanged();
        }

        /// <summary>The doors for a door fix: the user's floor first, nearest to the last known position first.</summary>
        public IReadOnlyList<DoorInfo> Doors => DoorList.Sorted(position.Doors, UserFloor, lastFound);

        /// <summary>The door being marked on screen 1b, or null.</summary>
        public DoorInfo FixingDoor => position.FixingDoor;

        /// <summary>0 while the left corner is next, 1 while the right corner is next.</summary>
        public int CornersMarked => position.CornersMarked;

        /// <summary>The last message for the person marking a door, or null.</summary>
        public string FixMessage => position.FixMessage;

        public IReadOnlyList<VenueSummary> Venues { get; private set; } = Array.Empty<VenueSummary>();
        public string SelectedVenueId { get; private set; }
        public double DownloadProgress { get; private set; }

        /// <summary>V3: checking for an update, downloading one, or opening the package on the phone (build 24).</summary>
        public DownloadStage DownloadStage { get; private set; }

        /// <summary>V3: true when this visit downloads a version; false when the phone already had the newest.</summary>
        public bool Downloading { get; private set; }

        /// <summary>V3's parts list.</summary>
        public IReadOnlyList<DownloadPart> DownloadPartsList =>
            DownloadParts.Of(downloadManifest, DownloadStage, Downloading, DownloadProgress, DownloadProgress >= 1 && DownloadError == null && Venue != null);

        private VenueManifest downloadManifest;

        /// <summary>V1 and V2: the version of this building on the phone, or null.</summary>
        public string InstalledVersion(string venueId) => venueId == null ? null : repository.InstalledVersion(venueId);

        /// <summary>V1 and V2: whether the building is on the phone, and whether the directory has a newer version.</summary>
        public VenueOnPhone OnPhone(VenueSummary venue)
        {
            string installed = InstalledVersion(venue?.Id);
            if (installed == null) return VenueOnPhone.NotOnPhone;
            return PackageVersions.IsNewer(venue.LatestVersion, installed) ? VenueOnPhone.UpdateAvailable : VenueOnPhone.UpToDate;
        }

        /// <summary>Why the download failed (screen V3b), or null.</summary>
        public string DownloadError { get; private set; }

        public VenuePackage Venue { get; private set; }
        public PositionState PositionState => position.State;
        public PlanPose Pose => position.Pose;

        /// <summary>The route-following thresholds in use (build 22: one object instead of scattered constants).</summary>
        public NavigationTuning Tuning { get; }

        /// <summary>A historical fix, never a live position while tracking is lost.</summary>
        public PlanPose? LastKnownPose => lastFound;

        /// <summary>The floor the user is on, as last confirmed.</summary>
        public int UserFloor { get; private set; }

        public string RequestText { get; private set; }
        public bool Searching { get; private set; }

        /// <summary>The latest answer from the search: a question, suggestions or no match.</summary>
        public SearchAnswer Answer { get; private set; }

        /// <summary>
        /// 3's last answer that is "Not sure, show both" (the glossary: "Not sure, show both is always
        /// there"). The screen adds it under the model's answers; choosing it shows every place the
        /// answers lead to, without asking the model again.
        /// </summary>
        public const string NotSureOption = "Not sure, show both";

        /// <summary>
        /// True on 3 after Refine search (4's "Not what you meant?"): the request with the words kept and
        /// a field to add a detail, the glossary's "Back to the question with your words kept".
        /// </summary>
        public bool Refining { get; private set; }

        /// <summary>The question last asked (3), kept so Refine search can show it again; null when none was asked.</summary>
        public SearchAnswer LastQuestion { get; private set; }

        /// <summary>The visitor's last answer or added detail on 3, shown as their second bubble on 3b; null before one.</summary>
        public string LastAnswerText { get; private set; }

        /// <summary>True on 4 after the need chip was removed: every place that could fit, not only the likely need.</summary>
        public bool Widened { get; private set; }

        public Place Destination { get; private set; }

        /// <summary>The planned route, or null when no route meets the options (screen 5b).</summary>
        public Route Route
        {
            get => route;
            private set
            {
                route = value;
                Steps = value == null ? (IReadOnlyList<Manoeuvre>)Array.Empty<Manoeuvre>() : Manoeuvres.Of(value, Venue == null ? null : (Func<int, FloorPlan>)Venue.PlanOf);
            }
        }

        private Route route;
        private DateTime? lostAt;

        /// <summary>
        /// Screen 5's route options (build 26), fastest first (<see cref="RouteAlternatives"/>): with
        /// Avoid stairs on, only step-free ones. Empty when there is no route (5b).
        /// </summary>
        public IReadOnlyList<RouteChoice> Routes { get; private set; } = Array.Empty<RouteChoice>();

        /// <summary>Which of <see cref="Routes"/> is <see cref="Route"/>: the one the user chose, else the fastest.</summary>
        public int SelectedRoute { get; private set; }

        /// <summary>How many options screen 5 offers and how different they must be.</summary>
        public RouteChoiceSettings RouteChoices { get; }

        /// <summary>
        /// 5: The user taps an option, in the list or on the map, and it becomes the route (as in map
        /// apps, the chosen line turns active). It stays chosen when the route is planned again from a
        /// new position: the new option most like it is chosen (<see cref="RouteAlternatives.MostLike"/>).
        /// </summary>
        public void SelectRoute(int index)
        {
            if (State != SessionState.Previewing || index < 0 || index >= Routes.Count || index == SelectedRoute) return;
            SelectedRoute = index;
            Route = Routes[index].Route;
            RouteChoice chosen = Routes[index];
            Log("route", string.Format(CultureInfo.InvariantCulture, "chose option {0} of {1} | {2} | {3:F0} m | stairs {4}, lift {5}",
                index + 1, Routes.Count, chosen.Kind.ToString().ToLowerInvariant(), chosen.Route.LengthMetres, chosen.Route.UsesStairs, chosen.Route.UsesLift));
            NotifyChanged();
        }

        /// <summary>The route's instructions (build 23): turns, doors, floor changes and the arrival, for the card and the text steps.</summary>
        public IReadOnlyList<Manoeuvre> Steps { get; private set; } = Array.Empty<Manoeuvre>();

        /// <summary>The next instruction ahead of the user, and the metres to it along the route; null without a route.</summary>
        public Manoeuvre NextStep(out double metres) => Manoeuvres.Upcoming(Steps, Route, NextNodeIndex, Pose, out metres, Tuning);

        private readonly FacingCheck facing = new FacingCheck();
        private bool facingAwayAfterReroute;

        /// <summary>
        /// B4 (build 24): the user faces away from the way the route leaves them, so the card says
        /// "Turn around" in place of the next step (<see cref="FacingCheck"/>).
        /// </summary>
        public bool FacingAway => facing.IsAway && State == SessionState.Navigating && PositionState == PositionState.Found && !AwaitingFloorChange;

        /// <summary>True while <see cref="FacingAway"/> began with new directions after leaving the route (B4's "You left the route").</summary>
        public bool FacingAwayAfterReroute => FacingAway && facingAwayAfterReroute;

        /// <summary>The latest short message for a toast (B4, E2, F, G, H), or null.</summary>
        public SessionNotice? Notice { get; private set; }

        /// <summary>True while <see cref="Notice"/> is recent enough to show.</summary>
        public bool NoticeShowing => Notice.HasValue && (clock.UtcNow - Notice.Value.At).TotalSeconds < SessionNotice.ShowSeconds;

        private void Announce(NoticeKind kind, string text)
        {
            Notice = new SessionNotice(kind, text, clock.UtcNow);
            Log("notice", kind + ": " + text);
        }

        public bool AvoidStairs { get; private set; }

        /// <summary>Index in <see cref="Route"/> of the next node to reach.</summary>
        public int NextNodeIndex { get; private set; }

        /// <summary>True at the stairs or lift, until the user confirms the new floor (screen E).</summary>
        public bool AwaitingFloorChange { get; private set; }

        /// <summary>The floor the route continues on after a floor link, while <see cref="AwaitingFloorChange"/>.</summary>
        public int NextFloor => AwaitingFloorChange ? Route.Nodes[NextNodeIndex].Floor : UserFloor;

        /// <summary>
        /// Suggestions that name a place in this building's catalogue. Anything else is dropped,
        /// so the search can never send the user to an invented place.
        /// </summary>
        public IReadOnlyList<Suggestion> Suggestions
        {
            get
            {
                var valid = new List<Suggestion>();
                if (Answer == null || Venue == null) return valid;
                foreach (Suggestion suggestion in Answer.Suggestions)
                {
                    if (Venue.FindPlace(suggestion.PlaceId) != null) valid.Add(suggestion);
                }

                return valid;
            }
        }

        // ------------------------------------------------------------------
        // Getting ready: V1, V3, 1
        // ------------------------------------------------------------------

        /// <summary>Call once when the app starts.</summary>
        public async Task StartAsync()
        {
            Log("app", "start");
            if (State == SessionState.GettingData)
            {
                await InstallAndLoadAsync();
            }
            else
            {
                await LoadVenueListAsync();
            }
        }

        /// <summary>V1/V2: download the chosen building and continue.</summary>
        public async Task DownloadAsync(string venueId)
        {
            if (string.IsNullOrEmpty(venueId) || !machine.CanFire(SessionTrigger.Download))
            {
                return;
            }

            SelectedVenueId = venueId;
            Fire(SessionTrigger.Download);
            await InstallAndLoadAsync();
        }

        /// <summary>V3b: Try again.</summary>
        public Task RetryDownloadAsync() =>
            State == SessionState.GettingData ? InstallAndLoadAsync() : Task.CompletedTask;

        /// <summary>
        /// V3b: the version already on this phone when the download or the update check failed before
        /// anything was loaded; null when there is none, or when it was loading that failed.
        /// </summary>
        public string SavedVersion { get; private set; }

        /// <summary>V3b: Use the saved version. Loads what is installed without checking for an update.</summary>
        public Task UseSavedVersionAsync() =>
            State == SessionState.GettingData && SavedVersion != null ? InstallAndLoadAsync(useSaved: true) : Task.CompletedTask;

        /// <summary>V3: Cancel. Whatever was installed before stays installed.</summary>
        public async Task CancelDownloadAsync()
        {
            downloadCancel?.Cancel();
            if (Fire(SessionTrigger.Cancel))
            {
                await LoadVenueListAsync();
            }
        }

        private async Task LoadVenueListAsync()
        {
            try
            {
                Venues = await directory.ListAsync(CancellationToken.None);
            }
            catch (Exception e)
            {
                Venues = Array.Empty<VenueSummary>();
                Log("directory", "failed: " + e.Message);
            }

            NotifyChanged();
        }

        private async Task InstallAndLoadAsync(bool useSaved = false)
        {
            downloadCancel?.Dispose();
            downloadCancel = new CancellationTokenSource();
            CancellationToken cancel = downloadCancel.Token;
            DownloadError = null;
            SavedVersion = null;
            DownloadProgress = 0;
            DownloadStage = useSaved ? DownloadStage.Opening : DownloadStage.Checking;
            Downloading = false;
            downloadManifest = null;
            NotifyChanged();
            bool loading = false;

            try
            {
                if (useSaved)
                {
                    Log("download", "using the saved version " + repository.InstalledVersion(SelectedVenueId));
                }
                else
                {
                    await CheckAndInstallAsync(cancel);
                }

                loading = true;
                DownloadStage = DownloadStage.Opening;
                NotifyChanged();
                await LoadInstalledAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                Log("download", "cancelled");
            }
            catch (Exception e)
            {
                DownloadError = e.Message;
                SavedVersion = loading || SelectedVenueId == null ? null : repository.InstalledVersion(SelectedVenueId);
                Log("download", "failed: " + e.Message + (SavedVersion == null ? "" : "; saved version " + SavedVersion + " offered"));
                NotifyChanged();
            }
        }

        /// <summary>V3: the update check, and the download when the directory has a newer version.</summary>
        private async Task CheckAndInstallAsync(CancellationToken cancel)
        {
            if (Venues.Count == 0)
            {
                Venues = await directory.ListAsync(cancel);
            }

            VenueSummary summary = FindSummary(SelectedVenueId)
                ?? throw new InvalidOperationException("This building is not supported any more.");
            VenueManifest manifest = await directory.GetManifestAsync(summary.Id, summary.LatestVersion, cancel);
            if (!PackageVersions.IsSchemaSupported(manifest.SchemaVersion))
            {
                throw new InvalidOperationException("This building needs a newer version of the app.");
            }

            downloadManifest = manifest;
            string installed = repository.InstalledVersion(summary.Id);
            if (PackageVersions.IsNewer(manifest.PackageVersion, installed))
            {
                Log("download", "start " + summary.Id + " " + manifest.PackageVersion + (installed == null ? "" : " (the phone has " + installed + ")"));
                Downloading = true;
                DownloadStage = DownloadStage.Downloading;
                NotifyChanged();
                await repository.InstallAsync(manifest, new DirectProgress(OnDownloadProgress), cancel);
            }
            else
            {
                Log("download", "up to date: " + summary.Id + " " + installed + " is on the phone");
            }
        }

        /// <summary>V3: loads the installed package, checks it and opens the building.</summary>
        private async Task LoadInstalledAsync(CancellationToken cancel)
        {
            VenuePackage package = await repository.LoadAsync(SelectedVenueId, cancel);
            IReadOnlyList<string> problems = VenueValidator.Validate(package);
            if (problems.Count > 0)
            {
                foreach (string problem in problems) Log("venue", "invalid: " + problem);
                throw new InvalidOperationException("The building data has errors. Please try again later.");
            }

            Venue = CorridorCentring.Apply(package, Tuning, out CentringResult centred);
            if (centred.Moved > 0)
            {
                Log("venue", string.Format(CultureInfo.InvariantCulture,
                    "centred {0} of {1} junctions in their corridors, the largest move {2:F2} m", centred.Moved, centred.Junctions, centred.LargestMetres));
            }

            DownloadProgress = 1;
            Log("download", "ready " + package.Id + " " + package.PackageVersion);
            Fire(SessionTrigger.DataReady);
        }

        private void OnDownloadProgress(double value)
        {
            DownloadProgress = value;
            NotifyChanged();
        }

        private VenueSummary FindSummary(string venueId)
        {
            foreach (VenueSummary summary in Venues)
            {
                if (summary.Id == venueId) return summary;
            }

            return null;
        }

        /// <summary>
        /// Screen 1 begins with "Which floor are you on?" (decision record 11): the floor's world map is
        /// then the one to try. A building with one floor skips the question.
        /// </summary>
        private void StartLocating()
        {
            AreaInfo start = Venue.Area(Venue.StartAreaId);
            UserFloor = start?.Floor ?? UserFloor;
            View.ShowFloor(UserFloor);
            RebaseFloorChange();
            guide.Stop();
            IReadOnlyList<FloorInfo> floors = Floors;
            if (floors.Count == 1)
            {
                ChooseFloor(floors[0].Number);
                return;
            }

            ChoosingFloor = true;
            Log("locate", "which floor?");
        }

        private void StartGuide()
        {
            guide.Start(clock.UtcNow, withMap: position.TryingMap);
            lastLocateSecond = 0;
            Log("locate", position.TryingMap ? "trying the world map" : "no world map to try; doors only");
        }

        private void OnPositionStateChanged(PositionState state)
        {
            Log("position", state.ToString());
            if (state != PositionState.Found && !lostAt.HasValue) lostAt = clock.UtcNow;
            if (state == PositionState.Found)
            {
                Located();
            }

            if (state == PositionState.Found && State == SessionState.Locating)
            {
                Fire(SessionTrigger.PositionFound);
            }
            else
            {
                NotifyChanged();
            }
        }

        /// <summary>The position was found or fixed: close screen 1 and take the floor from the position.</summary>
        private void Located()
        {
            PlanPose pose = position.Pose;
            lastFound = pose;
            if (State == SessionState.Locating || Relocating)
            {
                Log("locate", string.Format(CultureInfo.InvariantCulture, "found after {0:F1} s on floor {1}", guide.Seconds, pose.Floor));
            }

            guide.Stop();
            SettingOnMap = false;
            setOnMapDirect = false;
            bool afterFloorChange = RelocatingAfterFloorChange;
            bool wasLost = Relocating || (lostAt.HasValue && (clock.UtcNow - lostAt.Value).TotalSeconds >= SessionNotice.LostSeconds);
            lostAt = null;
            Relocating = false;
            RelocatingAfterFloorChange = false;
            ChoosingFloor = false;
            if (pose.Floor != UserFloor && !AwaitingFloorChange)
            {
                UserFloor = pose.Floor;
                View.ShowFloor(UserFloor);
                RebaseFloorChange();
            }

            if (State == SessionState.Navigating && (afterFloorChange || wasLost))
            {
                // E2 and F: the floor change, or the end of a real loss (not a flicker), gets a toast.
                Announce(afterFloorChange ? NoticeKind.FloorReached : NoticeKind.PositionFound,
                    afterFloorChange ? "You're on floor " + pose.Floor.ToString(CultureInfo.InvariantCulture) : "Position found");
            }

            // The route starts where the user was just found (build 20: a fix in the preview left the
            // route starting where the old position was).
            if (Destination != null && (State == SessionState.Previewing || replanWhenFound))
            {
                Replan(replanWhenFound ? "found on another floor" : "new fix");
            }
            else if (State == SessionState.Navigating && !AwaitingFloorChange && Route != null)
            {
                // A fix is deliberate, so it reroutes at once when it puts the user off the route; on a
                // new floor too, when the user was found away from the lift or stairs (build 21 test).
                offRoute.Reset();
                if (IsOffRoute(pose)) Replan(afterFloorChange ? "found away from the route on the new floor" : "new fix away from the route");
                else AdvanceAlongRoute(pose);
            }

            replanWhenFound = false;
        }

        // ------------------------------------------------------------------
        // Finding the position: 1 and 1b (decision record 11)
        // ------------------------------------------------------------------

        /// <summary>1: "Which floor are you on?" The floor's world map is tried from now on.</summary>
        public void ChooseFloor(int floor)
        {
            if (State != SessionState.Locating && !Relocating) return;
            ChoosingFloor = false;
            HintedArea = null;
            UserFloor = floor;
            View.ShowFloor(floor);
            RebaseFloorChange();
            Log("locate", "floor " + floor.ToString(CultureInfo.InvariantCulture) + " chosen");
            position.StartLocatingOnFloor(floor);
            StartGuide();
            NotifyChanged();
        }

        /// <summary>The areas with world maps on the user's floor, for "Where on this floor?" on screen 1 (decision record 13).</summary>
        public IReadOnlyList<AreaInfo> AreasOnFloor
        {
            get
            {
                var list = new List<AreaInfo>();
                if (Venue == null) return list;
                foreach (AreaInfo area in Venue.Manifest.Areas)
                {
                    if (area.Floor == UserFloor) list.Add(area);
                }

                return list;
            }
        }

        /// <summary>The area the person said they are in, or null.</summary>
        public string HintedArea { get; private set; }

        /// <summary>
        /// 1: a tap on "Where on this floor?" (optional). That area's map is tried first and longest;
        /// the others follow, as without a tap (decision record 13, amended 4 Nov).
        /// </summary>
        public void HintArea(string areaId)
        {
            if ((State != SessionState.Locating && !Relocating) || ChoosingFloor || position.FixingDoor != null) return;
            HintedArea = areaId;
            Log("locate", "area hint " + areaId);
            position.StartLocating(areaId);
            StartGuide();
            NotifyChanged();
        }

        /// <summary>1: "Change" next to the floor: back to the floor question; stops trying the map.</summary>
        public void ChangeFloor()
        {
            if ((State != SessionState.Locating && !Relocating) || position.FixingDoor != null) return;
            position.Stop();
            guide.Stop();
            ChoosingFloor = true;
            Log("locate", "change floor");
            NotifyChanged();
        }

        /// <summary>1: "Tell the app where I am". Opens the rooms and doors; the map keeps trying meanwhile.</summary>
        public void ShowDoors()
        {
            if ((Panel != LocatePanel.Locate && State != SessionState.Locating) || ChoosingFloor) return;
            if (guide.Hint != LocateHint.UseDoor)
            {
                guide.ShowDoors();
                Log("locate", "door list opened by the user");
            }

            NotifyChanged();
        }

        /// <summary>1: "Keep trying the map": closes the rooms and doors again, while a map is being tried.</summary>
        public void HideDoors()
        {
            if (guide.Hint != LocateHint.UseDoor || !guide.MapToTry) return;
            guide.HideDoors();
            Log("locate", "back to the map");
            NotifyChanged();
        }

        /// <summary>1: A door was chosen; screen 1b asks for its two corners.</summary>
        public void ChooseDoor(string doorKey)
        {
            if (Panel != LocatePanel.Locate && State != SessionState.Locating) return;
            DoorInfo door = DoorList.Find(position.Doors, doorKey);
            if (door == null) return;
            Log("locate", "door chosen " + door.Key + " (" + door.DisplayName + ")");
            position.BeginDoorFix(door);
            NotifyChanged();
        }

        /// <summary>1b: Mark the next corner where the crosshair points.</summary>
        public void MarkDoorCorner()
        {
            if (position.FixingDoor == null) return;
            string door = position.FixingDoor.Key;
            int before = position.CornersMarked;
            bool done = position.MarkDoorCorner();
            if (!done)
            {
                Log("locate", door + (position.CornersMarked > before ? " left corner marked" : " corner not taken: " + position.FixMessage));
            }
            else if (Relocating)
            {
                // A fix while the position was already found raises no state change; close screen 1 here.
                Located();
            }

            NotifyChanged();
        }

        /// <summary>1b: Back to the door list.</summary>
        public void CancelDoorFix()
        {
            if (position.FixingDoor == null) return;
            Log("locate", "door fix cancelled");
            position.CancelDoorFix();
            NotifyChanged();
        }

        private void OnCameraChanged()
        {
            Log("locate", CameraDenied ? "camera access off" : "camera access on");
            if (CameraDenied)
            {
                position.Stop();
                guide.Stop();
                View.SetMap(MapKind.TwoD);
            }
            else if ((State == SessionState.Locating || Relocating) && !ChoosingFloor && Venue != null)
            {
                position.StartLocatingOnFloor(UserFloor);
                StartGuide();
            }

            NotifyChanged();
        }

        /// <summary>
        /// "Fix position", from any screen in the building: opens screen 1 with the door list. The AR
        /// session keeps running; no world map is applied, as that would interrupt tracking.
        /// </summary>
        public void FixPosition()
        {
            if (State == SessionState.ChoosingBuilding || State == SessionState.GettingData || State == SessionState.Locating) return;
            Relocating = true;
            ChoosingFloor = false;
            setOnMapDirect = false;
            guide.Start(clock.UtcNow, withMap: false);
            lastLocateSecond = 0;
            Log("locate", "fix position opened");
            NotifyChanged();
        }

        /// <summary>True while screen 1c is open: the user puts themselves on the map.</summary>
        public bool SettingOnMap { get; private set; }
        private bool setOnMapDirect;

        /// <summary>0b: the camera may not be used, so the world map and door fixes cannot work.</summary>
        public bool CameraDenied => position.CameraDenied;

        /// <summary>1, 1b ("Room not recognised"), 0b and F3: "Set my position on the map" opens 1c.</summary>
        public void OpenSetOnMap()
        {
            if (State == SessionState.ChoosingBuilding || State == SessionState.GettingData) return;
            if (position.FixingDoor != null) position.CancelDoorFix();
            if (State != SessionState.Locating && !Relocating)
            {
                Relocating = true;
                ChoosingFloor = false;
                setOnMapDirect = true;
            }
            else
            {
                setOnMapDirect = false;
            }

            SettingOnMap = true;
            Log("locate", "set on the map opened");
            NotifyChanged();
        }

        /// <summary>1c: Back, to screen 1, or straight back to the route when opened from F3.</summary>
        public void CancelSetOnMap()
        {
            if (!SettingOnMap) return;
            SettingOnMap = false;
            if (setOnMapDirect)
            {
                setOnMapDirect = false;
                Relocating = false;
                ChoosingFloor = false;
                guide.Stop();
            }

            Log("locate", "set on the map cancelled");
            NotifyChanged();
        }

        /// <summary>
        /// 1c: "I'm here": the point tapped on the floor shown, facing the way the arrow points. False,
        /// with <see cref="FixMessage"/>, when the position source cannot take it now.
        /// </summary>
        public bool SetPositionOnMap(PlanPose pose)
        {
            if (!SettingOnMap) return false;
            bool wasFound = PositionState == PositionState.Found;
            if (!position.SetPosition(pose))
            {
                Log("locate", "position not set on the map: " + position.FixMessage);
                NotifyChanged();
                return false;
            }

            SettingOnMap = false;
            setOnMapDirect = false;
            Log("locate", "position set on the map: " + pose);
            if (wasFound && Relocating) Located(); // already found: no state change closes screen 1
            Announce(NoticeKind.PositionSet, CameraDenied ? "Position set on the map" : "Position set · move the phone slowly at first");
            NotifyChanged();
            return true;
        }

        /// <summary>1, while relocating: back to where the user was, keeping the current position.</summary>
        public void CloseLocate()
        {
            if (!Relocating) return;
            if (position.FixingDoor != null) position.CancelDoorFix();
            Relocating = false;
            RelocatingAfterFloorChange = false;
            ChoosingFloor = false;
            SettingOnMap = false;
            setOnMapDirect = false;
            guide.Stop();
            Log("locate", "closed without a new fix");
            NotifyChanged();
        }

        // ------------------------------------------------------------------
        // Finding a destination: 2, 3, 4, 5
        // ------------------------------------------------------------------

        /// <summary>2: Change building.</summary>
        /// <summary>
        /// 2's Change, and the building chip on 1 (build 26): back to V1. Not while Fix position runs
        /// during a route (<see cref="Relocating"/>), where the chip only names the building.
        /// </summary>
        public async Task ChangeBuildingAsync()
        {
            if (State == SessionState.Locating && Relocating) return;
            if (State == SessionState.Locating) SettingOnMap = false;
            if (Fire(SessionTrigger.ChangeBuilding))
            {
                Relocating = false;
                ChoosingFloor = false;
                guide.Stop();
                position.Stop();
                await LoadVenueListAsync();
            }
        }

        /// <summary>2: Search with a described need. The search may ask one question (3) or answer (4).</summary>
        public async Task AskAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || !machine.CanFire(SessionTrigger.DescribeNeed))
            {
                return;
            }

            RequestText = text.Trim();
            Answer = null;
            LastQuestion = null;
            LastAnswerText = null;
            Refining = false;
            Widened = false;
            BrowsedCatalogue = false;
            placesMapDirect = false;
            returnToPlacesMap = false;
            Fire(SessionTrigger.DescribeNeed);
            await RunSearchAsync(null);
        }

        /// <summary>
        /// 3: one answer to the clarifying question, a detail typed into "Or add details", or a detail
        /// added after Refine search. "Not sure, show both" shows every place the answers lead to.
        /// </summary>
        public async Task AnswerQuestionAsync(string option)
        {
            if (State != SessionState.Clarifying || Searching || string.IsNullOrWhiteSpace(option)) return;
            bool asked = Answer != null && Answer.Kind == SearchAnswerKind.Question;
            if (!asked && !Refining) return;
            option = option.Trim();

            if (asked && option == NotSureOption && Answer.OptionPlaces.Count > 0)
            {
                Log("answer", "not sure: show all " + Answer.OptionPlaces.Count + " answers' places");
                SearchAnswer all = ModelReply.AllOptions(Answer, new CatalogueFacts(Venue));
                Refining = false;
                Answer = all;
                LogResult(all, 0);
                Fire(SessionTrigger.ResultsReady);
                return;
            }

            Log("answer", (asked && System.Linq.Enumerable.Contains(Answer.Options, option) ? "option: " : "details: ") + option);
            Refining = false;
            LastAnswerText = option;
            await RunSearchAsync(option);
        }

        /// <summary>3b: Cancel, back to the request.</summary>
        public void CancelSearch()
        {
            Refining = false;
            if (Fire(SessionTrigger.Cancel)) Log("search", "cancelled on 3b or 3");
        }

        /// <summary>
        /// 4: Refine search, back to 3 with the words kept (the glossary: "to rephrase or add detail").
        /// The question asked before shows again; otherwise a field for a detail.
        /// </summary>
        public Task RefineAsync()
        {
            if (BrowsedCatalogue)
            {
                EditSearch();
                return Task.CompletedTask;
            }

            if (Fire(SessionTrigger.Refine))
            {
                Refining = LastQuestion == null;
                Answer = LastQuestion;
                Log("search", "refine" + (LastQuestion == null ? ": add a detail" : ": the question again"));
                NotifyChanged();
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// 4: the need chip removed (the glossary: "Remove it to widen the search"). Searches again for
        /// every place that could fit the words, keeps the places already shown, and asks nothing.
        /// </summary>
        public async Task RemoveNeedAsync()
        {
            if (State != SessionState.ChoosingPlace || Answer == null || Answer.Need == null || BrowsedCatalogue || Searching) return;
            IReadOnlyList<Suggestion> before = Suggestions;
            Log("search", "need removed: " + Answer.Need);
            int thisSearch = ++searchNumber;
            Searching = true;
            NotifyChanged();
            SearchAnswer wider;
            DateTime started = clock.UtcNow;
            try
            {
                wider = await search.SearchAsync(new SearchRequest(Venue.Id, Venue.PackageVersion, RequestText, null, AvoidStairs, widen: true), CancellationToken.None);
            }
            catch (Exception e)
            {
                Log("search", "widen failed: " + e.Message);
                wider = SearchAnswer.Found(Array.Empty<Suggestion>());
            }

            if (thisSearch != searchNumber) return;
            Searching = false;
            if (State != SessionState.ChoosingPlace)
            {
                NotifyChanged();
                return;
            }

            var merged = new List<Suggestion>(before);
            foreach (Suggestion s in wider.Suggestions)
            {
                bool known = false;
                foreach (Suggestion m in merged) known |= m.PlaceId == s.PlaceId;
                if (!known) merged.Add(s);
            }

            Widened = true;
            Answer = wider.ViaKeywords ? SearchAnswer.Found(merged).FromKeywords(wider.FallbackReason) : SearchAnswer.Found(merged);
            LogResult(Answer, (clock.UtcNow - started).TotalMilliseconds);
            NotifyChanged();
        }

        /// <summary>4b or 5: Edit search.</summary>
        public void EditSearch() => Fire(SessionTrigger.EditSearch);

        private async Task RunSearchAsync(string answer)
        {
            int thisSearch = ++searchNumber;
            Searching = true;
            Widened = false;
            NotifyChanged();

            var request = new SearchRequest(Venue.Id, Venue.PackageVersion, RequestText, answer, AvoidStairs);
            Log("search", RequestText + (answer == null ? "" : " | " + answer) + (AvoidStairs ? " | avoid stairs" : ""));
            DateTime started = clock.UtcNow;

            SearchAnswer result;
            try
            {
                result = await search.SearchAsync(request, CancellationToken.None);
            }
            catch (Exception e)
            {
                // The real search falls back to keyword search itself; this is the last line of defence.
                Log("search", "failed: " + e.Message);
                result = SearchAnswer.NoMatch("Search is not available right now. Please try again.");
            }

            if (thisSearch != searchNumber)
            {
                return; // a newer search has started; this answer is out of date
            }

            Searching = false;
            if (State != SessionState.Clarifying)
            {
                Log("result", "dropped: the user left while waiting");
                NotifyChanged();
                return;
            }

            // A question is asked once; an answer to it never brings another (the glossary: "at most one question").
            if (result.Kind == SearchAnswerKind.Question && answer != null)
            {
                result = ModelReply.AllOptions(result, new CatalogueFacts(Venue));
            }

            Answer = result;
            LogResult(result, (clock.UtcNow - started).TotalMilliseconds);
            if (result.Kind == SearchAnswerKind.Question)
            {
                LastQuestion = result;
                NotifyChanged(); // stay in Clarifying and show the question
            }
            else
            {
                Fire(SessionTrigger.ResultsReady);
            }
        }

        /// <summary>
        /// One line per search result for RQ2 (how people read the suggestions and the question):
        /// the kind, the need as understood, the question and its answers, the places in order, and
        /// whether keyword search answered instead, with the time it took.
        /// </summary>
        private void LogResult(SearchAnswer result, double milliseconds)
        {
            var line = new System.Text.StringBuilder(result.Kind.ToString());
            line.Append(" | ").Append(((int)milliseconds).ToString(CultureInfo.InvariantCulture)).Append(" ms");
            if (result.Need != null) line.Append(" | need ").Append(result.Need);
            if (result.Kind == SearchAnswerKind.Question)
            {
                line.Append(" | ").Append(result.Text).Append(" [");
                for (int i = 0; i < result.Options.Count; i++)
                {
                    if (i > 0) line.Append("; ");
                    line.Append(result.Options[i]);
                    if (i < result.OptionPlaces.Count) line.Append(" -> ").Append(string.Join(",", result.OptionPlaces[i]));
                }

                line.Append(']');
            }

            if (result.Suggestions.Count > 0)
            {
                line.Append(" | places");
                foreach (Suggestion s in result.Suggestions) line.Append(' ').Append(s.PlaceId);
            }

            if (result.Kind == SearchAnswerKind.NoMatch && result.TryInstead.Count > 0) line.Append(" | try ").Append(string.Join("; ", result.TryInstead));
            if (result.ViaKeywords) line.Append(" | keyword search (").Append(result.FallbackReason).Append(')');
            Log("result", line.ToString());
        }

        /// <summary>4: A suggestion was chosen. Plans the route and shows the preview.</summary>
        public void PickPlace(string placeId)
        {
            Place place = Venue?.FindPlace(placeId);
            if (place == null || !machine.CanFire(SessionTrigger.PickPlace))
            {
                return;
            }

            // RQ2: which suggestion was chosen, by its rank, and whether from the list or the map.
            int rank = 0;
            IReadOnlyList<Suggestion> shown = Suggestions;
            for (int i = 0; i < shown.Count; i++) if (shown[i].PlaceId == place.Id) rank = i + 1;
            string from = PlacesOnMap ? "map" : "list";
            Destination = place;
            returnToPlacesMap = PlacesOnMap;
            PlacesOnMap = false;
            PlanRoute(keepChoice: false);
            View.ShowFloor(UserFloor);
            Log("place", place.Id + (rank > 0 ? " | suggestion " + rank.ToString(CultureInfo.InvariantCulture) + " of " + shown.Count.ToString(CultureInfo.InvariantCulture) : "") + " | from the " + from
                + (BrowsedCatalogue ? " | browsing" : "") + (Answer?.ViaKeywords == true ? " | keyword search" : ""));
            Fire(SessionTrigger.PickPlace);
        }

        /// <summary>2b: a catalogue name selected while typing skips the question step.</summary>
        public void PickNamedPlace(string placeId)
        {
            Place place = Venue?.FindPlace(placeId);
            if (place == null || !machine.CanFire(SessionTrigger.PickNamedPlace)) return;
            Destination = place;
            Answer = null;
            BrowsedCatalogue = false;
            placesMapDirect = false;
            returnToPlacesMap = false;
            PlanRoute(keepChoice: false);
            View.ShowFloor(UserFloor);
            Log("place", place.Id);
            Fire(SessionTrigger.PickNamedPlace);
        }

        /// <summary>True when the current suggestions came from browsing the catalogue rather than a described search.</summary>
        public bool BrowsedCatalogue { get; private set; }

        /// <summary>True while the places are shown on the map: 4d (from the suggestions) or 6 (Choose on map).</summary>
        public bool PlacesOnMap { get; private set; }
        private bool placesMapDirect;
        private bool returnToPlacesMap;

        /// <summary>4: Show on map (4d).</summary>
        public void ShowPlacesOnMap()
        {
            if (State != SessionState.ChoosingPlace) return;
            placesMapDirect = false;
            PlacesOnMap = true;
            Log("place", "suggestions on the map");
            NotifyChanged();
        }

        /// <summary>2 and 4b: Choose on map (6): every place in the building, on the map.</summary>
        public void ChoosePlaceOnMap()
        {
            bool direct = State == SessionState.Asking || (State == SessionState.ChoosingPlace && Suggestions.Count == 0);
            BrowsePlaces();
            if (State != SessionState.ChoosingPlace) return;
            placesMapDirect = direct;
            PlacesOnMap = true;
            Log("place", "choose on the map");
            NotifyChanged();
        }

        /// <summary>4d and 6: back to the list (4d) or back to search (6).</summary>
        public void HidePlacesOnMap()
        {
            if (!PlacesOnMap) return;
            PlacesOnMap = false;
            if (placesMapDirect)
            {
                placesMapDirect = false;
                Fire(SessionTrigger.EditSearch);
                return;
            }

            NotifyChanged();
        }

        /// <summary>Where a place is drawn on the map: its approach node, or null when it has none.</summary>
        public GraphNode PlaceNode(Place place)
        {
            string id = Venue?.ApproachNodeOf(place);
            return id == null ? null : Venue.Graph.Node(id);
        }

        /// <summary>
        /// H · Report a problem: kept in the session log on this phone, with the place and the position
        /// it was sent from, for the study team to read with the rest of the log. No server receives it.
        /// </summary>
        public void Report(string category, string text, string placeId = null)
        {
            string where = PositionState == PositionState.Found ? Pose.ToString() : "position unknown";
            Log("report", string.Format(CultureInfo.InvariantCulture, "{0} | place {1} | screen {2} | {3} | {4}",
                category ?? "other", placeId ?? "-", Screen, where, (text ?? "").Replace('\n', ' ').Trim()));
            Announce(NoticeKind.ReportSaved, "Report saved");
            NotifyChanged();
        }

        /// <summary>Local common-place chips use only routable entries in this building's catalogue.</summary>
        public void BrowsePlaces(string term = null)
        {
            if (Venue == null || (!machine.CanFire(SessionTrigger.BrowsePlaces) && State != SessionState.ChoosingPlace)) return;
            term = term?.Trim();
            RequestText = string.IsNullOrWhiteSpace(term) ? "Places in this building" : term.Trim();
            var matches = new List<Suggestion>();
            foreach (Place place in Venue.Places)
            {
                if (Venue.ApproachNodeOf(place) == null) continue;
                bool match = string.IsNullOrWhiteSpace(term)
                    || place.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0
                    || (place.Type?.IndexOf(term, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
                foreach (string keyword in place.Keywords)
                    match |= keyword.IndexOf(term ?? "", StringComparison.OrdinalIgnoreCase) >= 0;
                if (match) matches.Add(new Suggestion(place.Id, place.Description ?? place.Hint ?? "Recorded in this building"));
            }
            Answer = matches.Count > 0 ? SearchAnswer.Found(matches) : SearchAnswer.NoMatch("No recorded place matches. Try another name or describe what you need.");
            BrowsedCatalogue = true;
            placesMapDirect = false;
            returnToPlacesMap = false;
            if (State == SessionState.ChoosingPlace) NotifyChanged();
            else Fire(SessionTrigger.BrowsePlaces);
        }

        public IReadOnlyList<Place> NamedPlaces(string text)
        {
            var matches = new List<Place>();
            if (Venue == null || string.IsNullOrWhiteSpace(text)) return matches;
            foreach (Place place in Venue.Places)
                if (place.Name.IndexOf(text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 && Venue.ApproachNodeOf(place) != null) matches.Add(place);
            matches.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            if (matches.Count > 5) matches.RemoveRange(5, matches.Count - 5);
            return matches;
        }

        /// <summary>5: The Avoid stairs switch. Replans at once.</summary>
        public void SetAvoidStairs(bool avoid)
        {
            AvoidStairs = avoid;
            Log("option", "avoid stairs " + (avoid ? "on" : "off"));
            if (State == SessionState.Previewing)
            {
                PlanRoute(keepChoice: false); // a new set of options: the fastest of them is chosen
            }

            NotifyChanged();
        }

        /// <summary>
        /// The 2D/3D switch on screens B and 5 (blueprint D): the miniature shows the same route
        /// over the floors, stacked. "Back to route" (or 2D) closes it. Only while previewing or
        /// navigating; any other state closes it by itself.
        /// </summary>
        /// <summary>B, C: Orientation. Switches between north-up and heading-up.</summary>
        public void ToggleMapOrientation()
        {
            MapOrientation = MapOrientation == MapOrientation.NorthUp ? MapOrientation.HeadingUp : MapOrientation.NorthUp;
            Log("map", MapOrientation == MapOrientation.NorthUp ? "north-up" : "heading-up");
            NotifyChanged();
        }

        public void ShowMiniature(bool show)
        {
            MapKind kind = show ? MapKind.ThreeD : MapKind.TwoD;
            if (View.Map == kind) return;
            if (show && State != SessionState.Previewing && State != SessionState.Navigating) return;
            View.SetMap(kind);
            if (!show) View.SetPose(tilt.Pose);
            Log("view", show ? "3D" : "2D");
            NotifyChanged();
        }

        /// <summary>B2/C: browsing changes only the displayed floor, never the confirmed user floor.</summary>
        public void ShowMapFloor(int floor)
        {
            if (Venue == null || (State != SessionState.Previewing && State != SessionState.Navigating)) return;
            bool exists = false;
            foreach (FloorInfo info in Venue.Manifest.Floors) exists |= info.Number == floor;
            if (!exists) return;
            View.ShowFloor(floor);
            View.SetMap(MapKind.TwoD);
            Log("map", "view floor " + floor.ToString(CultureInfo.InvariantCulture));
            NotifyChanged();
        }

        /// <summary>A: the map button and minimap explicitly select 2D, including when the view is locked.</summary>
        public void Show2DMap()
        {
            if (State != SessionState.Navigating && State != SessionState.Previewing) return;
            View.SetMap(MapKind.TwoD);
            View.SelectPose(PhonePose.Lowered);
            View.ShowFloor(UserFloor);
            Log("view", "map selected by hand");
            NotifyChanged();
        }

        public void ToggleViewHold()
        {
            if (State != SessionState.Navigating) return;
            View.SetHold(!View.HoldView);
            if (!View.HoldView) View.SetPose(tilt.Pose);
            Log("view", View.HoldView ? "held" : "automatic");
            Announce(NoticeKind.ViewHold, View.HoldView ? "View held" : "View released");
            NotifyChanged();
        }

        /// <summary>Keep a sheet or map gesture on screen while the phone moves.</summary>
        public void SetViewInteraction(bool interacting)
        {
            if (View.Interacting == interacting) return;
            View.SetInteracting(interacting);
            if (!interacting) View.SetPose(tilt.Pose);
            NotifyChanged();
        }

        /// <summary>
        /// Plans the route from where the user stands: of the nodes nearest the user that they can see
        /// on the plan (no wall between), picks the one that makes the whole way shortest, counting the
        /// steps to reach it. So the route neither begins in the room behind a wall nor first walks back
        /// to a node behind the user (build 20). Falls back to the nearest visible node, then the nearest node.
        /// </summary>
        private Route FindBestRoute(string to) => FindBestRoute(to, new RouteOptions(AvoidStairs), null);

        /// <param name="extraCost">Each edge's extra cost, for the penalty method (build 26); null for none.</param>
        private Route FindBestRoute(string to, RouteOptions options, Func<GraphEdge, double> extraCost)
        {
            if (to == null) return null;
            FloorPlan plan = Venue.PlanOf(UserFloor);
            var nodes = new List<GraphNode>();
            foreach (GraphNode node in Venue.Graph.Nodes)
            {
                if (node.Floor == UserFloor) nodes.Add(node);
            }

            nodes.Sort((a, b) => Pose.DistanceTo(a.Floor, a.X, a.Z).CompareTo(Pose.DistanceTo(b.Floor, b.X, b.Z)));
            Route bestRoute = null;
            GraphNode firstVisible = null;
            double bestCost = double.MaxValue;
            for (int i = 0; i < nodes.Count && i < 8; i++)
            {
                GraphNode node = nodes[i];
                double reach = Pose.DistanceTo(node.Floor, node.X, node.Z);
                if (reach >= bestCost) break; // farther than the best whole way: no later node can win
                if (plan != null && !LineOfSight.Clear(plan, Pose.X, Pose.Z, node.X, node.Z)) continue;
                if (firstVisible == null) firstVisible = node;
                Route way = RoutePlanner.FindRoute(Venue.Graph, node.Id, to, options, extraCost);
                if (way == null) continue;
                double cost = reach + Cost(way, extraCost);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestRoute = way;
                }
            }

            if (bestRoute != null) return bestRoute;
            GraphNode fallback = firstVisible ?? Venue.Graph.NearestNode(UserFloor, Pose.X, Pose.Z);
            return fallback == null ? null : RoutePlanner.FindRoute(Venue.Graph, fallback.Id, to, options, extraCost);
        }

        /// <summary>
        /// Metres the user would walk to a place now, by the route the preview would plan (screen 4's
        /// "3 min"); null while the position is not found or no route exists. Not cached: screen 4 asks
        /// once per answer.
        /// </summary>
        public double? WalkingMetresTo(Place place)
        {
            if (Venue == null || place == null || PositionState != PositionState.Found) return null;
            Route way = FindBestRoute(Venue.ApproachNodeOf(place));
            if (way == null) return null;
            GraphNode first = way.Nodes[0];
            return Pose.DistanceTo(first.Floor, first.X, first.Z) + way.LengthMetres;
        }

        /// <summary>
        /// What the planner minimises (<see cref="RouteAlternatives.Cost"/>), plus the penalties when the
        /// penalty method is choosing (so the start node is chosen under the same costs as the route).
        /// </summary>
        private double Cost(Route route, Func<GraphEdge, double> extraCost)
        {
            double cost = RouteAlternatives.Cost(route);
            if (extraCost == null) return cost;
            for (int i = 0; i + 1 < route.Nodes.Count; i++)
                foreach ((GraphEdge edge, string other) in Venue.Graph.EdgesFrom(route.Nodes[i].Id))
                    if (other == route.Nodes[i + 1].Id) { cost += extraCost(edge); break; }
            return cost;
        }

        /// <summary>5: Back. Returns to the suggestions (or map) if there are any, otherwise to the request.</summary>
        public void BackFromPreview()
        {
            bool restoreMap = returnToPlacesMap && Suggestions.Count > 0;
            returnToPlacesMap = false;
            if (Fire(Suggestions.Count > 0 ? SessionTrigger.BackToPlaces : SessionTrigger.EditSearch) && restoreMap)
            {
                PlacesOnMap = true;
                NotifyChanged();
            }
        }

        /// <summary>
        /// 5b: "Show step-free places". Lists places of the same type (if any) or in the building that
        /// have a step-free route from the user's position, and returns to screen 4.
        /// </summary>
        public void ShowStepFreePlaces()
        {
            if (Venue == null || State != SessionState.Previewing) return;
            AvoidStairs = true;
            string wantedType = Destination?.Type;
            var sameType = new List<Suggestion>();
            var anyStepFree = new List<Suggestion>();
            foreach (Place place in Venue.Places)
            {
                string approach = Venue.ApproachNodeOf(place);
                if (approach == null || FindBestRoute(approach) == null) continue;
                var suggestion = new Suggestion(place.Id, place.Description ?? place.Hint ?? "Step-free route available");
                anyStepFree.Add(suggestion);
                if (!string.IsNullOrWhiteSpace(wantedType) && string.Equals(place.Type, wantedType, StringComparison.OrdinalIgnoreCase))
                {
                    sameType.Add(suggestion);
                }
            }

            List<Suggestion> chosen = sameType.Count > 0 ? sameType : anyStepFree;
            RequestText = sameType.Count > 0 && !string.IsNullOrWhiteSpace(wantedType)
                ? "Step-free " + wantedType.ToLowerInvariant() + "s"
                : "Step-free places";
            Answer = chosen.Count > 0
                ? SearchAnswer.Found(chosen)
                : SearchAnswer.NoMatch("No recorded place in this building has a step-free route from here.");
            BrowsedCatalogue = true;
            PlacesOnMap = false;
            placesMapDirect = false;
            returnToPlacesMap = false;
            Log("option", "show step-free places (" + chosen.Count.ToString(CultureInfo.InvariantCulture) + ")");
            Fire(SessionTrigger.BackToPlaces);
        }

        /// <summary>
        /// Plans the route options from where the user stands (build 26: <see cref="RouteAlternatives"/>)
        /// and shows the chosen one. With <paramref name="keepChoice"/>, the option most like the one chosen
        /// before is chosen again; otherwise the fastest.
        /// </summary>
        private void PlanRoute(bool keepChoice = true)
        {
            string to = Venue.ApproachNodeOf(Destination);
            Route before = keepChoice && SelectedRoute < Routes.Count ? Routes[SelectedRoute].Planned : null;
            IReadOnlyList<RouteChoice> found = to == null
                ? Array.Empty<RouteChoice>()
                : RouteAlternatives.Find(Venue.Graph, new RouteOptions(AvoidStairs), (options, extra) => FromUser(FindBestRoute(to, options, extra)), RouteChoices);
            var shown = new List<RouteChoice>(found.Count);
            foreach (RouteChoice choice in found)
                shown.Add(choice.Showing(RouteSmoothing.Straighten(choice.Route, Venue.PlanOf, Tuning))); // build 23: no kinks at junctions out of line
            Routes = shown;
            SelectedRoute = before == null ? 0 : RouteAlternatives.MostLike(shown, before);
            Route = shown.Count == 0 ? null : shown[SelectedRoute].Route;
            plannedFrom = Pose;
            int planned = shown.Count == 0 ? 0 : shown[SelectedRoute].Planned.Nodes.Count;
            Log("route", Route == null
                ? "none"
                : string.Format(CultureInfo.InvariantCulture, "{0} nodes ({1} before straightening), {2:F0} m, stairs {3}, lift {4}",
                    Route.Nodes.Count, planned, Route.LengthMetres, Route.UsesStairs, Route.UsesLift));
            if (shown.Count > 1) Log("route", "options: " + DescribeOptions());
        }

        /// <summary>RQ log: each option as "kind m stairs|lift|level", the chosen one marked with *.</summary>
        private string DescribeOptions()
        {
            var parts = new List<string>(Routes.Count);
            for (int i = 0; i < Routes.Count; i++)
            {
                Route r = Routes[i].Route;
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}{1} {2:F0} m {3}", i == SelectedRoute ? "*" : "",
                    Routes[i].Kind.ToString().ToLowerInvariant(), r.LengthMetres, r.UsesStairs ? "stairs" : r.UsesLift ? "lift" : "level"));
            }

            return string.Join("; ", parts);
        }

        private Route FromUser(Route planned) =>
            PositionState == PositionState.Found ? Route.FromUser(planned, Pose, Tuning.LeadInMinMetres) : planned;

        /// <summary>Plans the route again from where the user is; while navigating, the progress starts over on it.</summary>
        private void Replan(string why)
        {
            Log("route", "planned again: " + why);
            offRoute.Reset();
            PlanRoute();
            if (State != SessionState.Navigating) return;
            AwaitingFloorChange = false;
            NextNodeIndex = Route == null ? 0 : Route.Nodes.Count > 1 ? 1 : 0;
            if (Route != null) AdvanceAlongRoute(Pose);
        }

        // ------------------------------------------------------------------
        // Navigating and arriving: B, A, E, G
        // ------------------------------------------------------------------

        /// <summary>5: Start. Needs a route; without one the preview shows 5b instead.</summary>
        public void StartRoute()
        {
            if (Route == null || !machine.CanFire(SessionTrigger.Start))
            {
                return;
            }

            // From where the user stands now, not where they stood when the preview opened.
            if (PositionState == PositionState.Found) PlanRoute();
            if (Route == null)
            {
                NotifyChanged();
                return;
            }

            NextNodeIndex = Route.Nodes.Count > 1 ? 1 : 0;
            AwaitingFloorChange = false;
            offRoute.Reset();
            View.ShowFloor(UserFloor);
            View.SetMap(MapKind.TwoD);
            Log("route", "start " + Destination.Id);
            Fire(SessionTrigger.Start);
            AdvanceAlongRoute(Pose); // already standing at the destination counts as arriving
        }

        /// <summary>E: "I'm on floor N". Then the position is found again on that floor (screen 1).</summary>
        public void ConfirmFloor(int floor) => ConfirmFloor(floor, "confirmed");

        private void ConfirmFloor(int floor, string how)
        {
            if (State != SessionState.Navigating || !AwaitingFloorChange || floor != NextFloor)
            {
                return;
            }

            AwaitingFloorChange = false;
            UserFloor = floor;
            View.ShowFloor(floor);
            RebaseFloorChange();
            Log("floor", how + " " + floor.ToString(CultureInfo.InvariantCulture));

            // Each floor is located on its own: its world map is tried, or the user marks a door
            // there, such as the lift's (decision record 11).
            position.StartLocatingOnFloor(floor);
            Relocating = true;
            ChoosingFloor = false;
            RelocatingAfterFloorChange = true;
            StartGuide();
            NotifyChanged();
        }

        /// <summary>B3: End route, after the user confirmed it.</summary>
        public void EndRoute()
        {
            if (Fire(SessionTrigger.EndRoute))
            {
                Log("route", "ended by user");
                ClearRoute();
            }
        }

        /// <summary>G: Found it.</summary>
        public void FoundIt()
        {
            string name = Destination?.Name;
            if (Fire(SessionTrigger.FoundIt))
            {
                if (name != null) Announce(NoticeKind.FoundIt, "Route finished"); // G: Found it, toast
                ClearRoute();
            }
        }

        /// <summary>B4: with new directions, "Turn around" shows at once if the way now lies behind the user.</summary>
        private void AfterReroute()
        {
            facingAwayAfterReroute = true;
            UpdateFacing(Pose, true);
        }

        private void UpdateFacing(PlanPose pose, bool atOnce)
        {
            if (State != SessionState.Navigating || Route == null || AwaitingFloorChange || PositionState != PositionState.Found)
            {
                facing.Reset();
                facingAwayAfterReroute = false;
                return;
            }

            if (facing.Update(FacingCheck.DegreesOff(Route, NextNodeIndex, pose, Venue?.PlanOf(pose.Floor), Tuning), clock.UtcNow, atOnce))
                Log("route", facing.IsAway ? "facing away from the route" : "facing the route again");
            if (!facing.IsAway) facingAwayAfterReroute = false;
        }

        private void ClearRoute()
        {
            facing.Reset();
            facingAwayAfterReroute = false;
            Route = null;
            Routes = Array.Empty<RouteChoice>();
            SelectedRoute = 0;
            Destination = null;
            Answer = null;
            RequestText = null;
            AwaitingFloorChange = false;
            plannedFrom = null;
            offRoute.Reset();
            NotifyChanged();
        }

        private void OnPoseChanged(PlanPose pose)
        {
            if (PositionState == PositionState.Found) lastFound = pose;
            LogPoseThrottled(pose);
            if (State == SessionState.Navigating)
            {
                AdvanceAlongRoute(pose);
                WatchOffRoute(pose);
                UpdateFacing(pose, false);
            }
            else if (State == SessionState.Previewing && Destination != null && PositionState == PositionState.Found && plannedFrom.HasValue
                && plannedFrom.Value.DistanceTo(pose.Floor, pose.X, pose.Z) > Tuning.ReplanMetres)
            {
                Replan("moved while previewing");
            }

            // Build 28: a change that only moved the pose. The screens may draw these at a lower rate
            // than ARKit reports them (ScreenHost), which keeps the phone cool while walking.
            LastChangeFromPose = true;
            try
            {
                Changed?.Invoke();
            }
            finally
            {
                LastChangeFromPose = false;
            }
        }

        /// <summary>
        /// True while <see cref="Changed"/> is raised for a new pose (build 28), so the screens can draw
        /// pose-only changes at a steady rate. Anything else the pose triggers (arriving, a floor change, a
        /// new route) raises its own change too, or shows at the next drawing.
        /// </summary>
        public bool LastChangeFromPose { get; private set; }

        /// <summary>
        /// Moves the progress forward through every route node the user has reached or walked past.
        /// At a floor link it stops and waits for the new floor (screen E); at the last node it arrives.
        /// </summary>
        private void AdvanceAlongRoute(PlanPose pose)
        {
            if (State != SessionState.Navigating || AwaitingFloorChange || PositionState != PositionState.Found)
            {
                return;
            }

            // Nodes behind the user's place on the route count as passed, so a corner cut more than the
            // arrival radius away does not stall the progress (the snap never crosses a floor link).
            RouteSnap snap = RouteProgress.Snap(Route, NextNodeIndex, pose, Tuning);
            if (snap.OnRoute && snap.OffRouteMetres <= Tuning.OnRouteMetres)
            {
                while (NextNodeIndex < snap.NextIndex && NextNodeIndex < Route.Nodes.Count - 1)
                {
                    if (PassNode()) return;
                }
            }

            while (NextNodeIndex < Route.Nodes.Count)
            {
                GraphNode next = Route.Nodes[NextNodeIndex];
                double radius = IsFloorLink(NextNodeIndex) ? Tuning.FloorLinkRadiusMetres : Tuning.ArrivalRadiusMetres;
                if (pose.DistanceTo(next.Floor, next.X, next.Z) > radius)
                {
                    return;
                }

                if (NextNodeIndex == Route.Nodes.Count - 1)
                {
                    Log("route", "arrived at " + Destination.Id);
                    Fire(SessionTrigger.Arrive);
                    return;
                }

                if (PassNode()) return;
            }
        }

        /// <summary>
        /// True when the user is off the route on their floor: no leg ahead there, farther than
        /// <see cref="NavigationTuning.RerouteMetres"/> from it, or a wall in between (RouteProgress.IsOff).
        /// </summary>
        private bool IsOffRoute(PlanPose pose)
        {
            RouteSnap snap = RouteProgress.Snap(Route, NextNodeIndex, pose, Tuning);
            return RouteProgress.IsOff(Venue?.PlanOf(pose.Floor), pose, snap, Tuning);
        }

        /// <summary>
        /// Build 22: off the route for <see cref="NavigationTuning.RerouteSeconds"/> without a break plans
        /// the route again from where the user is, so the 2D map, the camera view and the step all follow
        /// (build 21 test: the route stayed where it was). Checked on every pose; the attitude's frame
        /// clock (<see cref="OnPitchChanged"/>) ends the wait while the user stands still.
        /// </summary>
        private void WatchOffRoute(PlanPose pose)
        {
            if (State != SessionState.Navigating || AwaitingFloorChange || Route == null || PositionState != PositionState.Found
                || Relocating || pose.Floor != UserFloor)
            {
                offRoute.Reset();
                return;
            }

            if (offRoute.Update(IsOffRoute(pose), clock.UtcNow, Tuning.RerouteSeconds))
            {
                Replan(string.Format(CultureInfo.InvariantCulture, "off the route for {0:F0} s", Tuning.RerouteSeconds));
                Announce(NoticeKind.Rerouted, "Route updated"); // B4
                AfterReroute();
            }
        }

        /// <summary>True when the route leaves the node's floor right after it (stairs or a lift).</summary>
        private bool IsFloorLink(int index) =>
            index + 1 < Route.Nodes.Count && Route.Nodes[index + 1].Floor != Route.Nodes[index].Floor;

        /// <summary>
        /// Moves past the next node. After a floor link the progress goes on to where the ride or the
        /// stairs end (a lift from floor 1 to 3 passes floor 2's node), and waits there for the user to
        /// arrive (screen E). True when it now waits.
        /// </summary>
        private bool PassNode()
        {
            GraphNode passed = Route.Nodes[NextNodeIndex];
            NextNodeIndex++;
            if (Route.Nodes[NextNodeIndex].Floor == passed.Floor) return false;
            while (NextNodeIndex + 1 < Route.Nodes.Count && IsFloorLink(NextNodeIndex)) NextNodeIndex++;
            AwaitingFloorChange = true;
            Log("floor", "at " + passed.Kind.ToString().ToLowerInvariant() + " to floor "
                + Route.Nodes[NextNodeIndex].Floor.ToString(CultureInfo.InvariantCulture));
            return true;
        }

        // ------------------------------------------------------------------
        // Floor changes noticed by the barometer (build 21)
        // ------------------------------------------------------------------

        /// <summary>The floor is known now: the barometer counts floor changes from here.</summary>
        private void RebaseFloorChange()
        {
            floorChange.Rebase();
            floorChangeBase = UserFloor;
        }

        private void OnAltitudeChanged(double metres, double seconds)
        {
            int? moved = floorChange.Update(metres, seconds);
            if (!moved.HasValue || Venue == null) return;
            int floor = floorChangeBase + moved.Value;
            Log("floor", string.Format(CultureInfo.InvariantCulture, "barometer settled {0:+0;-0;0} floor(s) from floor {1}", moved.Value, floorChangeBase));
            if (floor == UserFloor || !FloorExists(floor)) return;

            if (State == SessionState.Navigating && Route != null)
            {
                if (AwaitingFloorChange)
                {
                    // At the lift or stairs: arriving on the floor the route goes on from confirms it;
                    // a stop on a floor in between (a lift halting at 2 on the way to 3) does not.
                    if (floor == NextFloor) ConfirmFloor(floor, "barometer: on floor");
                    return;
                }

                // Not at a floor link yet (tracking lost on the way, or a corner cut): if the route
                // changes to that floor further on, jump to it. A stop on a floor passed along that
                // link (e.g. a lift halting at 2 on the way to 3) is ignored, just like when awaiting.
                for (int i = Math.Max(0, NextNodeIndex - 1); i + 1 < Route.Nodes.Count; i++)
                {
                    if (!IsFloorLink(i)) continue;
                    int end = i + 1;
                    while (end + 1 < Route.Nodes.Count && IsFloorLink(end)) end++;
                    if (Route.Nodes[end].Floor == floor)
                    {
                        NextNodeIndex = end;
                        AwaitingFloorChange = true;
                        ConfirmFloor(floor, "barometer: on floor (ahead of the route)");
                        return;
                    }

                    for (int pass = i + 1; pass < end; pass++)
                    {
                        if (Route.Nodes[pass].Floor == floor) return;
                    }

                    break; // the route's next floor change goes elsewhere
                }
            }

            // Anywhere else in the building: show that floor and find the position there; a route is
            // planned again once the position is found.
            if (State == SessionState.ChoosingBuilding || State == SessionState.GettingData || State == SessionState.Locating) return;
            SwitchFloor(floor);
        }

        private bool FloorExists(int floor)
        {
            foreach (FloorInfo info in Floors)
            {
                if (info.Number == floor) return true;
            }

            return false;
        }

        /// <summary>The user is on another floor than the app thought: show it and find the position there.</summary>
        private void SwitchFloor(int floor)
        {
            AwaitingFloorChange = false;
            UserFloor = floor;
            View.ShowFloor(floor);
            RebaseFloorChange();
            Log("floor", "barometer: now on floor " + floor.ToString(CultureInfo.InvariantCulture));
            replanWhenFound = Destination != null && (State == SessionState.Previewing || State == SessionState.Navigating);
            position.StartLocatingOnFloor(floor);
            Relocating = true;
            ChoosingFloor = false;
            RelocatingAfterFloorChange = false;
            StartGuide();
            NotifyChanged();
        }

        // ------------------------------------------------------------------
        // View mode
        // ------------------------------------------------------------------

        /// <summary>The attitude reports every frame, so this is also the clock for screen 1's hints.</summary>
        private void OnPitchChanged(double pitchDegrees)
        {
            DateTime now = clock.UtcNow;
            tilt.Update(pitchDegrees, now);
            if (State == SessionState.Navigating && offRoute.IsOff && !AwaitingFloorChange && !Relocating
                && PositionState == PositionState.Found && offRoute.Elapsed(now, Tuning.RerouteSeconds))
            {
                Replan(string.Format(CultureInfo.InvariantCulture, "off the route for {0:F0} s", Tuning.RerouteSeconds));
                Announce(NoticeKind.Rerouted, "Route updated"); // B4
                AfterReroute();
                NotifyChanged();
            }

            if (State != SessionState.Locating && !Relocating) return;

            bool hintChanged = guide.Update(now, tilt.Pose == PhonePose.Raised);
            if (hintChanged) Log("locate", "hint " + guide.Hint);
            int second = (int)guide.Seconds;
            if (hintChanged || second != lastLocateSecond)
            {
                lastLocateSecond = second;
                NotifyChanged(); // screen 1 shows the seconds
            }
        }

        private void OnTiltPoseChanged(PhonePose pose)
        {
            if (View.SetPose(pose))
            {
                Log("view", pose.ToString());
                NotifyChanged();
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Lets a driver outside the core, such as the developer panel, add a line to the
        /// session log, so the log shows which events were forced by hand.
        /// </summary>
        public void LogExternal(string eventName, string detail) => Log(eventName, detail);

        private bool Fire(SessionTrigger trigger)
        {
            bool fired = machine.TryFire(trigger);
            if (!fired)
            {
                Log("ignored", trigger + " in " + State);
            }
            else if (State != SessionState.ChoosingPlace)
            {
                PlacesOnMap = false;
                if (State != SessionState.Previewing)
                {
                    placesMapDirect = false;
                    returnToPlacesMap = false;
                }
            }

            return fired;
        }

        private void OnStateChanged(SessionState from, SessionState to)
        {
            View.SetInteracting(false);
            if (to == SessionState.Asking || to == SessionState.ChoosingBuilding)
            {
                BrowsedCatalogue = false;
                View.SetMap(MapKind.TwoD);
                View.SetHold(false);
                View.SetPose(tilt.Pose);
                if (to == SessionState.ChoosingBuilding) lastFound = null;
            }
            Log("state", from + " -> " + to);
            if (View.Map == MapKind.ThreeD && to != SessionState.Previewing && to != SessionState.Navigating)
            {
                View.SetMap(MapKind.TwoD); // the miniature belongs to a route; it never outlives it
            }

            if (to == SessionState.Locating)
            {
                StartLocating();
            }

            NotifyChanged();
        }

        private void LogPoseThrottled(PlanPose pose)
        {
            DateTime now = clock.UtcNow;
            if ((now - lastPoseLogUtc).TotalSeconds < PoseLogIntervalSeconds)
            {
                return;
            }

            lastPoseLogUtc = now;
            Log("pose", pose.ToString());
        }

        private void Log(string eventName, string detail) =>
            log.Append(new LogRecord(clock.UtcNow, Study.ParticipantCode, Study.Condition.ToString(), eventName, detail));

        private void NotifyChanged() => Changed?.Invoke();

        /// <summary>
        /// Reports progress straight to the callback. The framework's Progress&lt;T&gt; would post
        /// to a captured context instead, which makes tests run out of order.
        /// </summary>
        private sealed class DirectProgress : IProgress<double>
        {
            private readonly Action<double> report;

            public DirectProgress(Action<double> report) => this.report = report;

            public void Report(double value) => report(value);
        }
    }
}
