using System;
using IndoorNavigation.Core.Session;
using UnityEngine;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// G · Arrived, with photo. The photo comes from the package when the place has one
    /// (<see cref="Place.Photo"/>); otherwise the destination on the map. "Report a problem" opens H.
    /// </summary>
    public sealed class ArrivedPresenter : ScreenPresenter
    {
        private readonly Label place;
        private readonly VisualElement details;
        private readonly Label checkedOn;
        private string detailsShown;
        private readonly RouteView map = new RouteView();
        private readonly Func<string, Texture2D> loadPhoto;
        private readonly VisualElement photo;
        private readonly VisualElement mapHolder;
        private readonly ReportSheet report;
        private string photoShown;
        private Texture2D photoTexture;

        public ArrivedPresenter(VisualElement root, AppSession session, Func<string, Texture2D> photoLoader = null) : base(root, session)
        {
            loadPhoto = photoLoader;
            place = Find<Label>("place");
            details = Find<VisualElement>("details");
            checkedOn = Find<Label>("checked");
            mapHolder = Find<VisualElement>("map");
            mapHolder.Insert(0, map);
            photo = new VisualElement { name = "photo" };
            photo.AddToClassList("photo");
            mapHolder.parent.Insert(mapHolder.parent.IndexOf(mapHolder), photo);
            SetVisible(photo, false);
            report = new ReportSheet(root, session);
            Find<VisualElement>("arrived-icon").Add(new NavigationIcon("check", NavigationIcon.White));
            Button foundIt = Find<Button>("found-it");
            foundIt.clicked += Session.FoundIt;
            var reportButton = new Button(() => report.Open(Session.Destination)) { text = "Report a problem" };
            reportButton.AddToClassList("button");
            foundIt.parent.Add(reportButton);
        }

        public override void Render()
        {
            if (Session.Destination == null)
            {
                return;
            }

            place.text = Session.Destination.Name;
            RenderDetails(Session.Destination);
            checkedOn.text = Session.Destination.LastChecked == null ? "" : Wording.Checked(Session.Destination.LastChecked);
            SetVisible(checkedOn, Session.Destination.LastChecked != null);
            ShowPhoto(Session.Destination.Photo);
            if (photoTexture == null)
            {
                map.Show(Session.Venue, Session.Route, Session.Venue.FloorOf(Session.Destination),
                    Session.PositionState == PositionState.Found ? Session.Pose : Session.LastKnownPose, Session.NextNodeIndex);
            }
        }

        /// <summary>
        /// The place's details as the blueprint's icon rows (build 24): where it is, the hint for finding
        /// it there, and the description. Rebuilt only when the destination changes.
        /// </summary>
        private void RenderDetails(Place destination)
        {
            string key = destination.Id + "|" + destination.Hint + "|" + destination.Description + "|" + destination.Rules;
            if (key == detailsShown) return;
            detailsShown = key;
            details.Clear();
            int rows = 0;
            void Row(string icon, string text)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("list-row");
                row.AddToClassList("detail-row");
                if (rows++ == 0) row.AddToClassList("list-row--first");
                var mark = new NavigationIcon(icon, icon == "pin" ? NavigationIcon.Warning : NavigationIcon.Accent);
                mark.AddToClassList("detail-icon");
                row.Add(mark);
                var label = new Label(text.Trim()) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("detail-text");
                row.Add(label);
                details.Add(row);
            }

            Row("pin", Wording.Where(Session.Venue, destination));
            Row("list", destination.Hint);
            Row("info", destination.Description);
            Row("check", destination.Rules); // build 26: how to get or use it
            SetVisible(details, rows > 0);
        }

        /// <summary>The place's photo in place of the map when the package has one; the map otherwise.</summary>
        private void ShowPhoto(string path)
        {
            if (path == photoShown) return;
            photoShown = path;
            Texture2D texture = null;
            try
            {
                texture = path == null || loadPhoto == null ? null : loadPhoto(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IndoorNavigation] photo " + path + " unreadable: " + e.Message);
            }

            if (photoTexture != null) UnityEngine.Object.Destroy(photoTexture); // one photo in memory at a time
            photoTexture = texture;
            photo.style.backgroundImage = texture == null ? new StyleBackground(StyleKeyword.None) : new StyleBackground(texture);
            SetVisible(photo, texture != null);
            SetVisible(mapHolder, texture == null);
        }
    }
}
