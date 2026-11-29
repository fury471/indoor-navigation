using System;

namespace IndoorNavigation.Core.Ports
{
    /// <summary>What the world-map search is doing now (build 24, screen 1's progress bar).</summary>
    public enum LocateStage
    {
        /// <summary>No map is being tried.</summary>
        Idle,

        /// <summary>A saved map is being read and given to ARKit.</summary>
        LoadingMap,

        /// <summary>ARKit is comparing what the camera sees with the saved map.</summary>
        Matching,

        /// <summary>ARKit has matched; the app checks that the match is plausible before using it.</summary>
        Checking,
    }

    /// <summary>
    /// The search through the floor's saved maps (decision record 13): which map is tried, out of how
    /// many, and for how long it is given before the next is tried. Screen 1 draws its progress from
    /// this, so the bar shows real work, not a timer: it moves through the maps and starts again after
    /// the last, as the search does.
    /// </summary>
    public readonly struct LocateProgress
    {
        public LocateProgress(LocateStage stage, string areaId, int mapIndex, int mapCount, int round, double secondsOnMap, double dwellSeconds)
        {
            Stage = stage;
            AreaId = areaId;
            MapIndex = mapIndex;
            MapCount = mapCount;
            Round = round;
            SecondsOnMap = secondsOnMap;
            DwellSeconds = dwellSeconds;
        }

        public static LocateProgress Idle => new LocateProgress(LocateStage.Idle, null, 0, 0, 0, 0, 0);

        public LocateStage Stage { get; }

        /// <summary>The area whose map is tried now, or null.</summary>
        public string AreaId { get; }

        /// <summary>0-based position of the current map in the order they are tried.</summary>
        public int MapIndex { get; }

        /// <summary>How many saved maps the floor has; 0 when none.</summary>
        public int MapCount { get; }

        /// <summary>0 on the first pass through the maps, 1 on the second, and so on.</summary>
        public int Round { get; }

        public double SecondsOnMap { get; }

        /// <summary>How long the current map is given before the next; 0 when it is the only one and stays.</summary>
        public double DwellSeconds { get; }

        /// <summary>
        /// The bar's fill, 0 to 1: the share of the pass through the maps done so far, with the current
        /// map counted by its time against its dwell. One map that stays fills along a 20 s scale and
        /// then holds near the end. A match being checked shows almost full.
        /// </summary>
        public double Fraction
        {
            get
            {
                if (Stage == LocateStage.Idle) return 0;
                if (Stage == LocateStage.Checking) return 0.95;
                double dwell = DwellSeconds > 0 ? DwellSeconds : 20.0;
                double within = Math.Min(1.0, Math.Max(0.0, SecondsOnMap / dwell));
                int count = Math.Max(1, MapCount);
                double fraction = (Math.Min(MapIndex, count - 1) + within) / count;
                return Math.Max(0.04, Math.Min(0.9, fraction));
            }
        }
    }
}
