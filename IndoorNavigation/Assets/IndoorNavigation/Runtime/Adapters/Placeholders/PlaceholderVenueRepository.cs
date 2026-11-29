using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Adapters.Data;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Adapters.Placeholders
{
    /// <summary>
    /// Pretends to download the sample package so screens V3 and V3b can be tried, then loads it
    /// from StreamingAssets. Replaced in week 4 by the real download, SHA-256 check and cache.
    /// </summary>
    public sealed class PlaceholderVenueRepository : IVenueRepository
    {
        private const int Steps = 10;
        private const int MillisecondsPerStep = 120;

        private readonly string packageFolder;
        private readonly string stateFile;
        private readonly Dictionary<string, string> installed = new Dictionary<string, string>();

        /// <summary>
        /// <paramref name="stateFile"/> keeps which version each building was "installed" at, so a later
        /// start, or choosing the building again, finds it on the phone and does not pretend to download
        /// it again (build 24). Null keeps it for this run only.
        /// </summary>
        public PlaceholderVenueRepository(string packageFolder, string stateFile = null)
        {
            this.packageFolder = packageFolder;
            this.stateFile = stateFile;
            ReadState();
        }

        private bool failNextInstall;

        /// <summary>
        /// Set by the developer panel: the next download stops halfway with an error. Arming it also
        /// forgets what this run installed, so the next download really runs; an up-to-date package
        /// would otherwise skip the download and never fail.
        /// </summary>
        public bool FailNextInstall
        {
            get => failNextInstall;
            set
            {
                failNextInstall = value;
                if (value)
                {
                    installed.Clear();
                    WriteState();
                }
            }
        }

        public string InstalledVersion(string venueId) => installed.TryGetValue(venueId, out string version) ? version : null;

        public async Task InstallAsync(VenueManifest manifest, IProgress<double> progress, CancellationToken cancel)
        {
            for (int step = 1; step <= Steps; step++)
            {
                await Task.Delay(MillisecondsPerStep, cancel);
                if (FailNextInstall && step == Steps / 2)
                {
                    FailNextInstall = false;
                    throw new IOException("The connection dropped. Nothing on your phone was changed.");
                }

                progress.Report(step / (double)Steps);
            }

            installed[manifest.VenueId] = manifest.PackageVersion;
            WriteState();
        }

        /// <summary>One "venue=version" line per building.</summary>
        private void ReadState()
        {
            if (stateFile == null || !File.Exists(stateFile)) return;
            try
            {
                foreach (string line in File.ReadAllLines(stateFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && eq < line.Length - 1) installed[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                installed.Clear(); // unreadable: behave as on a first start
            }
        }

        private void WriteState()
        {
            if (stateFile == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(stateFile));
                var lines = new List<string>();
                foreach (KeyValuePair<string, string> pair in installed) lines.Add(pair.Key + "=" + pair.Value);
                string temporary = stateFile + ".tmp";
                File.WriteAllLines(temporary, lines);
                if (File.Exists(stateFile)) File.Delete(stateFile);
                File.Move(temporary, stateFile);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Not kept: the next start downloads again, which is only slower.
            }
        }

        public async Task<VenuePackage> LoadAsync(string venueId, CancellationToken cancel)
        {
            string manifest = await File.ReadAllTextAsync(Path.Combine(packageFolder, "manifest.json"), cancel);
            string catalogue = await File.ReadAllTextAsync(Path.Combine(packageFolder, "catalogue.json"), cancel);
            string graph = await File.ReadAllTextAsync(Path.Combine(packageFolder, "graph.json"), cancel);
            var plans = new List<FloorPlan>();
            foreach (PackageFile file in VenueJsonReader.ReadManifest(manifest).Files)
            {
                if (!VenueJsonReader.IsFloorPlanFile(file.Path)) continue;
                string plan = await File.ReadAllTextAsync(Path.Combine(packageFolder, file.Path), cancel);
                plans.Add(VenueJsonReader.ReadFloorPlan(plan, file.Path));
            }

            VenuePackage package = VenueJsonReader.ReadPackage(manifest, catalogue, graph, plans);
            if (package.Id != venueId) throw new InvalidOperationException($"No sample package for '{venueId}'.");
            return package;
        }
    }
}
