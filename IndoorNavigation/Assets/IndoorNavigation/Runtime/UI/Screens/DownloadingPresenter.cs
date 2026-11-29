using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// V3 · Getting the building ready, and V3b · Download didn't finish (blueprint p. 3). Build 24: the
    /// progress card says what is happening now (checking for an update, downloading one, or opening the
    /// building already on the phone), so a building chosen again no longer reads "Downloading 0 %"; the
    /// parts list ticks off each part as it arrives (<see cref="AppSession.DownloadPartsList"/>).
    /// </summary>
    public sealed class DownloadingPresenter : ScreenPresenter
    {
        private readonly Label heading;
        private readonly Label venue;
        private readonly Label percent;
        private readonly Label percentValue;
        private readonly VisualElement fill;
        private readonly VisualElement progressCard;
        private readonly VisualElement parts;
        private readonly Label partsNote;
        private readonly VisualElement errorCard;
        private readonly Label error;
        private readonly Label tip;
        private readonly VisualElement cameraNote;
        private readonly Label footerNote;
        private readonly Button retry;
        private readonly Button cancel;
        private readonly Button useSaved;
        private readonly List<PartMark> marks = new List<PartMark>();
        private readonly List<VisualElement> partRows = new List<VisualElement>();

        public DownloadingPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            heading = Find<Label>("heading");
            venue = Find<Label>("venue");
            percent = Find<Label>("percent");
            percentValue = Find<Label>("percent-value");
            fill = Find<VisualElement>("progress-fill");
            progressCard = Find<VisualElement>("progress-card");
            parts = Find<VisualElement>("parts");
            partsNote = Find<Label>("parts-note");
            errorCard = Find<VisualElement>("error-card");
            error = Find<Label>("error");
            tip = Find<Label>("tip");
            cameraNote = Find<VisualElement>("camera-note");
            footerNote = Find<Label>("footer-note");
            Find<VisualElement>("error-icon").Add(new NavigationIcon("no-signal", NavigationIcon.Warning));
            var camera = new NavigationIcon("camera", NavigationIcon.Muted);
            camera.AddToClassList("camera-note-icon");
            cameraNote.Insert(0, camera);
            tip.parent.Insert(0, new NavigationIcon("info", NavigationIcon.Muted));
            retry = Find<Button>("retry");
            retry.clicked += () => RunAsync(Session.RetryDownloadAsync());
            cancel = Find<Button>("cancel");
            cancel.clicked += () => RunAsync(Session.CancelDownloadAsync());
            useSaved = new Button(() => RunAsync(Session.UseSavedVersionAsync())) { name = "use-saved", text = "Use the saved version" };
            useSaved.AddToClassList("button");
            retry.parent.Insert(retry.parent.IndexOf(retry) + 1, useSaved);
        }

        public override void Render()
        {
            bool failed = Session.DownloadError != null;
            venue.text = SelectedName();
            heading.text = failed ? "" : "Getting the building ready";
            SetVisible(heading, !failed);

            double progress = Session.DownloadProgress;
            switch (Session.DownloadStage)
            {
                case DownloadStage.Checking:
                    percent.text = "Checking for updates";
                    percentValue.text = "";
                    fill.style.width = Length.Percent(4);
                    break;
                case DownloadStage.Downloading:
                    percent.text = "Downloading map data";
                    percentValue.text = (progress * 100).ToString("F0", CultureInfo.InvariantCulture) + "%";
                    fill.style.width = Length.Percent((float)(progress * 100));
                    break;
                default:
                    percent.text = Session.Downloading ? "Opening the new version" : "Opening the building on this phone";
                    percentValue.text = "";
                    fill.style.width = Length.Percent(100);
                    break;
            }

            RenderParts();
            error.text = Session.DownloadError ?? "";
            tip.text = "Check that Wi-Fi or mobile data is on, then try again.";
            footerNote.text = "Next, the app asks to use the camera so it can find where you are.";
            SetVisible(progressCard, !failed);
            SetVisible(parts, !failed);
            SetVisible(partsNote, !failed);
            SetVisible(errorCard, failed);
            SetVisible(cameraNote, !failed);
            SetVisible(retry, failed);
            // V3b: the version already on the phone, when there is one and the failure came before loading it.
            SetVisible(useSaved, failed && Session.SavedVersion != null);
            useSaved.text = Session.SavedVersion == null ? "Use the saved version" : "Use the saved version (" + Session.SavedVersion + ")";
            cancel.text = failed ? "Choose another building" : "Cancel";
        }

        /// <summary>One row per part, built once; later renders only change the marks.</summary>
        private void RenderParts()
        {
            IReadOnlyList<DownloadPart> list = Session.DownloadPartsList;
            if (partRows.Count != list.Count)
            {
                parts.Clear();
                marks.Clear();
                partRows.Clear();
                foreach (DownloadPart part in list)
                {
                    var mark = new PartMark();
                    VisualElement row = ListRows.Info(parts, mark, part.Name, null);
                    row.AddToClassList("list-row--plain");
                    marks.Add(mark);
                    partRows.Add(row);
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                marks[i].State = list[i].State;
                partRows[i].EnableInClassList("part-row--waiting", list[i].State == PartState.Waiting);
            }
        }

        private string SelectedName()
        {
            foreach (VenueSummary summary in Session.Venues)
            {
                if (summary.Id == Session.SelectedVenueId)
                {
                    string version = Session.InstalledVersion(summary.Id);
                    return summary.Name + (summary.LatestVersion == null ? "" : " · version " + summary.LatestVersion)
                        + (version != null && version != summary.LatestVersion ? " (on this phone: " + version + ")" : "");
                }
            }

            return Session.SelectedVenueId ?? "";
        }
    }
}
