using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Adapters;
using IndoorNavigation.Adapters.Placeholders;
using IndoorNavigation.App;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using IndoorNavigation.UI;
using IndoorNavigation.UI.Developer;
using IndoorNavigation.UI.Screens;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using SessionState = IndoorNavigation.Core.Session.SessionState;

namespace IndoorNavigation.Tests.UI
{
    /// <summary>Exercise real UXML/presenter bindings and capture the visitor flow at phone sizes.</summary>
    public sealed class BlueprintUiTests
    {
        private const string Ui = "Assets/IndoorNavigation/Runtime/UI/";
        private const string Output = "Library/BlueprintReview";
        private readonly ScreenGallery gallery = new ScreenGallery(Output);
        private LayoutStallProbe probe;

        [TearDown]
        public void StopProbe()
        {
            probe?.Dispose();
            probe = null;
        }

        private sealed class Log : ISessionLog { public void Append(LogRecord record) { } }
        private sealed class Clock : IClock
        {
            public DateTime UtcNow { get; set; } = new DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc);
        }
        private sealed class Attitude : IDeviceAttitude
        {
            public event Action<double> PitchChanged;
            public void Report(double degrees) => PitchChanged?.Invoke(degrees);
        }

        // Hold the loading state until the screenshot has rendered, even on a slow editor.
        private sealed class SearchFixture : IPlaceSearch
        {
            private readonly PlaceholderPlaceSearch search;
            public SearchFixture(Func<VenuePackage> venue) => search = new PlaceholderPlaceSearch(venue);
            public TaskCompletionSource<bool> PauseNext { get; set; }
            public SearchAnswerKind? NextAnswer { set => search.NextAnswer = value; }

            public async Task<SearchAnswer> SearchAsync(SearchRequest request, CancellationToken cancel)
            {
                var pause = PauseNext;
                PauseNext = null;
                if (pause != null) await pause.Task;
                return await search.SearchAsync(request, cancel);
            }
        }

        private sealed class RepositoryFixture : IVenueRepository
        {
            public RepositoryFixture(string folder) => Repository = new PlaceholderVenueRepository(folder);
            public TaskCompletionSource<bool> PauseFirstInstall { get; } = new TaskCompletionSource<bool>();
            public PlaceholderVenueRepository Repository { get; }
            private bool firstInstall = true;

            public string InstalledVersion(string venueId) => Repository.InstalledVersion(venueId);
            public Task<VenuePackage> LoadAsync(string venueId, CancellationToken cancel) => Repository.LoadAsync(venueId, cancel);

            public async Task InstallAsync(VenueManifest manifest, IProgress<double> progress, CancellationToken cancel)
            {
                if (firstInstall)
                {
                    firstInstall = false;
                    progress.Report(0.35);
                    await PauseFirstInstall.Task;
                    throw new IOException("The connection dropped. Nothing on your phone was changed.");
                }

                await Repository.InstallAsync(manifest, progress, cancel);
            }
        }

