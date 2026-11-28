using System;
using System.Collections.Generic;

namespace IndoorNavigation.Core.Venue
{
    public sealed class FloorInfo
    {
        public FloorInfo(int number, string name)
        {
            Number = number;
            Name = name;
        }

        public int Number { get; }
        public string Name { get; }
    }

    /// <summary>
    /// A fixed point on the floor whose plan position is known, usually where a door frame meets
    /// the floor on the corridor side. Marking the same points in AR lines the area's world map
    /// up with the plan (see <c>Positioning.PlanAlignment</c>).
    /// </summary>
    public sealed class MarkerInfo
    {
        public MarkerInfo(string id, double x, double z)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A marker needs an id.", nameof(id));
            Id = id;
            X = x;
            Z = z;
        }

        public string Id { get; }

        /// <summary>Metres on the floor plan, x to the right and z down the plan.</summary>
        public double X { get; }

        public double Z { get; }
    }

    /// <summary>
    /// What the package says about one door of an area's map (package 1.6.2): the name people know
    /// it by, whether it opens into a room people may start in, and whether Fix position offers it.
    /// </summary>
    public sealed class DoorName
    {
        public DoorName(string doorId, string name, bool leadsToRoom = false, bool offer = true)
        {
            DoorId = doorId;
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            LeadsToRoom = leadsToRoom;
            Offer = offer;
        }

        /// <summary>The door's id in its area, such as "d1" (its corners are "d1-left" and "d1-right").</summary>
        public string DoorId { get; }

        /// <summary>"VR Lab", "Wide Lift"; null when the package gives none.</summary>
        public string Name { get; }

        public bool LeadsToRoom { get; }

        /// <summary>False for a door that Fix position should not offer (hard to reach, or its corners hidden).</summary>
        public bool Offer { get; }
    }

    /// <summary>A part of a floor with its own ARKit world map.</summary>
    public sealed class AreaInfo
    {
        public AreaInfo(string id, int floor, string name, IReadOnlyList<MarkerInfo> markers = null, IReadOnlyList<DoorName> doors = null)
        {
            Id = id;
            Floor = floor;
            Name = name;
            Markers = markers ?? Array.Empty<MarkerInfo>();
            Doors = doors ?? Array.Empty<DoorName>();
        }

        /// <summary>The package's names for this area's doors; empty when it names none.</summary>
        public IReadOnlyList<DoorName> Doors { get; }

        public string Id { get; }
        public int Floor { get; }
        public string Name { get; }

        /// <summary>The alignment markers of this area; empty until the area has been measured.</summary>
        public IReadOnlyList<MarkerInfo> Markers { get; }
    }

    public sealed class PackageFile
    {
        public PackageFile(string path, long bytes, string sha256)
        {
            Path = path;
            Bytes = bytes;
            Sha256 = sha256;
        }

        public string Path { get; }
        public long Bytes { get; }
        public string Sha256 { get; }
    }

    /// <summary>The manifest of one package version (decision record 4).</summary>
    public sealed class VenueManifest
    {
        public VenueManifest(
            string venueId,
            string name,
            string packageVersion,
            string schemaVersion,
            IReadOnlyList<FloorInfo> floors,
            IReadOnlyList<AreaInfo> areas,
            string startAreaId,
            IReadOnlyList<PackageFile> files)
        {
            VenueId = venueId;
            Name = name;
            PackageVersion = packageVersion;
            SchemaVersion = schemaVersion;
            Floors = floors ?? Array.Empty<FloorInfo>();
            Areas = areas ?? Array.Empty<AreaInfo>();
            StartAreaId = startAreaId;
            Files = files ?? Array.Empty<PackageFile>();
        }

        public string VenueId { get; }
        public string Name { get; }
        public string PackageVersion { get; }
        public string SchemaVersion { get; }
        public IReadOnlyList<FloorInfo> Floors { get; }
        public IReadOnlyList<AreaInfo> Areas { get; }
        public string StartAreaId { get; }
        public IReadOnlyList<PackageFile> Files { get; }
    }

    public enum VenueStatus { Available, ComingSoon, NotAvailable }

    /// <summary>One row of the building directory (screen V1).</summary>
    public sealed class VenueSummary
    {
        public VenueSummary(string id, string name, VenueStatus status, string latestVersion, long downloadBytes, string coverage)
        {
            Id = id;
            Name = name;
            Status = status;
            LatestVersion = latestVersion;
            DownloadBytes = downloadBytes;
            Coverage = coverage;
        }

        public string Id { get; }
        public string Name { get; }
        public VenueStatus Status { get; }
        public string LatestVersion { get; }
        public long DownloadBytes { get; }

        /// <summary>What is mapped, such as "Floors 1–2, part of the building".</summary>
        public string Coverage { get; }
    }
}
