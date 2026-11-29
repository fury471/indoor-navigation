using System;

namespace IndoorNavigation.Core.Session
{
    /// <summary>What a toast reports (blueprint B4, E2, F, G, H and the glossary's "Toast messages").</summary>
    public enum NoticeKind
    {
        /// <summary>B4: off the route for long enough; new directions from here.</summary>
        Rerouted,

        /// <summary>E2: found on the new floor after the stairs or the lift.</summary>
        FloorReached,

        /// <summary>F: the position is found again after it was lost.</summary>
        PositionFound,

        /// <summary>1c: the position was set on the map.</summary>
        PositionSet,

        /// <summary>G: Found it.</summary>
        FoundIt,

        /// <summary>H: the report was saved.</summary>
        ReportSaved,

        /// <summary>A, B: the view was held or released with the lock button (build 24).</summary>
        ViewHold,
    }

    /// <summary>A short message the app shows for a few seconds without asking anything (a toast).</summary>
    public readonly struct SessionNotice
    {
        /// <summary>
        /// How long a toast stays: 3 s, as the blueprint's glossary sets it ("Short message above the
        /// sheet for 3 s"). The messages are two or three words, read at a glance.
        /// </summary>
        public const double ShowSeconds = 3.0;

        /// <summary>A loss shorter than this is a tracking flicker, not worth a "position found" toast.</summary>
        public const double LostSeconds = 2.0;

        public SessionNotice(NoticeKind kind, string text, DateTime at)
        {
            Kind = kind;
            Text = text;
            At = at;
        }

        public NoticeKind Kind { get; }
        public string Text { get; }
        public DateTime At { get; }
    }
}