        [UnityTest]
        public IEnumerator VisitorFlow_BindsControlsAndFitsPhoneScreens()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            gallery.Begin();
            probe = new LayoutStallProbe(Diagnostics);
            var sizes = new List<Vector2Int> { new Vector2Int(390, 844), new Vector2Int(375, 667) };
            if (File.Exists(Path.Combine(Application.streamingAssetsPath, "IKDC", "manifest.json"))) sizes.Add(new Vector2Int(402, 874));
            foreach (Vector2Int size in sizes)
            {
                var settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(Ui + "AppPanelSettings.asset"));
                var target = new RenderTexture(size.x, size.y, 24);
                target.Create();
                settings.targetTexture = target;
                settings.scaleMode = PanelScaleMode.ConstantPixelSize;
                settings.clearColor = true;
                settings.colorClearValue = new Color(0.82f, 0.84f, 0.86f);
                var go = new GameObject("Blueprint UI validation");
                go.AddComponent<Camera>();
                var document = go.AddComponent<UIDocument>();
                document.panelSettings = settings;
                document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Ui + "AppShell.uxml");
                VisualElement root = document.rootVisualElement;
                bool realPlan = size.x == 402;
                string folder = Path.Combine(Application.streamingAssetsPath, realPlan ? "IKDC" : "SamplePackage");
                var door = realPlan
                    ? new DoorInfo("d1", "inside-vrlab", 1, "VR lab", 39.956, 60.812, 39.932, 63.1, leadsToRoom: true)
                    : new DoorInfo("d1", "area-1", 1, "VR lab", 11.45, 14, 12.35, 14, leadsToRoom: true);
                var position = new PlaceholderPositionSource(realPlan ? new PlanPose(1, 42.94, 61.96, 0) : new PlanPose(1, 11.9, 15, 0), new[] { door });
                var attitude = new Attitude();
                var clock = new Clock();
                // The search reads the loaded package, as in the app (CompositionRoot), so IKDC's own places
                // are found; the sample package keeps the canned answers.
                AppSession session = null;
                var search = new SearchFixture(() => session?.Venue);
                var repository = new RepositoryFixture(folder);
                session = new AppSession(new PlaceholderVenueDirectory(folder), repository, position,
                    search, attitude, new Log(), clock, new StudySettings());
                var host = new ScreenHost(session);
                VisualElement Screen(string code) => root.Q("screen-" + code);
                host.Add("V1", new BuildingSearchPresenter(Screen("V1"), session));
                host.Add("V3", new DownloadingPresenter(Screen("V3"), session));
                host.Add("1", new LocatePresenter(Screen("1"), session));
                host.Add("1b", new MarkDoorPresenter(Screen("1b"), session));
                host.Add("1c", new SetOnMapPresenter(Screen("1c"), session));
                host.AttachToast(root.Q("app"));
                host.Add("2", new AskPresenter(Screen("2"), session));
                host.Add("3", new ClarifyPresenter(Screen("3"), session));
                host.Add("4", new SuggestionsPresenter(Screen("4"), session));
                host.Add("5", new PreviewPresenter(Screen("5"), session));
                var map = new NavigateMapPresenter(Screen("B"), session);
                host.Add("B", map);
                host.Add("C", map);
                host.Add("A", new NavigateArPresenter(Screen("A"), session));
                var miniatureObject = new GameObject("Blueprint miniature validation");
                var miniature = miniatureObject.AddComponent<MiniatureRenderer>();
                miniature.Init(null);
                host.Add("D", new MiniaturePresenter(Screen("D"), session, miniature));
                host.Add("G", new ArrivedPresenter(Screen("G"), session));
                foreach (string name in new[] { "developer-panel", "map-library", "map-recorder", "developer-hotspot" })
                    ScreenPresenter.SetVisible(root.Q(name), false);
                var loading = session.StartAsync();
                while (!loading.IsCompleted) yield return null;
                loading.GetAwaiter().GetResult();
                host.Refresh();
                var developerActions = new DeveloperActions(session, repository.Repository, position, null, null);
                var developerPanel = new DeveloperPanelPresenter(root.Q("developer-panel"), root.Q("developer-hotspot"), session, developerActions);
                yield return Capture(root, target, size, "buildings");
                var buildingQuery = Screen("V1").Q<TextField>("query");
                buildingQuery.value = "Unmapped building";
                yield return Capture(root, target, size, "buildings-no-match");
                buildingQuery.value = "";
                Click(Screen("V1").Q<ScrollView>("venue-list").Q<Button>());
                yield return Capture(root, target, size, "building-details");
                loading = session.DownloadAsync(session.Venues[0].Id);
                while (session.DownloadProgress < 0.35 && !loading.IsCompleted) yield return null;
                try
                {
                    Assert.AreEqual(DownloadStage.Downloading, session.DownloadStage);
                    yield return Capture(root, target, size, "download-progress");
                }
                finally
                {
                    repository.PauseFirstInstall.TrySetResult(true);
                }
                while (!loading.IsCompleted) yield return null;
                loading.GetAwaiter().GetResult();
                Assert.IsNotNull(session.DownloadError);
                yield return Capture(root, target, size, "download-failed");
                loading = session.RetryDownloadAsync();
                while (!loading.IsCompleted) yield return null;
                loading.GetAwaiter().GetResult();
                VisualElement locate = Screen("1");
                Assert.IsTrue(session.ChoosingFloor);
                yield return Capture(root, target, size, "locate-floor");
                position.CameraDenied = true;
                yield return Capture(root, target, size, "camera-access-off");
                position.CameraDenied = false;
                Assert.IsFalse(Visible(locate.Q("more")), "Nothing to fold while the floor is asked.");
                Click(locate.Q<Button>("set-on-map"));
                Assert.AreEqual("1c", session.Screen);
                session.CancelSetOnMap();
                session.ChooseFloor(1);

                // 1 · the blueprint's sheet; the other ways fold under one row, open or closed as left (build 24).
                bool wasOpen = Visible(locate.Q("more-body"));
                if (wasOpen) Click(locate.Q<Button>("more"));
                UiMotion.Complete(locate.Q("more-body")); // build 29: the fold animates; end it for the check
                Assert.IsTrue(Visible(locate.Q("progress")), "The bar shows while the maps are tried.");
                Assert.IsFalse(Visible(locate.Q("more-body")));
                yield return Capture(root, target, size, "locate");
                Click(locate.Q<Button>("more"));
                UiMotion.Complete(locate.Q("more-body"));
                Assert.IsTrue(Visible(locate.Q("more-body")));
                yield return Capture(root, target, size, "locate-more");
                Click(locate.Q<Button>("show-doors"));
                yield return Capture(root, target, size, "locate-doors");
                session.ChooseDoor(door.Key);
                Assert.AreEqual("1b", session.Screen);
                yield return Capture(root, target, size, "mark-door");
                session.CancelDoorFix();
                session.RetryLocating();
                session.ShowDoors();
                if (Visible(locate.Q<Button>("hide-doors")))
                {
                    Assert.AreEqual(
                        locate.Q<Button>("set-on-map").worldBound.height,
                        locate.Q<Button>("hide-doors").worldBound.height,
                        1f,
                        "Footer action buttons on Screen 1 must share one unified height.");
                    Click(locate.Q<Button>("hide-doors"));
                }
                else
                {
                    session.HideDoors();
                }
                Click(locate.Q<Button>("more"));
                UiMotion.Complete(locate.Q("more-body"));
                Assert.IsFalse(Visible(locate.Q("more-body")));

                // 1b · not recognised after the reminder time: a warning card and Try again.
                for (int i = 0; i < 30; i++)
                {
                    clock.UtcNow = clock.UtcNow.AddSeconds(0.5);
                    attitude.Report(80);
                }
                Assert.AreEqual(LocateHint.TakingLong, session.LocateHint);
                Assert.IsTrue(Visible(locate.Q("warning-card")));
                yield return Capture(root, target, size, "not-recognised");
                Click(locate.Q<Button>("retry"));
                Assert.AreEqual(LocateHint.RaisePhone, session.LocateHint);
                Assert.IsFalse(Visible(locate.Q("warning-card")));
                if (wasOpen) Click(locate.Q<Button>("more"));

                session.ChangeFloor();
                session.OpenSetOnMap();
                Assert.AreEqual("1c", session.Screen);
                yield return Capture(root, target, size, "set-on-map");
                session.CancelSetOnMap();
                session.ChooseFloor(1);
                position.SetFound();
                yield return Capture(root, target, size, "ask");
                Screen("2").Q<TextField>("request").value = "Where can I get lunch?";
                Assert.IsFalse(Visible(Screen("2").Q("typing")), "No named place matches a natural-language question.");
                Assert.IsTrue(Visible(Screen("2").Q("smart-search")), "Smart search card handles natural-language needs.");
                Assert.IsFalse(Visible(Screen("2").Q("ask-footer")), "Footer hides while typing so Search is not duplicated.");
                Screen("2").Q<TextField>("request").value = realPlan ? "Toilet" : "printer";
                Assert.Greater(Screen("2").Q("typed-places").childCount, 0);
                Assert.IsTrue(Visible(Screen("2").Q("smart-search")), "Smart search stays available below named places.");
                yield return Capture(root, target, size, "typing");

                // Build 30: copy and paste through the field's edit menu (the Editor's clipboard stands in for iOS's).
                TextField requestField = Screen("2").Q<TextField>("request");
                string typed = requestField.value;
                requestField.textSelection.cursorIndex = requestField.textSelection.selectIndex = typed.Length; // nothing selected: Copy takes it all
                host.EditMenu.Open(requestField);
                Assert.AreSame(requestField, host.EditMenu.Owner, "The menu opens on the field.");
                VisualElement editMenu = host.EditMenu.Element;
                Assert.IsNotNull(editMenu.panel, "Build 32: the menu is in the panel's top layer.");
                Assert.AreSame(editMenu.parent.Children().Last(), editMenu, "It is drawn over everything, screen 2's list included.");
                yield return Capture(root, target, size, "edit-menu");
                Click(editMenu.Query<Button>(className: TextEditMenu.ItemClass).Where(b => b.text.StartsWith("Copy", StringComparison.Ordinal)).First());
                Assert.AreEqual(typed, GUIUtility.systemCopyBuffer, "Copy puts the text on the clipboard.");
                Assert.IsNull(host.EditMenu.Owner, "Choosing an action closes the menu.");
                requestField.value = "";
                host.EditMenu.Open(requestField);
                Click(editMenu.Query<Button>(className: TextEditMenu.ItemClass).Where(b => b.text == "Paste").First());
                Assert.AreEqual(typed, requestField.value, "Paste puts the clipboard's text in the field.");
                // Build 32: selecting text in the focused field opens the menu by itself, as on iOS.
                requestField.textSelection.SelectAll();
                float waitUntil = Time.realtimeSinceStartup + 1f;
                while (host.EditMenu.Owner == null && Time.realtimeSinceStartup < waitUntil) yield return null;
                Assert.AreSame(requestField, host.EditMenu.Owner, "A selection in the focused field opens the edit menu.");
                Assert.IsTrue(editMenu.Query<Button>(className: TextEditMenu.ItemClass).Where(b => b.text == "Copy" && b.style.display != DisplayStyle.None).ToList().Count == 1,
                    "With text selected the menu offers Copy.");
                host.EditMenu.Close();
                search.NextAnswer = SearchAnswerKind.NoMatch;
                var asking = session.AskAsync("Where can I get lunch?");
                while (!asking.IsCompleted) yield return null;
                asking.GetAwaiter().GetResult();
                yield return Capture(root, target, size, "no-search-results");
                session.EditSearch();
                search.NextAnswer = SearchAnswerKind.Question;
                var pauseSearch = new TaskCompletionSource<bool>();
                search.PauseNext = pauseSearch;
                asking = session.AskAsync(realPlan ? "I want some device to run my VR app" : "I need a charger to power my phone");
                try
                {
                    Assert.IsTrue(session.Searching);
                    yield return Capture(root, target, size, "finding-matches");
                }
                finally
                {
                    pauseSearch.TrySetResult(true);
                }
                while (!asking.IsCompleted) yield return null;
                asking.GetAwaiter().GetResult();
                Assert.AreEqual(SearchAnswerKind.Question, session.Answer.Kind);
                yield return Capture(root, target, size, "clarifying-question");
                session.CancelSearch();
                asking = session.AskAsync(realPlan ? "toilet" : "printer");
                while (!asking.IsCompleted) yield return null;
                asking.GetAwaiter().GetResult();
                Assert.AreEqual(SessionState.ChoosingPlace, session.State, "The search finds places, so 4d is always rendered.");
                Assert.Greater(session.Suggestions.Count, 0);
                yield return Capture(root, target, size, "suggestions-list");

                // 4d (build 24): numbered pins and cards; a tap on a card chooses it, a second opens 5.
                session.ShowPlacesOnMap();
                yield return null;
                ScrollView strip = Screen("4").Q<ScrollView>("place-strip");
                Assert.IsTrue(Visible(strip));
                Assert.Greater(strip.contentContainer.childCount, 0, "A card per suggested place on the map.");
                Assert.AreEqual(1, ChosenCards(strip).Count, "One place is chosen at the start, its card teal.");
                yield return Capture(root, target, size, "suggestions-map");
                if (strip.contentContainer.childCount > 1)
                {
                    int other = ChosenCards(strip)[0] == 0 ? 1 : 0;
                    Click((Button)strip.contentContainer[other]);
                    CollectionAssert.AreEqual(new[] { other }, ChosenCards(strip), "A tap on another card chooses it instead.");
                    Assert.AreEqual("4", session.Screen, "The first tap only chooses; the route preview needs a second.");
                }

                session.HidePlacesOnMap();
                session.EditSearch();
                Assert.AreEqual("2", session.Screen);
                session.ChoosePlaceOnMap();
                Assert.AreEqual("4", session.Screen);
                Assert.IsTrue(session.PlacesOnMap);
                yield return Capture(root, target, size, "choose-on-map");
                session.HidePlacesOnMap();
                session.EditSearch();
                Assert.AreEqual("2", session.Screen);
                if (!realPlan)
                {
                    session.PickNamedPlace("colour-printer");
                    session.SetAvoidStairs(true);
                    Assert.IsNull(session.Route, "The studio's entrance has a step.");
                    yield return Capture(root, target, size, "no-step-free-route");
                    session.SetAvoidStairs(false);
                    session.BackFromPreview();
                }
                session.PickNamedPlace(realPlan ? "toilet-1" : "cable-drawer");
                yield return Capture(root, target, size, "preview");
                Click(Screen("5").Q<Button>("show-3d"));
                Assert.AreEqual("D", session.Screen);
                yield return Capture(root, target, size, "miniature");
                var switch2D = Screen("D").Q<Button>("show-2d");
                using (var pointer = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0 }))
                {
                    pointer.target = switch2D;
                    switch2D.SendEvent(pointer);
                }
                Assert.IsFalse(Screen("D").Q("viewport").HasPointerCapture(PointerId.mousePointerId), "View buttons must not begin an orbit.");
                Click(switch2D);
                Assert.AreEqual("5", session.Screen);
                Click(Screen("5").Q<Button>("steps"));
                yield return Capture(root, target, size, "steps");
                CloseDialog(Screen("5"));
                const string tipKey = "IndoorNavigation.RouteTipSeen";
                bool hadTip = PlayerPrefs.HasKey(tipKey);
                int previousTip = PlayerPrefs.GetInt(tipKey);
                try
                {
                    PlayerPrefs.DeleteKey(tipKey);
                    Click(Screen("5").Q<Button>("start"));
                    Assert.IsTrue(Visible(Screen("5").Q("first-tip")));
                    yield return Capture(root, target, size, "first-route-tip");
                    Click(Screen("5").Q<Button>("got-it"));
                }
                finally
                {
                    if (hadTip) PlayerPrefs.SetInt(tipKey, previousTip);
                    else PlayerPrefs.DeleteKey(tipKey);
                    PlayerPrefs.Save();
                }
                yield return Capture(root, target, size, "map");
                Click(Screen("B").Q<Button>("details"));
                yield return Capture(root, target, size, "destination-details");
                CloseDialog(Screen("B"));
                Click(Screen("B").Q<Button>("floors"));
                yield return Capture(root, target, size, "floor-picker");
                CloseDialog(Screen("B"));
                session.ShowMapFloor(2);
                Assert.AreEqual("C", session.Screen);
                Assert.AreEqual(1, session.UserFloor);
                Assert.AreEqual(DisplayStyle.Flex, Screen("B").resolvedStyle.display);
                yield return Capture(root, target, size, "other-floor");
                Click(Screen("B").Q<Button>("my-floor"));
                Assert.AreEqual("B", session.Screen);
                position.SetLost();
                yield return Capture(root, target, size, "lost-map");
                Click(Screen("B").Q<Button>("show-tips"));
                yield return Capture(root, target, size, "recovery");
                CloseDialog(Screen("B"));
                attitude.Report(80);
                clock.UtcNow = clock.UtcNow.AddSeconds(0.6);
                attitude.Report(80);
                Assert.AreEqual("A", session.Screen);
                yield return Capture(root, target, size, "lost-ar");
                position.SetFound();
                yield return Capture(root, target, size, "ar");
                Click(Screen("A").Q<Button>("hold-view"));
                Click(Screen("A").Q<Button>("minimap-button"));
                Assert.AreEqual("B", session.Screen);
                Assert.IsTrue(session.View.HoldView);
                if (!realPlan)
                {
                    developerActions.Arrive();
                    Assert.IsTrue(session.AwaitingFloorChange);
                    yield return Capture(root, target, size, "confirm-floor-change");
                }
                Click(Screen("B").Q<Button>("end-route"));
                yield return Capture(root, target, size, "end-route");
                Click(Screen("B").Q<Button>("end"));
                Assert.AreEqual(SessionState.Asking, session.State);
                session.PickNamedPlace(realPlan ? "toilet-1" : "printer");
                session.StartRoute();
                for (int i = 0; session.State == SessionState.Navigating && i < 100; i++)
                {
                    var node = session.Route.Nodes[session.NextNodeIndex];
                    position.MoveTo(new PlanPose(node.Floor, node.X, node.Z, 0));
                }
                Assert.AreEqual(SessionState.Arrived, session.State);
                yield return Capture(root, target, size, "arrived");
                developerPanel.Open();
                yield return Capture(root, target, size, "developer-panel");
                developerPanel.Close();
                Object.Destroy(go);
                Object.Destroy(miniatureObject);
                Object.Destroy(settings);
                target.Release();
                Object.Destroy(target);
                yield return null;
            }
            gallery.Publish();
            // A stall that the probe got past still fails the test, so it is never hidden.
            int stalls = probe.Stalls;
            string summary = probe.Summary;
            probe.Dispose();
            probe = null;
            Assert.AreEqual(0, stalls, summary);
            yield return new ExitPlayMode();
        }

        private static void Click(Button button)
        {
            Assert.IsNotNull(button);
            Assert.IsTrue(button.enabledInHierarchy, button.name);
            // Invoke the same Clickable handler as a pointer click, without depending on the desktop cursor.
            var method = typeof(Clickable).GetMethod("SimulateSingleClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(method);
            method.Invoke(button.clickable, new object[] { null, 0 });
        }

        private static void CloseDialog(VisualElement screen)
        {
            Button done = null;
            screen.Q("navigation-dialog").Query<Button>().ForEach(b => { if (b.text == "Done") done = b; });
            Click(done);
        }

        private IEnumerator Capture(VisualElement root, RenderTexture target, Vector2Int size, string name)
        {
            // Build 32: every wait here is in real time, not in frames. In Play mode the Editor ran about 500 frames
            // a second (frame 15007 after 31 s), so 20 frames were 40 ms, and the developer panel, just opened,
            // was still not laid out (0 pt at every level) when it was measured. The panel's layout evidently
            // does not run every one of those frames.
            yield return WaitSeconds(SettleSeconds);
            // Build 29: screens, sheets and folds move for up to 0.26 s (UiMotion). Measure and photograph them
            // where they come to rest: wait for the motion to end, or end it after a second.
            float until = Time.realtimeSinceStartup + 1f;
            while (UiMotion.Running && Time.realtimeSinceStartup < until) yield return null;
            UiMotion.CompleteAll();
            yield return WaitSeconds(SettleSeconds);
            // A control shown in the last moments may not have been laid out yet (its layout is still 0). Wait
            // for the panel to lay it out, up to LayoutSeconds. Waiting longer never helped (3 s in build 32's
            // first runs): one still at 0 goes to the probe, which records why and tries to get past it.
            until = Time.realtimeSinceStartup + LayoutSeconds;
            while (Unlaid(root) != null && Time.realtimeSinceStartup < until) yield return null;
            Button stuck = Unlaid(root);
            if (stuck != null) yield return probe.Stall(root, stuck, name + " at " + size.x + "x" + size.y);
            root.Query<Button>().ForEach(button =>
            {
                if (!Visible(button)) return;
                for (VisualElement p = button.parent; p != null; p = p.parent) if (p is ScrollView) return;
                Rect bounds = button.worldBound;
                // Build 28 (decision record 22): chips are 36 pt at Fury's request; everything else keeps 44 pt.
                bool chip = new[] { "floor-chip", "common-chip", "area-chip", "door-chip", "pick-chip", "need-chip" }.Any(button.ClassListContains);
                // The message (with each ancestor's layout state) is built only for a failure.
                if (bounds.height < (chip ? 35 : 43))
                    Assert.GreaterOrEqual(bounds.height, chip ? 35 : 43, name + ": touch target " + button.name
                        + " (layout " + button.layout.height + " pt, scale " + button.resolvedStyle.scale.value + ", opacity " + button.resolvedStyle.opacity
                        + ", frame " + Time.frameCount + ")\n" + Ancestry(button) + "Details: " + Diagnostics);
                Assert.GreaterOrEqual(bounds.yMin, -1, name + ": above screen " + button.name);
                Assert.LessOrEqual(bounds.yMax, size.y + 1, name + ": below screen " + button.name);
                Assert.GreaterOrEqual(bounds.xMin, -1, name + ": left edge " + button.name);
                Assert.LessOrEqual(bounds.xMax, size.x + 1, name + ": right edge " + button.name);
                    if (button.ClassListContains("map-control"))
                    {
                        for (VisualElement p = button.parent; p != null; p = p.parent)
                        {
                            if (!p.ClassListContains("map")) continue;
                            Assert.GreaterOrEqual(bounds.yMin, p.worldBound.yMin, name + ": map control clipped at top: " + button.name);
                            Assert.LessOrEqual(bounds.yMax, p.worldBound.yMax, name + ": map control clipped at bottom: " + button.name);
                            break;
                        }
                    }
                });
            root.Query(className: "bubble").ForEach(bubble =>
            {
                if (!Visible(bubble)) return;
                Label text = bubble.Q<Label>(className: "bubble-text");
                if (text == null || string.IsNullOrEmpty(text.text)) return;
                Assert.GreaterOrEqual(bubble.worldBound.yMax, text.worldBound.yMax + 8f, name + ": speech bubble clips wrapped text at bottom.");
                Assert.GreaterOrEqual(bubble.worldBound.xMax, text.worldBound.xMax + 8f, name + ": speech bubble clips wrapped text at right.");
            });
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var png = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            png.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            png.Apply();
            gallery.Add(name, size, png.EncodeToPNG());
            Object.Destroy(png);
            RenderTexture.active = previous;
        }

        /// <summary>The indexes of 4d's chosen (teal) cards; the strip is rebuilt on a choice, so it is read afresh.</summary>
        private static List<int> ChosenCards(ScrollView strip)
        {
            var chosen = new List<int>();
            for (int i = 0; i < strip.contentContainer.childCount; i++)
                if (strip.contentContainer[i].ClassListContains("place-strip-card--on")) chosen.Add(i);
            return chosen;
        }

        /// <summary>How long Capture lets the panel lay out and draw before and after motion, in real time.</summary>
        private const float SettleSeconds = 0.15f;

        /// <summary>The longest Capture waits for a control just shown to be laid out (hundreds of frames).</summary>
        private const float LayoutSeconds = 1f;

        /// <summary>Where <see cref="LayoutStallProbe"/> writes what it found (the project's Library, not in git).</summary>
        private const string Diagnostics = "Library/BlueprintUiDiagnostics.txt";

        private static IEnumerator WaitSeconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>The first shown control outside a scroll view that has no layout yet, or null.</summary>
        private static Button Unlaid(VisualElement root)
        {
            Button found = null;
            root.Query<Button>().ForEach(button =>
            {
                if (found != null || !Visible(button)) return;
                for (VisualElement p = button.parent; p != null; p = p.parent) if (p is ScrollView) return;
                if (float.IsNaN(button.layout.height) || button.layout.height <= 0) found = button;
            });
            return found;
        }

        /// <summary>Each ancestor's name, classes, inline and resolved display, and laid-out rectangle, for a failure message.</summary>
        private static string Ancestry(VisualElement element)
        {
            var text = new System.Text.StringBuilder();
            for (VisualElement e = element; e != null; e = e.parent)
            {
                text.Append("  ").Append(string.IsNullOrEmpty(e.name) ? e.GetType().Name : e.name)
                    .Append(" [").Append(string.Join(" ", e.GetClasses())).Append("]")
                    .Append(" inline ").Append(e.style.display.keyword == StyleKeyword.Undefined ? e.style.display.value.ToString() : e.style.display.keyword.ToString())
                    .Append(", resolved ").Append(e.resolvedStyle.display)
                    .Append(", position ").Append(e.resolvedStyle.position)
                    .Append(", layout ").Append(e.layout)
                    .Append(", layout node ").Append(LayoutStallProbe.NodeState(e))
                    .Append('\n');
            }

            return text.ToString();
        }

        private static bool Visible(VisualElement element)
        {
            for (VisualElement p = element; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        /// <summary>
        /// Build 32: finds out why the panel sometimes stops laying out an element that was just shown. Runs since
        /// build 29 failed at a different capture each time: the new element's whole subtree stayed at 0 pt while
        /// the app around it kept its layout, even after 3 s, so it is not a matter of waiting longer.
        ///
        /// UI Toolkit's own source for this Editor (6000.3.24f1) shows two ways a layout can stop:
        /// - <c>LayoutNode.MarkDirty</c> passes "needs layout" up the tree only until it meets a node that is
        ///   already marked. A node left marked under a clean root stops every later change below it from
        ///   reaching the root, and the layout pass runs only while the root is marked.
        /// - <c>Panel.ValidateLayout</c> sets a re-entrancy flag that is cleared only when the style, layout and
        ///   transform phases return normally. An exception inside them (UI Toolkit does not catch exceptions
        ///   from event callbacks such as <c>GeometryChangedEvent</c>) leaves it set, and the panel's update
        ///   never lays out again.
        ///
        /// For each stall the probe records every ancestor's layout flags, the panel's flag and the recent log,
        /// then marks the root's own layout (a padding change) and waits. Recovering then points to the first
        /// cause; staying at 0 points to the second. All of it goes to <see cref="Diagnostics"/>.
        /// The flags are internal to UI Toolkit, so they are read by reflection, for this diagnosis only.
        /// </summary>
        private sealed class LayoutStallProbe : IDisposable
        {
            private const int KeptLogLines = 300;
            private const int LogLinesPerStall = 60;
            private const float RecoverySeconds = 1f;

            private static readonly System.Reflection.BindingFlags Hidden =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

            private readonly string path;
            private readonly List<string> log = new List<string>();
            private readonly System.Text.StringBuilder report = new System.Text.StringBuilder();
            private bool listening;

            public LayoutStallProbe(string path)
            {
                this.path = path;
                report.Append("Blueprint UI layout diagnostics, ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
                    .Append(", Unity ").Append(Application.unityVersion).Append('\n');
                Application.logMessageReceived += OnLog;
                listening = true;
                Write();
            }

            public int Stalls { get; private set; }
            public int Recovered { get; private set; }

            public string Summary => Stalls == 0
                ? "No layout stalls."
                : $"The panel stopped laying out a newly shown element {Stalls} time(s); marking the root's layout got past {Recovered} of them. See {path}.";

            /// <summary>Records a stall on <paramref name="stuck"/>, then tries to get past it.</summary>
            public IEnumerator Stall(VisualElement root, VisualElement stuck, string capture)
            {
                Stalls++;
                report.Append("\n== Stall ").Append(Stalls).Append(": ").Append(capture)
                    .Append(", ").Append(Time.realtimeSinceStartup.ToString("F2")).Append(" s, frame ").Append(Time.frameCount)
                    .Append(", ").Append(stuck.name).Append(" at 0 pt\n")
                    .Append(PanelState(root)).Append(Ancestry(stuck));

                // Mark the root's own layout. If "needs layout" was stuck below the root, this pass reaches it.
                root.style.paddingTop = 0.5f;
                float until = Time.realtimeSinceStartup + RecoverySeconds;
                while (Unlaid(root) != null && Time.realtimeSinceStartup < until) yield return null;
                root.style.paddingTop = StyleKeyword.Null;
                yield return WaitSeconds(SettleSeconds);
                bool recovered = Unlaid(root) == null;
                if (recovered) Recovered++;

                report.Append(recovered ? "-> Laid out after the root's layout was marked.\n" : "-> Still at 0 after the root's layout was marked.\n")
                    .Append(PanelState(root)).Append(Ancestry(stuck))
                    .Append("Recent log:\n");
                for (int i = Math.Max(0, log.Count - LogLinesPerStall); i < log.Count; i++) report.Append("  ").Append(log[i]).Append('\n');
                Write();
            }

            public void Dispose()
            {
                if (!listening) return;
                Application.logMessageReceived -= OnLog;
                listening = false;
                report.Append("\n== ").Append(Summary).Append("\nFull log (last ").Append(KeptLogLines).Append(" lines):\n");
                foreach (string line in log) report.Append("  ").Append(line).Append('\n');
                Write();
            }

            /// <summary>An element's layout node: whether it is marked for layout, and whether it and its ancestors are displayed.</summary>
            public static string NodeState(VisualElement element)
            {
                object dirty = Read(Read(element, "m_LayoutNode"), "IsDirty");
                object shown = Read(element, "areAncestorsAndSelfDisplayed");
                return (dirty is bool d ? (d ? "marked" : "clean") : "?") + (shown is bool s ? (s ? ", displayed" : ", not displayed") : "");
            }

            private static string PanelState(VisualElement root)
            {
                IPanel panel = root.panel;
                if (panel == null) return "Panel: none\n";
                return "Panel " + panel.GetType().Name
                    + ": ValidateLayout re-entrancy flag " + (Read(panel, "m_ValidatingLayout") ?? "?")
                    + ", during layout phase " + (Read(panel, "duringLayoutPhase") ?? "?")
                    + ", tree root " + NodeState(panel.visualTree) + "\n";
            }

            /// <summary>A field or property by name, searched up the type's bases; null if it is not there.</summary>
            private static object Read(object target, string member)
            {
                if (target == null) return null;
                try
                {
                    for (Type type = target.GetType(); type != null; type = type.BaseType)
                    {
                        System.Reflection.FieldInfo field = type.GetField(member, Hidden | System.Reflection.BindingFlags.DeclaredOnly);
                        if (field != null) return field.GetValue(target);
                        System.Reflection.PropertyInfo property = type.GetProperty(member, Hidden | System.Reflection.BindingFlags.DeclaredOnly);
                        if (property != null && !property.PropertyType.IsByRef && property.GetIndexParameters().Length == 0)
                            return property.GetValue(target);
                    }
                }
                catch (Exception)
                {
                    // A diagnosis must not fail the test itself; an unreadable flag shows as "?".
                }

                return null;
            }

            private void OnLog(string message, string stack, LogType type)
            {
                string line = Time.realtimeSinceStartup.ToString("F2") + " s, frame " + Time.frameCount + ", " + type + ": " + message;
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                    line += "\n    " + string.Join("\n    ", (stack ?? "").Split('\n').Where(l => l.Trim().Length > 0).Take(6));
                log.Add(line);
                if (log.Count > KeptLogLines) log.RemoveAt(0);
            }

            private void Write()
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                    File.WriteAllText(path, report.ToString());
                }
                catch (Exception)
                {
                    // Best effort (a locked or read-only file): the failure message still carries the ancestry.
                }
            }
        }
    }
}
