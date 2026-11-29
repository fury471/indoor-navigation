using IndoorNavigation.Core.Session;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// The mark in front of a part on V3 (blueprint "Parts list"): a filled teal circle with a tick when
    /// the part is done, a turning teal arc while it is worked on, a grey ring while it waits. The arc
    /// turns only while the element is on screen.
    /// </summary>
    public sealed class PartMark : VisualElement
    {
        private PartState state = PartState.Waiting;
        private float angle;
        private IVisualElementScheduledItem spin;

        public PartMark()
        {
            pickingMode = PickingMode.Ignore;
            style.width = 24;
            style.height = 24;
            style.flexShrink = 0;
            style.marginRight = 12;
            generateVisualContent += Draw;
            RegisterCallback<AttachToPanelEvent>(_ => UpdateSpin());
            RegisterCallback<DetachFromPanelEvent>(_ => spin?.Pause());
        }

        public PartState State
        {
            get => state;
            set
            {
                if (state == value) return;
                state = value;
                UpdateSpin();
                MarkDirtyRepaint();
            }
        }

        private void UpdateSpin()
        {
            if (state != PartState.Working || panel == null)
            {
                spin?.Pause();
                return;
            }

            if (spin == null) spin = schedule.Execute(() => { angle = (angle + 24f) % 360f; MarkDirtyRepaint(); }).Every(40);
            else spin.Resume();
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            var centre = new Vector2(12, 12);
            p.lineWidth = 2.4f;
            p.lineCap = LineCap.Round;
            switch (state)
            {
                case PartState.Done:
                    p.fillColor = NavigationIcon.Accent;
                    p.BeginPath();
                    p.Arc(centre, 11f, 0f, 360f);
                    p.Fill();
                    p.strokeColor = NavigationIcon.White;
                    p.BeginPath();
                    p.MoveTo(new Vector2(7.2f, 12.4f));
                    p.LineTo(new Vector2(10.6f, 15.6f));
                    p.LineTo(new Vector2(16.8f, 8.8f));
                    p.Stroke();
                    break;
                case PartState.Working:
                    p.strokeColor = new Color32(0xE3, 0xE5, 0xE8, 255);
                    p.BeginPath();
                    p.Arc(centre, 9.8f, 0f, 360f);
                    p.Stroke();
                    p.strokeColor = NavigationIcon.Accent;
                    p.BeginPath();
                    p.Arc(centre, 9.8f, angle, angle + 270f);
                    p.Stroke();
                    break;
                default:
                    p.strokeColor = new Color32(0xC9, 0xCD, 0xD3, 255);
                    p.BeginPath();
                    p.Arc(centre, 9.8f, 0f, 360f);
                    p.Stroke();
                    break;
            }
        }
    }
}
