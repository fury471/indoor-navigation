using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Session
{
    /// <summary>What screen V3 is doing (build 24).</summary>
    public enum DownloadStage
    {
        /// <summary>Asking the directory for the newest version.</summary>
        Checking,

        /// <summary>Downloading a newer version than the phone has.</summary>
        Downloading,

        /// <summary>Reading and checking the package on the phone.</summary>
        Opening,
    }

    /// <summary>Whether a building's package is on this phone, for V1 and V2 (build 24).</summary>
    public enum VenueOnPhone
    {
        NotOnPhone,
        UpToDate,
        UpdateAvailable,
    }

    public enum PartState
    {
        Waiting,
        Working,
        Done,
    }

    /// <summary>One row of V3's parts list (blueprint p. 3 and the glossary's "Parts list").</summary>
    public readonly struct DownloadPart
    {
        public DownloadPart(string name, PartState state)
        {
            Name = name;
            State = state;
        }

        public string Name { get; }
        public PartState State { get; }
    }

    /// <summary>
    /// V3's parts list, from the manifest and the download's progress. The repository reports progress
    /// over the files' bytes in the manifest's order (<see cref="Ports.IVenueRepository.InstallAsync"/>), so a
    /// part is done once the progress has passed the bytes of its last file. The building information
    /// (the manifest) is done once the update check has it; the final check of every file is done when
    /// the package has been loaded and validated.
    /// </summary>
    public static class DownloadParts
    {
        public const string Information = "Building information";
        /// <summary>The floors' plan files: the 2D maps, and the 3D miniature that is built from them (screen D).</summary>
        public const string Plans = "Floor plans and 3D model";
        public const string PlacesAndRoutes = "Places and routes";
        public const string FinalCheck = "Every file checked";

        /// <summary>The part a package file belongs to.</summary>
        public static string PartOf(string path)
        {
            string name = path ?? "";
            if (name.StartsWith("floor-", StringComparison.OrdinalIgnoreCase)) return Plans;
            return PlacesAndRoutes; // the catalogue, the route graph and anything else the package carries
        }

        public static IReadOnlyList<DownloadPart> Of(VenueManifest manifest, DownloadStage stage, bool downloaded, double progress, bool ready)
        {
            var parts = new List<DownloadPart>();
            bool haveManifest = manifest != null;
            parts.Add(new DownloadPart(Information, haveManifest ? PartState.Done : PartState.Working));

            // Where each part's bytes start and end, in the manifest's order.
            var starts = new Dictionary<string, long>();
            var ends = new Dictionary<string, long>();
            long total = 0;
            if (haveManifest)
            {
                foreach (PackageFile file in manifest.Files)
                {
                    string part = PartOf(file.Path);
                    if (!starts.ContainsKey(part)) starts[part] = total;
                    total += Math.Max(0, file.Bytes);
                    ends[part] = total;
                }
            }

            double arrived = progress * total;
            foreach (string part in new[] { Plans, PlacesAndRoutes })
            {
                PartState state;
                if (!haveManifest) state = PartState.Waiting;
                else if (!downloaded || stage == DownloadStage.Opening || !ends.ContainsKey(part)) state = PartState.Done; // on the phone, or all arrived
                else if (arrived >= ends[part]) state = PartState.Done;
                else if (arrived >= starts[part] && stage == DownloadStage.Downloading) state = PartState.Working;
                else state = PartState.Waiting;
                parts.Add(new DownloadPart(part, state));
            }

            parts.Add(new DownloadPart(FinalCheck, ready ? PartState.Done : stage == DownloadStage.Opening ? PartState.Working : PartState.Waiting));
            return parts;
        }
    }
}
