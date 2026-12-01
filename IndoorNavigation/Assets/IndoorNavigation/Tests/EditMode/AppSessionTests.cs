using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>
    /// Drives the whole app core with fakes, the way screens and adapters will drive it.
    /// No phone, no AR and no UI are needed.
    /// </summary>
    public sealed class AppSessionTests
    {
        private VenuePackage venue;
        private FakeClock clock;
        private FakeSessionLog log;
        private FakeRepository repository;
        private FakePosition position;
        private FakeSearch search;
        private FakeAttitude attitude;
        private FakeAltimeter altimeter;
        private StudySettings study;
        private AppSession session;

        [SetUp]
        public void SetUp()
        {
            venue = SampleVenue.Build();
            clock = new FakeClock();
            log = new FakeSessionLog();
            repository = new FakeRepository(venue);
            position = new FakePosition();
            search = new FakeSearch();
            attitude = new FakeAttitude();
            altimeter = new FakeAltimeter();
            study = new StudySettings();
            session = NewSession(null);
        }

        private AppSession NewSession(string rememberedVenueId) => new AppSession(
            new FakeDirectory(venue), repository, position, search, attitude, log, clock, study, rememberedVenueId, altimeter);

        /// <summary>The fakes answer at once, so every request has finished when it returns.</summary>
        private static void Run(Task task)
        {
            Assert.IsTrue(task.IsCompleted, "With fakes, requests finish at once.");
            task.GetAwaiter().GetResult(); // rethrows anything that went wrong
        }

        private void GoToAsking()
        {
            Run(session.StartAsync());
            Run(session.DownloadAsync(SampleVenue.VenueId));
            position.SetFound(SampleVenue.StartPose);
        }

        private void GoToPreview(string placeId)
        {
            GoToAsking();
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion(placeId, "test") }));
            Run(session.AskAsync("anything"));
            session.PickPlace(placeId);
        }

        /// <summary>Walks the fake position through the route until it arrives or reaches a floor change.</summary>
        private void WalkRoute()
        {
            while (session.State == SessionState.Navigating && !session.AwaitingFloorChange)
            {
                position.MoveTo(session.Route.Nodes[session.NextNodeIndex]);
                clock.Advance(2);
            }
        }

        [Test]
        public void TheWholeScenario_RunsThroughAllNineStates()
        {
            Run(session.StartAsync());
            Assert.AreEqual(SessionState.ChoosingBuilding, session.State);
            Assert.AreEqual("V1", session.Screen);
            Assert.AreEqual(1, session.Venues.Count);

            Run(session.DownloadAsync(SampleVenue.VenueId));
            Assert.AreEqual(SessionState.Locating, session.State);
            Assert.IsTrue(session.ChoosingFloor, "Screen 1 first asks which floor you are on.");
            Assert.AreEqual(0, position.StartLocatingCalls, "No map is tried before the floor is known.");

            session.ChooseFloor(1);
            Assert.AreEqual(1, position.LocatingFloor, "That floor's world map is tried.");
            Assert.AreEqual(1, session.UserFloor);

            position.SetFound(SampleVenue.StartPose);
            Assert.AreEqual(SessionState.Asking, session.State);

            search.Answers.Enqueue(SearchAnswer.Question(
                "Do you want to borrow a cable, or plug in your own charger?",
                new[] { "Borrow a cable", "Plug in my own charger", "Not sure, show both" }));
            search.Answers.Enqueue(SearchAnswer.Found(new[]
            {
                new Suggestion("cable-drawer", "USB-C and Lightning cables to borrow"),
                new Suggestion("office-1", "Staff at the reception desk lend cables"),
            }));

            Run(session.AskAsync("I need a charger"));
            Assert.AreEqual(SessionState.Clarifying, session.State);
            Assert.AreEqual(SearchAnswerKind.Question, session.Answer.Kind);

            Run(session.AnswerQuestionAsync("Borrow a cable"));
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.AreEqual(2, session.Suggestions.Count);
            Assert.AreEqual("Borrow a cable", search.Requests[1].Answer);

            session.PickPlace("cable-drawer");
            Assert.AreEqual(SessionState.Previewing, session.State);
            Assert.AreEqual("n-cabinet-b", session.Route.End.Id, "An item's route ends at its object's approach node.");
            Assert.IsTrue(session.Route.UsesStairs);

            session.StartRoute();
            Assert.AreEqual(SessionState.Navigating, session.State);
            Assert.AreEqual("B", session.Screen);

            WalkRoute();
            Assert.IsTrue(session.AwaitingFloorChange, "At the stairs the app asks the user to confirm the floor (E).");
            Assert.AreEqual(2, session.NextFloor);

            session.ConfirmFloor(2);
            Assert.AreEqual(2, session.UserFloor);
            Assert.AreEqual(2, position.LocatingFloor, "A confirmed floor change tries the next floor's map.");
            Assert.AreEqual("1", session.Screen, "The position is found again on the new floor (decision record 11).");

            position.SetFound(new PlanPose(2, 20.0, 2.8, 180));
            Assert.AreEqual("B", session.Screen);
            WalkRoute();
            Assert.AreEqual(SessionState.Arrived, session.State);
            Assert.AreEqual("G", session.Screen);

            session.FoundIt();
            Assert.AreEqual(SessionState.Asking, session.State);
            Assert.IsNull(session.Route);

            Assert.AreEqual(9, log.Count("state"), "Every transition is in the session log.");
        }

        [TestCase(StudyCondition.TwoDPlusAr, "A")]
        [TestCase(StudyCondition.TwoDOnly, "B")]
        public void RaisingThePhone_ShowsArOnlyInTheArCondition(StudyCondition condition, string expectedScreen)
        {
            study.Condition = condition;
            GoToPreview("cable-drawer");
            session.StartRoute();

            attitude.Report(80);
            clock.Advance(0.6);
            attitude.Report(80);

            Assert.AreEqual(expectedScreen, session.Screen);
        }

        [Test]
        public void AvoidStairs_ReplansThroughTheLift()
        {
            GoToPreview("cable-drawer");
            Assert.IsTrue(session.Route.UsesStairs);

            session.SetAvoidStairs(true);

            Assert.IsFalse(session.Route.UsesStairs);
            Assert.IsTrue(session.Route.UsesLift);
        }

        [Test]
        public void Preview_OffersTheStairsAndTheLift_AndTheChosenOneIsTheRoute()
        {
            GoToPreview("cable-drawer");
            Assert.AreEqual(2, session.Routes.Count, "The fastest by the stairs, and the step-free one by the lift.");
            Assert.AreEqual(0, session.SelectedRoute);
            Assert.AreSame(session.Routes[0].Route, session.Route);
            Assert.IsTrue(session.Routes[0].Route.UsesStairs);
            Assert.IsTrue(session.Routes[1].StepFree);
            Assert.AreEqual(1, log.Count("route", "options: *fastest"));

            session.SelectRoute(1);
            Assert.AreEqual(1, session.SelectedRoute);
            Assert.IsTrue(session.Route.UsesLift, "The chosen option is the route the preview shows.");
            Assert.AreEqual(1, log.Count("route", "chose option 2 of 2 | stepfree"));

            position.MoveTo(new PlanPose(1, 11.9, 18.0, 0)); // walked 3 m while previewing: planned again
            Assert.AreEqual(1, session.SelectedRoute, "Still the lift after planning again.");
            Assert.IsTrue(session.Route.UsesLift);

            session.StartRoute();
            Assert.AreEqual(SessionState.Navigating, session.State);
            Assert.IsTrue(session.Route.UsesLift, "Start follows the chosen option.");
        }

        [Test]
        public void AvoidStairs_LeavesOnlyStepFreeOptions_AndChoosesTheFastestOfThem()
        {
            GoToPreview("cable-drawer");
            session.SetAvoidStairs(true);
            Assert.IsTrue(session.Routes.Count >= 1);
            Assert.IsTrue(session.Routes.All(r => r.StepFree), "No option with stairs.");
            Assert.AreEqual(0, session.SelectedRoute);

            session.SetAvoidStairs(false);
            Assert.IsTrue(session.Routes.Any(r => r.Route.UsesStairs), "Off again: the stairs are back.");
        }

        [Test]
        public void ChoosingAnOption_OnlyWhilePreviewing()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            Route following = session.Route;
            session.SelectRoute(1);
            Assert.AreSame(following, session.Route);
        }

        [Test]
        public void NoStepFreeRoute_LeavesNoRoute_AndStartIsIgnored()
        {
            GoToPreview("colour-printer");
            session.SetAvoidStairs(true);

            Assert.IsNull(session.Route, "Screen 5b: the studio door has two steps.");
            session.StartRoute();
            Assert.AreEqual(SessionState.Previewing, session.State);
        }

        [Test]
        public void SuggestionsOutsideTheCatalogue_AreDropped()
        {
            GoToAsking();
            search.Answers.Enqueue(SearchAnswer.Found(new[]
            {
                new Suggestion("cable-drawer", "real"),
                new Suggestion("invented-place", "the model made this up"),
            }));

            Run(session.AskAsync("charger"));

            Assert.AreEqual(1, session.Suggestions.Count);
            Assert.AreEqual("cable-drawer", session.Suggestions[0].PlaceId);
        }

        // ------------------------------------------------------------------
        // Build 26: understanding the request (3b, 3, 4, 4b) with the on-device model
        // ------------------------------------------------------------------

        private static SearchAnswer ChargerQuestion() => SearchAnswer.Question(
            "Do you want to borrow a cable, or plug in your own charger?", "This building has both.",
            new[] { "Borrow a cable", "Plug in my own charger" },
            new IReadOnlyList<string>[] { new[] { "cable-drawer" }, new[] { "office-1" } }, "Charge a phone");

        [Test]
        public void NotSure_ShowsTheirPlaces_WithoutAskingTheSearchAgain()
        {
            GoToAsking();
            search.Answers.Enqueue(ChargerQuestion());
            Run(session.AskAsync("I need a charger"));
            Assert.AreEqual("This building has both.", session.Answer.QuestionReason);

            Run(session.AnswerQuestionAsync(AppSession.NotSureOption));
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.AreEqual(new[] { "cable-drawer", "office-1" }, session.Suggestions.Select(x => x.PlaceId).ToArray());
            Assert.AreEqual(1, search.Requests.Count, "No second search.");
            Assert.AreEqual(1, log.Count("answer", "not sure"));
        }

        [Test]
        public void ADetailTyped_OnTheQuestion_IsTheAnswer()
        {
            GoToAsking();
            search.Answers.Enqueue(ChargerQuestion());
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("cable-drawer", null, new[] { "USB-C and Lightning cables to borrow" }) }, "Borrow a USB-C cable"));
            Run(session.AskAsync("I need a charger"));
            Run(session.AnswerQuestionAsync("USB-C"));
            Assert.AreEqual("USB-C", search.Requests[1].Answer);
            Assert.AreEqual("Borrow a USB-C cable", session.Answer.Need);
            Assert.AreEqual(1, log.Count("answer", "details: USB-C"));
        }

        [Test]
        public void ASecondQuestion_IsNeverAsked()
        {
            GoToAsking();
            search.Answers.Enqueue(ChargerQuestion());
            search.Answers.Enqueue(ChargerQuestion());
            Run(session.AskAsync("I need a charger"));
            Run(session.AnswerQuestionAsync("Borrow a cable"));
            Assert.AreEqual(SessionState.ChoosingPlace, session.State, "At most one question: its places are shown.");
            Assert.AreEqual(2, session.Suggestions.Count);
        }

        [Test]
        public void RefineSearch_ShowsTheQuestionAgain_OrAFieldForADetail()
        {
            GoToAsking();
            search.Answers.Enqueue(ChargerQuestion());
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("cable-drawer", "x") }, "Borrow a cable"));
            Run(session.AskAsync("I need a charger"));
            Run(session.AnswerQuestionAsync("Borrow a cable"));
            Run(session.RefineAsync());
            Assert.AreEqual(SessionState.Clarifying, session.State);
            Assert.AreEqual(SearchAnswerKind.Question, session.Answer.Kind, "The question again, the words kept.");
            Assert.IsFalse(session.Refining);
            Assert.AreEqual("I need a charger", session.RequestText);

            session.CancelSearch();
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("printer", "x") }, "Print a document"));
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("colour-printer", "x") }, "Print in colour"));
            Run(session.AskAsync("I need a document printed now"));
            Run(session.RefineAsync());
            Assert.IsTrue(session.Refining, "No question was asked: a field for a detail.");
            Assert.AreEqual(3, search.Requests.Count, "Refine itself searches nothing.");
            Run(session.AnswerQuestionAsync("in colour"));
            Assert.AreEqual("in colour", search.Requests[3].Answer);
            Assert.AreEqual("colour-printer", session.Suggestions.Single().PlaceId);
        }

        [Test]
        public void RemovingTheNeed_WidensTheSearch_AndKeepsWhatWasShown()
        {
            GoToAsking();
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("cable-drawer", "x") }, "Borrow a cable"));
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("office-1", "y"), new Suggestion("cable-drawer", "x") }));
            Run(session.AskAsync("I need a charger"));
            Run(session.RemoveNeedAsync());
            Assert.IsTrue(search.Requests[1].Widen);
            Assert.IsNull(search.Requests[1].Answer);
            Assert.IsTrue(session.Widened);
            Assert.IsNull(session.Answer.Need, "The chip is gone.");
            Assert.AreEqual(new[] { "cable-drawer", "office-1" }, session.Suggestions.Select(x => x.PlaceId).ToArray());
        }

        [Test]
        public void TheLog_RecordsWhatRq2Needs()
        {
            GoToAsking();
            search.Answers.Enqueue(ChargerQuestion());
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("cable-drawer", "x"), new Suggestion("office-1", "y") }, "Borrow a cable").FromKeywords("no answer within 10 s"));
            Run(session.AskAsync("I need a charger"));
            Assert.AreEqual(1, log.Count("result", "Question"));
            Assert.AreEqual(1, log.Count("result", "Borrow a cable -> cable-drawer"));
            Run(session.AnswerQuestionAsync("Borrow a cable"));
            Assert.AreEqual(1, log.Count("result", "keyword search (no answer within 10 s)"));
            session.PickPlace("office-1");
            Assert.AreEqual(1, log.Count("place", "office-1 | suggestion 2 of 2 | from the list"));
        }

        [Test]
        public void TheBuildingChip_OnScreen1_GoesBackToV1()
        {
            Run(session.StartAsync());
            Run(session.DownloadAsync(SampleVenue.VenueId));
            Assert.AreEqual(SessionState.Locating, session.State);
            Run(session.ChangeBuildingAsync());
            Assert.AreEqual(SessionState.ChoosingBuilding, session.State);
            Assert.AreEqual("V1", session.Screen);
        }

        [Test]
        public void AnAnswerThatArrivesAfterCancel_IsDropped()
        {
            GoToAsking();
            var late = new TaskCompletionSource<SearchAnswer>();
            search.Pending = late; // the first search stays open until the test answers it
            Task first = session.AskAsync("charger");
            Assert.IsTrue(session.Searching, "Screen 3b shows while the search works.");

            session.CancelSearch();
            search.Answers.Enqueue(SearchAnswer.Question("Borrow or plug in?", new[] { "Borrow", "Plug in" }));
            Run(session.AskAsync("printer"));
            late.SetResult(SearchAnswer.Found(new[] { new Suggestion("cable-drawer", "late") }));
            Run(first);

            Assert.AreEqual(SessionState.Clarifying, session.State);
            Assert.AreEqual("Borrow or plug in?", session.Answer.Text, "The cancelled search must not overwrite the new one.");
            Assert.IsFalse(session.Searching);
        }

        [Test]
        public void AFailedDownload_ShowsAnError_AndTryAgainWorks()
        {
            repository.FailNextInstall = true;
            Run(session.StartAsync());
            Run(session.DownloadAsync(SampleVenue.VenueId));

            Assert.AreEqual(SessionState.GettingData, session.State, "V3b is shown inside GettingData.");
            StringAssert.Contains("connection dropped", session.DownloadError);

            Run(session.RetryDownloadAsync());
            Assert.AreEqual(SessionState.Locating, session.State);
            Assert.IsNull(session.DownloadError);
        }

        [Test]
        public void AFailedUpdate_OffersTheSavedVersion_AndUsesIt()
        {
            repository = new FakeRepository(venue, installedVersion: "0.0.1");
            session = NewSession(null);
            repository.FailNextInstall = true;
            Run(session.StartAsync());
            Run(session.DownloadAsync(SampleVenue.VenueId));

            Assert.AreEqual("0.0.1", session.SavedVersion, "V3b: the version on the phone is offered.");
            Run(session.UseSavedVersionAsync());
            Assert.AreEqual(SessionState.Locating, session.State);
            Assert.AreEqual(1, repository.InstallCalls, "No second download.");
            Assert.IsNull(session.SavedVersion);
        }

        [Test]
        public void AFailedFirstDownload_HasNoSavedVersion()
        {
            repository.FailNextInstall = true;
            Run(session.StartAsync());
            Run(session.DownloadAsync(SampleVenue.VenueId));
            Assert.IsNull(session.SavedVersion);
            Run(session.UseSavedVersionAsync());
            Assert.AreEqual(SessionState.GettingData, session.State);
        }

        [Test]
        public void ChooseOnMap_ShowsEveryPlace_AndPickingOneClosesTheMap()
        {
            GoToAsking();
            session.ChoosePlaceOnMap();
            Assert.AreEqual("4", session.Screen);
            Assert.IsTrue(session.PlacesOnMap);
            Assert.Greater(session.Suggestions.Count, 1);
            foreach (Suggestion s in session.Suggestions) Assert.IsNotNull(session.PlaceNode(venue.FindPlace(s.PlaceId)), s.PlaceId);

            session.PickPlace(session.Suggestions[0].PlaceId);
            Assert.AreEqual("5", session.Screen);
            Assert.IsFalse(session.PlacesOnMap);
        }

        [Test]
        public void AReport_IsLogged_WithThePlace_AndConfirmed()
        {
            GoToAsking();
            session.Report("Wrong information", "The printer\nmoved", "printer");
            Assert.AreEqual(1, log.Count("report", "Wrong information | place printer"));
            Assert.AreEqual(1, log.Count("report", "The printer moved"));
            Assert.AreEqual(NoticeKind.ReportSaved, session.Notice?.Kind);
        }

        [Test]
        public void TheInstructionSteps_FollowTheRoute()
        {
            StartToPrinter();
            Assert.Greater(session.Steps.Count, 0);
            Assert.AreEqual(ManoeuvreKind.Arrive, session.Steps[session.Steps.Count - 1].Kind);
            Manoeuvre next = session.NextStep(out double metres);
            Assert.IsNotNull(next);
            Assert.GreaterOrEqual(metres, 0);
        }

        [Test]
        public void ALaterStart_BeginsAtGettingData_AndSkipsAnUpToDateDownload()
        {
            repository = new FakeRepository(venue, installedVersion: SampleVenue.Version);
            session = NewSession(SampleVenue.VenueId);
            Assert.AreEqual(SessionState.GettingData, session.State);

            Run(session.StartAsync());

            Assert.AreEqual(SessionState.Locating, session.State);
            Assert.AreEqual(0, repository.InstallCalls, "The installed version is already the latest.");
        }

        [Test]
        public void ChoosingABuildingAlreadyOnThePhone_OnlyChecksAndOpens()
        {
            // Build 24 (Fury, 29 Nov): choosing the building again showed "Downloading" although it was on the phone.
            repository = new FakeRepository(venue, installedVersion: SampleVenue.Version);
            session = NewSession(null);
            Run(session.StartAsync());
            VenueSummary summary = session.Venues[0];
            Assert.AreEqual(VenueOnPhone.UpToDate, session.OnPhone(summary));

            Run(session.DownloadAsync(summary.Id));

            Assert.AreEqual(SessionState.Locating, session.State);
            Assert.AreEqual(0, repository.InstallCalls);
            Assert.IsFalse(session.Downloading);
            Assert.AreEqual(DownloadStage.Opening, session.DownloadStage);
            Assert.IsTrue(session.DownloadPartsList.All(p => p.State == PartState.Done));
            Assert.AreEqual(1, log.Count("download", "up to date"));
        }

        [Test]
        public void AFirstDownload_IsShownAsADownload_AndTheBuildingIsThenOnThePhone()
        {
            Run(session.StartAsync());
            VenueSummary summary = session.Venues[0];
            Assert.AreEqual(VenueOnPhone.NotOnPhone, session.OnPhone(summary));

            Run(session.DownloadAsync(summary.Id));

            Assert.IsTrue(session.Downloading);
            Assert.AreEqual(1, repository.InstallCalls);
            Assert.AreEqual(VenueOnPhone.UpToDate, session.OnPhone(summary));
            Assert.AreEqual(SampleVenue.Version, session.InstalledVersion(summary.Id));
        }

        [Test]
        public void TheV3Parts_TickOffInTheManifestsByteOrder()
        {
            var manifest = new VenueManifest("v", "V", "1.0.0", "1.0.0", new[] { new FloorInfo(1, "Floor 1") }, new AreaInfo[0], null, new[]
            {
                new PackageFile("catalogue.json", 10, "a"), new PackageFile("graph.json", 10, "b"), new PackageFile("floor-1-plan.json", 80, "c"),
            });

            IReadOnlyList<DownloadPart> early = DownloadParts.Of(manifest, DownloadStage.Downloading, true, 0.15, false);
            Assert.AreEqual(PartState.Done, early[0].State, "The manifest is in.");
            Assert.AreEqual(PartState.Waiting, early[1].State, "The plans come after the places and routes.");
            Assert.AreEqual(PartState.Working, early[2].State);
            Assert.AreEqual(PartState.Waiting, early[3].State);

            IReadOnlyList<DownloadPart> later = DownloadParts.Of(manifest, DownloadStage.Downloading, true, 0.5, false);
            Assert.AreEqual(PartState.Working, later[1].State);
            Assert.AreEqual(PartState.Done, later[2].State);

            IReadOnlyList<DownloadPart> opening = DownloadParts.Of(manifest, DownloadStage.Opening, true, 1, false);
            Assert.AreEqual(PartState.Working, opening[3].State, "Every file is checked while the package is opened.");
            Assert.AreEqual(PartState.Working, DownloadParts.Of(null, DownloadStage.Checking, false, 0, false)[0].State);
        }

        [Test]
        public void ARequestThatIsNotAllowedNow_ChangesNothing_AndIsLogged()
        {
            Run(session.StartAsync());

            session.FoundIt();

            Assert.AreEqual(SessionState.ChoosingBuilding, session.State);
            Assert.AreEqual(1, log.Count("ignored", "FoundIt"));
        }

        [Test]
        public void ThePosition_IsLoggedAtMostOncePerSecond()
        {
            GoToAsking();
            int before = log.Count("pose");

            for (int i = 0; i < 10; i++)
            {
                position.MoveTo(new PlanPose(1, 11.9, 15.0 - i * 0.1, 0));
                clock.Advance(0.25);
            }

            Assert.AreEqual(3, log.Count("pose") - before, "10 moves over 2.5 s give 3 logged poses.");
        }

        [Test]
        public void EveryLogLine_CarriesTheParticipantAndCondition()
        {
            study.ParticipantCode = "P07";
            study.Condition = StudyCondition.TwoDOnly;

            Run(session.StartAsync());

            foreach (LogRecord record in log.Records)
            {
                Assert.AreEqual("P07", record.Participant);
                Assert.AreEqual("TwoDOnly", record.Condition);
            }
        }

        [Test]
        public void BrowsingFloors_DoesNotMoveTheUserOrRoute_AndRejectsUnknownFloors()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            var route = session.Route;
            int next = session.NextNodeIndex;
            session.ShowMapFloor(2);
            Assert.AreEqual("C", session.Screen);
            Assert.AreEqual(1, session.UserFloor);
            Assert.AreSame(route, session.Route);
            Assert.AreEqual(next, session.NextNodeIndex);
            session.ShowMapFloor(99);
            Assert.AreEqual(2, session.View.FloorShown);
            session.Show2DMap();
            Assert.AreEqual("B", session.Screen);
            Assert.AreEqual(1, session.View.FloorShown);
        }

        private void TiltTo(double degrees)
        {
            attitude.Report(degrees);
            clock.Advance(0.6);
            attitude.Report(degrees);
        }

        [Test]
        public void HoldAndManualMap_WorkWhileRaised_AndUnlockUsesCurrentAttitude()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            TiltTo(80);
            Assert.AreEqual("A", session.Screen);
            session.ToggleViewHold();
            session.Show2DMap();
            Assert.AreEqual("B", session.Screen, "An explicit map tap works even when locked.");
            Assert.IsTrue(session.View.HoldView);
            session.ToggleViewHold();
            Assert.AreEqual("A", session.Screen, "Unlock catches up even without another tilt threshold crossing.");
        }

        [Test]
        public void AMapGestureOrOpenSheet_SuspendsTiltUntilItEnds()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            session.SetViewInteraction(true);
            TiltTo(80);
            Assert.AreEqual("B", session.Screen);
            session.SetViewInteraction(false);
            Assert.AreEqual("A", session.Screen);
        }

        [Test]
        public void LeavingMiniature_ResumesTheCurrentPhoneAttitude()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            session.ShowMiniature(true);
            TiltTo(80);
            Assert.AreEqual("D", session.Screen);
            session.ShowMiniature(false);
            Assert.AreEqual("A", session.Screen);
        }

        [Test]
        public void TwoDOnly_RemainsIn2D_AfterUnlockAndManualMap()
        {
            GoToPreview("cable-drawer");
            study.Condition = StudyCondition.TwoDOnly;
            session.StartRoute();
            session.ToggleViewHold();
            TiltTo(80);
            session.ToggleViewHold();
            session.Show2DMap();
            Assert.AreEqual("B", session.Screen);
        }

        [Test]
        public void LastKnownPosition_TracksGoodFixes_AndFreezesOnLoss()
        {
            GoToAsking();
            var good = new PlanPose(1, 12, 13, 25);
            position.MoveTo(good);
            position.SetLost();
            position.MoveTo(new PlanPose(1, 100, 100, 90));
            Assert.AreEqual(good.X, session.LastKnownPose.Value.X);
            Assert.AreEqual(good.Z, session.LastKnownPose.Value.Z);
            Assert.AreEqual(PositionState.Lost, session.PositionState);
        }

        [Test]
        public void TypedCataloguePlace_SkipsSearch_AndBackReturnsToAsk()
        {
            GoToAsking();
            Assert.IsNotEmpty(session.NamedPlaces("PRINTER"));
            Assert.IsEmpty(session.NamedPlaces("not a real place"));
            Assert.IsEmpty(session.NamedPlaces("  "));
            session.PickNamedPlace("missing");
            Assert.AreEqual(SessionState.Asking, session.State);
            session.PickNamedPlace("printer");
            Assert.AreEqual(SessionState.Previewing, session.State);
            Assert.AreEqual("printer", session.Destination.Id);
            Assert.IsNotNull(session.Route);
            Assert.AreEqual(0, search.Requests.Count);
            session.BackFromPreview();
            Assert.AreEqual(SessionState.Asking, session.State);
        }

        [Test]
        public void CommonPlaces_UseCatalogue_AndEmptyResultsCanBrowseAgain()
        {
            GoToAsking();
            session.BrowsePlaces("not a real place");
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.IsEmpty(session.Suggestions);
            session.BrowsePlaces("printer");
            Assert.IsNotEmpty(session.Suggestions);
            foreach (var suggestion in session.Suggestions) Assert.IsNotNull(venue.FindPlace(suggestion.PlaceId));
            session.PickPlace(session.Suggestions[0].PlaceId);
            Assert.AreEqual(SessionState.Previewing, session.State);
        }

        [Test]
        public void EndingFromMiniature_DoesNotLeaveTheNextRouteWithAStaleView()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            session.ShowMiniature(true);
            TiltTo(80);
            session.EndRoute();
            session.PickNamedPlace("cable-drawer");
            session.StartRoute();
            Assert.AreEqual("A", session.Screen);
            Assert.IsFalse(session.View.Interacting);
            Assert.IsFalse(session.View.HoldView);
        }

        // ------------------------------------------------------------------
        // Build 21: the route starts where you are; floor changes after a lift or the stairs
        // ------------------------------------------------------------------

        // ------------------------------------------------------------------
        // Build 22: off the route for 3 s plans it again; a fix further along moves the progress on
        // ------------------------------------------------------------------

        private static GraphNode FirstGraphNode(Route route) => route.Start.Id == Route.UserNodeId ? route.Nodes[1] : route.Start;

        private void StartToPrinter()
        {
            GoToPreview("printer");
            session.StartRoute();
            Assert.AreEqual(SessionState.Navigating, session.State);
        }

        [Test]
        public void OffTheRouteForThreeSeconds_PlansItAgainFromThere()
        {
            StartToPrinter();
            Route before = session.Route;

            // 8 m east of the corridor, still walking.
            position.MoveTo(new PlanPose(1, 20.0, 14.0, 90));
            clock.Advance(1.5);
            position.MoveTo(new PlanPose(1, 20.2, 14.0, 90));
            clock.Advance(1.0);
            position.MoveTo(new PlanPose(1, 20.4, 14.0, 90));
            Assert.AreSame(before, session.Route, "2.5 s off the route: not yet.");

            clock.Advance(0.6);
            position.MoveTo(new PlanPose(1, 20.6, 14.0, 90));
            Assert.AreNotSame(before, session.Route, "3 s off the route: planned again.");
            Assert.AreEqual(1, log.Count("route", "off the route for 3 s"));
            Assert.AreEqual(NoticeKind.Rerouted, session.Notice?.Kind, "B4: a toast says there are new directions.");
            Assert.IsTrue(session.NoticeShowing);
            clock.Advance(SessionNotice.ShowSeconds + 0.1);
            Assert.IsFalse(session.NoticeShowing, "Gone after a few seconds.");
            Assert.AreEqual(SessionState.Navigating, session.State, "Still navigating, on the new route.");
        }

        [Test]
        public void NewDirections_BehindTheUser_SayTurnAround_UntilTheyTurn()
        {
            StartToPrinter();
            // B4: walking east, away from the corridor, for 3 s; the new route leads back west.
            position.MoveTo(new PlanPose(1, 20.0, 14.0, 90));
            clock.Advance(3.1);
            position.MoveTo(new PlanPose(1, 20.6, 14.0, 90));
            Assert.AreEqual(1, log.Count("route", "off the route for 3 s"));
            Assert.IsTrue(session.FacingAway, "The way now lies behind the user.");
            Assert.IsTrue(session.FacingAwayAfterReroute, "\"You left the route. Directions updated.\"");

            position.MoveTo(new PlanPose(1, 20.6, 14.0, 270));
            Assert.IsFalse(session.FacingAway, "Turned round: the next step shows again.");
            Assert.IsFalse(session.FacingAwayAfterReroute);

            position.MoveTo(new PlanPose(1, 20.5, 14.0, 90));
            Assert.IsFalse(session.FacingAway, "A glance back is not turning away.");
            clock.Advance(1.1);
            position.MoveTo(new PlanPose(1, 20.5, 14.0, 90));
            Assert.IsTrue(session.FacingAway, "Facing away for a second: Turn around.");
            Assert.IsFalse(session.FacingAwayAfterReroute, "Not new directions this time.");
        }

        [Test]
        public void AShortStepAside_DoesNotPlanAgain()
        {
            StartToPrinter();
            Route before = session.Route;

            position.MoveTo(new PlanPose(1, 20.0, 14.0, 90));
            clock.Advance(2.0);
            position.MoveTo(new PlanPose(1, 11.9, 13.0, 0)); // back on the route
            clock.Advance(0.5);
            position.MoveTo(new PlanPose(1, 20.0, 13.0, 90));
            clock.Advance(2.0);
            position.MoveTo(new PlanPose(1, 20.2, 13.0, 90));

            Assert.AreSame(before, session.Route, "Two stretches of 2 s are not one of 3 s.");
        }

        [Test]
        public void StandingStillOffTheRoute_PlansAgainOnTheFrameClock()
        {
            StartToPrinter();
            Route before = session.Route;

            position.MoveTo(new PlanPose(1, 20.0, 14.0, 90)); // then no more pose updates
            clock.Advance(3.1);
            attitude.Report(80);

            Assert.AreNotSame(before, session.Route);
        }

        [Test]
        public void AFixFurtherAlongTheRoute_MovesTheProgressOn_WithoutPlanningAgain()
        {
            GoToPreview("printer");
            position.MoveTo(new PlanPose(1, 11.9, 25.5, 0)); // by the workshop
            session.StartRoute();
            Assert.AreEqual("j-vr-lab", FirstGraphNode(session.Route).Id, "Straight up the corridor to the VR lab junction.");
            Route route = session.Route;

            // Build 21, screenshot 4: fixed by the office door, four legs on. The old search looked at
            // three legs round the next node, found the route 3.7 m away and neither moved on nor rerouted.
            session.FixPosition();
            position.SetFound(new PlanPose(1, 6.0, 4.6, 0));

            Assert.AreSame(route, session.Route, "On the route: no new plan.");
            Assert.AreEqual("n-printer", session.Route.Nodes[session.NextNodeIndex].Id, "The progress caught up with the user.");
        }

        [Test]
        public void FoundAwayFromTheRouteOnTheNewFloor_PlansAgain()
        {
            GoToPreview("cable-drawer");
            session.SetAvoidStairs(true);
            session.StartRoute();
            WalkRoute();
            session.ConfirmFloor(2);
            Route before = session.Route;

            position.SetFound(new PlanPose(2, 20.0, 8.2, 270)); // by the stairs, not at the lift

            Assert.AreNotSame(before, session.Route);
            Assert.AreEqual(1, log.Count("route", "found away from the route on the new floor"));
            Assert.AreEqual(2, session.Route.Start.Floor);
        }

        [Test]
        public void ANewFixWhilePreviewing_PlansTheRouteFromThere()
        {
            GoToPreview("workshop");
            var before = session.Route;
            Assert.AreEqual("j-workshop", FirstGraphNode(before).Id);
            Assert.AreEqual(Route.UserNodeId, before.Start.Id, "Build 22: the route itself starts at the user.");

            // "Fix position" by the printer: the route is planned again from there (build 20: it kept
            // starting where the old position was).
            position.SetFound(new PlanPose(1, 6.0, 4.0, 0));
            Assert.AreNotSame(before, session.Route, "A new fix plans the route again.");
            Assert.AreNotEqual("j-workshop", FirstGraphNode(session.Route).Id);

            // A step does not; walking away while previewing does.
            var afterFix = session.Route;
            position.MoveTo(new PlanPose(1, 6.3, 4.5, 0));
            Assert.AreSame(afterFix, session.Route);
            position.MoveTo(new PlanPose(1, 11.9, 24.0, 0));
            Assert.AreNotSame(afterFix, session.Route);
        }

        [Test]
        public void ACutCorner_StillMovesTheProgressOn()
        {
            GoToPreview("cable-drawer");
            session.SetAvoidStairs(true);
            session.StartRoute();
            WalkRoute();
            Assert.IsTrue(session.AwaitingFloorChange);
            session.ConfirmFloor(2);
            position.SetFound(new PlanPose(2, 11.9, 32.0, 180));
            int atKitchen = session.NextNodeIndex;
            Assert.AreEqual("j-kitchen", session.Route.Nodes[atKitchen].Id, "Found 1 m from the lift on the new floor: the lift counts as passed (build 22).");

            // Three metres past the kitchen junction, never within the arrival radius of its node.
            position.MoveTo(new PlanPose(2, 11.9, 24.0, 180));
            Assert.AreEqual(atKitchen + 1, session.NextNodeIndex, "The node walked past counts as reached.");
        }

        [Test]
        public void TheBarometer_ConfirmsTheFloor_AfterTheStairs()
        {
            GoToPreview("cable-drawer");
            altimeter.Hold(0, 5);
            session.StartRoute();
            WalkRoute();
            Assert.IsTrue(session.AwaitingFloorChange);
            Assert.AreEqual(2, session.NextFloor);

            altimeter.Ride(0, 4.1, 12);
            Assert.IsTrue(session.AwaitingFloorChange, "Not while still climbing.");
            altimeter.Hold(4.1, 4);
            Assert.IsFalse(session.AwaitingFloorChange, "Arrived: the floor is confirmed without a tap.");
            Assert.AreEqual(2, session.UserFloor);
            Assert.AreEqual(2, position.LocatingFloor, "The new floor's maps are tried.");
            Assert.AreEqual("1", session.Screen);
        }

        [Test]
        public void ALiftRideOverTwoFloors_WaitsForTheLastFloor_NotAStopInBetween()
        {
            venue = ThreeFloors();
            session = new AppSession(new FakeDirectory(venue), new FakeRepository(venue), position, search, attitude, log, clock, study, null, altimeter);
            Run(session.StartAsync());
            Run(session.DownloadAsync("three-floors"));
            position.SetFound(new PlanPose(1, 0, 0, 0));
            altimeter.Hold(0, 5);
            session.PickNamedPlace("top");
            session.StartRoute();

            // In front of the lift doors, 2 m from the car's node: the lift counts as reached.
            position.MoveTo(new PlanPose(1, 10, 0, 90));
            Assert.IsTrue(session.AwaitingFloorChange);
            Assert.AreEqual(3, session.NextFloor, "The ride goes to floor 3, not to floor 2's node on the way.");
            Assert.AreEqual(NodeKind.Lift, session.Route.Nodes[session.NextNodeIndex - 1].Kind, "Screen E names the lift.");

            altimeter.Ride(0, 4, 8);
            altimeter.Hold(4, 5); // someone pressed 2
            Assert.IsTrue(session.AwaitingFloorChange, "A stop on floor 2 is not the arrival.");
            altimeter.Ride(4, 8, 8);
            altimeter.Hold(8, 4);
            Assert.IsFalse(session.AwaitingFloorChange);
            Assert.AreEqual(3, session.UserFloor);
            Assert.AreEqual(3, position.LocatingFloor);
        }

        [Test]
        public void WithoutABarometer_TheUserConfirmsTheFloor()
        {
            altimeter.Available = false;
            GoToPreview("cable-drawer");
            session.StartRoute();
            WalkRoute();
            Assert.IsFalse(session.DetectsFloorChanges);
            session.ConfirmFloor(2);
            Assert.AreEqual(2, session.UserFloor);
        }

        [Test]
        public void ALiftRideOverTwoFloors_BeforeReachingTheLiftNode_IgnoresIntermediateStop()
        {
            venue = ThreeFloors();
            session = new AppSession(new FakeDirectory(venue), new FakeRepository(venue), position, search, attitude, log, clock, study, null, altimeter);
            Run(session.StartAsync());
            Run(session.DownloadAsync("three-floors"));
            position.SetFound(new PlanPose(1, 0, 0, 0));
            altimeter.Hold(0, 5);
            session.PickNamedPlace("top");
            session.StartRoute();

            // Tracking lost before reaching the lift doors, so AwaitingFloorChange is still false.
            position.SetLost();
            Assert.IsFalse(session.AwaitingFloorChange);

            // Lift halts at floor 2 on the way to floor 3: must not switch to floor 2.
            altimeter.Ride(0, 4, 8);
            altimeter.Hold(4, 5);
            Assert.AreEqual(1, session.UserFloor, "Intermediate floor stop must be ignored.");
            Assert.IsFalse(session.Relocating);

            // Lift continues to floor 3: jumps ahead and confirms floor 3.
            altimeter.Ride(4, 8, 8);
            altimeter.Hold(8, 4);
            Assert.AreEqual(3, session.UserFloor);
            Assert.AreEqual(3, position.LocatingFloor);
            Assert.IsTrue(session.Relocating);
        }

        [Test]
        public void SetViewInteraction_SameValue_DoesNotNotifyAgain()
        {
            GoToPreview("workshop");
            int changes = 0;
            session.Changed += () => changes++;

            session.SetViewInteraction(true);
            session.SetViewInteraction(true);
            session.SetViewInteraction(false);
            session.SetViewInteraction(false);

            Assert.AreEqual(2, changes);
        }

        [Test]
        public void Dispose_UnsubscribesFromPorts()
        {
            GoToPreview("workshop");
            int changes = 0;
            session.Changed += () => changes++;

            session.Dispose();
            position.MoveTo(new PlanPose(1, 20, 20, 0));
            position.CameraDenied = true;
            altimeter.Hold(0, 5);

            Assert.AreEqual(0, changes);
        }

        [Test]
        public void CameraDenied_Forces2DMap_EvenWhenPhoneIsRaised()
        {
            GoToPreview("cable-drawer");
            session.StartRoute();
            TiltTo(80);
            Assert.AreEqual("A", session.Screen);

            position.CameraDenied = true;
            Assert.IsFalse(session.ArAvailable);
            Assert.AreEqual("B", session.Screen, "Turning off camera access falls back from AR to the 2D map.");

            TiltTo(10);
            TiltTo(80);
            Assert.AreEqual("B", session.Screen, "Raising the phone never opens AR while camera access is off.");

            position.CameraDenied = false;
            Assert.IsTrue(session.ArAvailable);
            TiltTo(80);
            Assert.AreEqual("A", session.Screen);
        }

        [Test]
        public void ChooseOnMap_ReturnsToAskOnClose_AndRestoresMapAfterPreviewBack()
        {
            GoToAsking();
            session.ChoosePlaceOnMap();
            Assert.AreEqual("4", session.Screen);
            Assert.IsTrue(session.PlacesOnMap);

            session.HidePlacesOnMap();
            Assert.AreEqual(SessionState.Asking, session.State, "Closing Screen 6 returns directly to Screen 2.");
            Assert.IsFalse(session.PlacesOnMap);

            session.ChoosePlaceOnMap();
            session.PickPlace("printer");
            Assert.AreEqual(SessionState.Previewing, session.State);
            Assert.IsFalse(session.PlacesOnMap);

            session.BackFromPreview();
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.IsTrue(session.PlacesOnMap, "Back from Preview restores the map view when the place was picked from a pin.");

            // Contrast: ShowPlacesOnMap (4d) from search results returns to the list on HidePlacesOnMap.
            session.HidePlacesOnMap();
            Assert.AreEqual(SessionState.Asking, session.State);
            search.Answers.Enqueue(SearchAnswer.Found(new[] { new Suggestion("printer", "Floor 1") }));
            Run(session.AskAsync("printer"));
            session.ShowPlacesOnMap();
            Assert.IsTrue(session.PlacesOnMap);
            session.HidePlacesOnMap();
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.IsFalse(session.PlacesOnMap);
        }

        [Test]
        public void BrowsePlaces_MarksCatalogueBrowse_AndRefineReturnsToAsk()
        {
            GoToAsking();
            session.BrowsePlaces();
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.IsTrue(session.BrowsedCatalogue);

            Run(session.RefineAsync());
            Assert.AreEqual(SessionState.Asking, session.State);
            Assert.IsFalse(session.BrowsedCatalogue);
            Assert.AreEqual(0, search.Requests.Count, "Refining after BrowsePlaces must not search the literal browse heading.");
        }

        [Test]
        public void ShowStepFreePlaces_OnScreen5b_OffersStepFreeAlternatives()
        {
            GoToPreview("colour-printer");
            session.SetAvoidStairs(true);
            Assert.IsNull(session.Route, "Screen 5b: colour-printer has two steps.");

            session.ShowStepFreePlaces();
            Assert.AreEqual(SessionState.ChoosingPlace, session.State);
            Assert.IsTrue(session.BrowsedCatalogue);
            Assert.AreEqual(1, session.Suggestions.Count);
            Assert.AreEqual("printer", session.Suggestions[0].PlaceId, "Only the step-free printer is offered.");
        }

        /// <summary>Three floors and one lift: start on floor 1, "top" on floor 3.</summary>
        private static VenuePackage ThreeFloors()
        {
            var manifest = new VenueManifest(
                "three-floors", "Three floors", "0.1.0", "1.0.0",
                new[] { new FloorInfo(1, "Floor 1"), new FloorInfo(2, "Floor 2"), new FloorInfo(3, "Floor 3") },
                new[] { new AreaInfo("a1", 1, "Floor 1"), new AreaInfo("a2", 2, "Floor 2"), new AreaInfo("a3", 3, "Floor 3") },
                "a1",
                new[] { new PackageFile("catalogue.json", 1, "x"), new PackageFile("graph.json", 1, "x") });
            var places = new[] { new Place("top", PlaceKind.Space, "Top room", "room", floor: 3, approachNodeId: "n-top") };
            var nodes = new[]
            {
                new GraphNode("n-start", NodeKind.Junction, 1, 0, 0),
                new GraphNode("a-lift-1", NodeKind.Junction, 1, 8, 0),
                new GraphNode("lift-1", NodeKind.Lift, 1, 12, 0),
                new GraphNode("lift-2", NodeKind.Lift, 2, 12, 0),
                new GraphNode("lift-3", NodeKind.Lift, 3, 12, 0),
                new GraphNode("a-lift-3", NodeKind.Junction, 3, 8, 0),
                new GraphNode("n-top", NodeKind.Door, 3, 0, 0),
            };
            var edges = new[]
            {
                new GraphEdge("n-start", "a-lift-1", EdgeKind.Corridor, true),
                new GraphEdge("a-lift-1", "lift-1", EdgeKind.Corridor, true),
                new GraphEdge("lift-1", "lift-2", EdgeKind.Lift, true),
                new GraphEdge("lift-2", "lift-3", EdgeKind.Lift, true),
                new GraphEdge("lift-3", "a-lift-3", EdgeKind.Corridor, true),
                new GraphEdge("a-lift-3", "n-top", EdgeKind.Corridor, true),
            };
            return new VenuePackage(manifest, places, new RouteGraph(nodes, edges));
        }
    }
}
