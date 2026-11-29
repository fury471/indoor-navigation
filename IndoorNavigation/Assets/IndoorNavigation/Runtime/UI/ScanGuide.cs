using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// The positioning guide over the camera view on screen 1 (blueprint p. 3 and the glossary's
    /// "Positioning guide", build 24): four corner marks that frame what the camera should look at, and
    /// a white dot on every feature point ARKit tracks there now. The marks breathe slowly while the
    /// room is being matched, so the screen visibly works even before any dot appears. The dots come
    /// from <see cref="Points"/>, in the screen's fractions; without a source (the Editor) only the marks show.
    /// </summary>
    public sealed class ScanGuide : VisualElement
    {
        private static readonly Color Mark = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color Dot = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color DotHalo = new Color(0f, 0f, 0f, 0.18f);

        private IVisualElementScheduledItem tick;
        private float phase;
        private bool active;

        public ScanGuide()
        {
            pickingMode = PickingMode.Ignore;
            style.flexGrow = 1;
            generateVisualContent += Draw;
            RegisterCallback<AttachToPanelEvent>(_ => UpdateTick());
            RegisterCallback<DetachFromPanelEvent>(_ => tick?.Pause());
        }

        /// <summary>The feature points to draw, as (x, y) fractions of the screen from its top left; null for none.</summary>
        public Func<IReadOnlyList<Vector2>> Points { get; set; }

        /// <summary>True while the room is being matched: the marks breathe and the dots refresh ten times a second.</summary>
        public bool Active
        {
            get => active;
            set
            {
                if (active == value) return;
                active = value;
                UpdateTick();
                MarkDirtyRepaint();
            }
        }

        private void UpdateTick()
        {
            if (!active || panel == null)
            {
                tick?.Pause();
                return;
            }

            if (tick == null) tick = schedule.Execute(() => { phase += 0.1f; MarkDirtyRepaint(); }).Every(100);
            else tick.Resume();
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect area = contentRect;
            if (area.width < 40 || area.height < 40) return;
            Painter2D p = context.painter2D;

            // The frame: a square of 56 % of the narrower side, a little above the middle of the space.
            float side = Mathf.Min(area.width, area.height) * 0.56f;
            float breathe = active ? 1f + (0.025f * Mathf.Sin(phase * 2.2f)) : 1f;
            side *= breathe;
            var centre = new Vector2(area.center.x, area.y + (area.height * 0.48f));
            float half = side / 2f, arm = side * 0.2f;
            p.strokeColor = Mark;
            p.lineWidth = 4f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            foreach (Vector2 corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
            {
                Vector2 c = centre + new Vector2(corner.x * half, corner.y * half);
                p.BeginPath();
                p.MoveTo(c - new Vector2(0, corner.y * arm));
                p.LineTo(c);
                p.LineTo(c - new Vector2(corner.x * arm, 0));
                p.Stroke();
            }

            IReadOnlyList<Vector2> points = Points?.Invoke();
            if (points == null || points.Count == 0 || panel == null) return;
            Rect screen = panel.visualTree.layout;
            foreach (Vector2 f in points)
            {
                Vector2 at = this.WorldToLocal(new Vector2(f.x * screen.width, f.y * screen.height));
                if (!area.Contains(at)) continue;
                p.fillColor = DotHalo;
                p.BeginPath();
                p.Arc(at, 3.6f, 0f, 360f);
                p.Fill();
                p.fillColor = Dot;
                p.BeginPath();
                p.Arc(at, 2.4f, 0f, 360f);
                p.Fill();
            }
        }
    }
}
