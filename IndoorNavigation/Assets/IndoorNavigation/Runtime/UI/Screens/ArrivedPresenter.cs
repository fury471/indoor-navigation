using System;
using IndoorNavigation.Core.Session;
using UnityEngine;
using IndoorNavigation.Core.Ports;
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
        private readonly Label where;
        private readonly Label hint;
        private readonly Label checkedOn;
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
            where = Find<Label>("where");
            hint = Find<Label>("hint");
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
            where.text = Wording.Where(Session.Venue, Session.Destination);
            string detail = Session.Destination.Hint ?? Session.Destination.Description ?? "";
            if (Session.Destination.Hint != null && !string.IsNullOrEmpty(Session.Destination.Description))
            {
                detail = Session.Destination.Hint + " · " + Session.Destination.Description;
            }

            hint.text = detail;
            checkedOn.text = Session.Destination.LastChecked == null ? "" : "Checked " + Session.Destination.LastChecked;
            SetVisible(hint, detail.Length > 0);
            SetVisible(checkedOn, Session.Destination.LastChecked != null);
            ShowPhoto(Session.Destination.Photo);
            map.Show(Session.Venue, Session.Route, Session.Venue.FloorOf(Session.Destination),
                Session.PositionState == PositionState.Found ? Session.Pose : Session.LastKnownPose, Session.NextNodeIndex);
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
