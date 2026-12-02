using System;

namespace IndoorNavigation.Core.Session
{
    /// <summary>
    /// When the app may draw less often (build 29). After <see cref="IdleSeconds"/> with no touch, no
    /// change on screen and nothing moving, a 2D screen is drawn only every <see cref="IdleInterval"/>-th
    /// frame; the next touch or change draws every frame again at once. Input, the session and ARKit keep
    /// running every frame: only drawing is skipped (Unity's <c>OnDemandRendering</c> controls "rendering
    /// speed independent from all other subsystems (such as physics, input, or animation)").
    ///
    /// Busy means drawing every frame regardless: the camera feed shows, a finger moves a map, something
    /// animates, or the keyboard is up. A change that only moved the position does not count as activity,
    /// so a resting 2D map while walking still saves drawing; its dot still moves on the frames drawn.
    /// </summary>
    public sealed class IdleRenderPolicy
    {
        private double lastActivity;
        private bool started;

        public IdleRenderPolicy(double idleSeconds, int idleInterval)
        {
            if (idleSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(idleSeconds));
            IdleSeconds = idleSeconds;
            IdleInterval = Math.Max(1, idleInterval);
        }

        /// <summary>Seconds without activity before drawing slows down.</summary>
        public double IdleSeconds { get; }

        /// <summary>Drawn frames while idle: 1 in this many (1: never slows down).</summary>
        public int IdleInterval { get; }

        /// <summary>A touch, or a change on screen other than the position moving.</summary>
        public void MarkActive(double now)
        {
            lastActivity = now;
            started = true;
        }

        /// <summary>The render interval for this frame: 1 (every frame) or <see cref="IdleInterval"/>.</summary>
        public int Interval(double now, bool busy)
        {
            if (busy || !started)
            {
                MarkActive(now);
                return 1;
            }

            return IdleInterval > 1 && now - lastActivity >= IdleSeconds ? IdleInterval : 1;
        }
    }
}
