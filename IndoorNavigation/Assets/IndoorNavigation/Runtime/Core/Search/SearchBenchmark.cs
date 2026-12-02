using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Core.Ports;

namespace IndoorNavigation.Core.Search
{
    /// <summary>One request of the RQ2 test list, with the places that would be a right answer (none: no match is right).</summary>
    public sealed class SearchCase
    {
        public SearchCase(string request, IReadOnlyList<string> expected, string note = null)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Expected = expected ?? Array.Empty<string>();
            Note = note ?? "";
        }

        public string Request { get; }
        public IReadOnlyList<string> Expected { get; }
        public string Note { get; }

        /// <summary>True when the building has nothing for it, so "nothing matches" is the right answer.</summary>
        public bool ExpectsNoMatch => Expected.Count == 0;
    }

    /// <summary>How one search answered one request.</summary>
    public sealed class SearchCaseResult
    {
        public SearchCase Case { get; set; }
        public string System { get; set; }
        public SearchAnswerKind Kind { get; set; }

        /// <summary>The places offered, best first: the suggestions, or for a question, every place its answers lead to.</summary>
        public IReadOnlyList<string> Places { get; set; } = Array.Empty<string>();

        public double Seconds { get; set; }
        public bool ViaKeywords { get; set; }
        public string FallbackReason { get; set; }
        public string Need { get; set; }
        public string Error { get; set; }

        /// <summary>The first place offered is a right one (for a no-match case: nothing was offered).</summary>
        public bool Top1 => Case.ExpectsNoMatch ? Places.Count == 0 : Places.Count > 0 && Case.Expected.Contains(Places[0]);

        /// <summary>A right place is among the first three offered (for a no-match case: nothing was offered).</summary>
        public bool Top3 => Case.ExpectsNoMatch ? Places.Count == 0 : Places.Take(3).Any(Case.Expected.Contains);
    }

    /// <summary>
    /// RQ2's offline test list (build 28): the same requests go to the on-device model's search and to the
    /// keyword search, one at a time, and each answer is scored against the places the building's
    /// records hold for it. The measures are the ones search evaluation commonly reports for a short ranked
    /// list (success at 1 and at 3), with how often a question was asked, how often the model fell back to
    /// keywords, and the time to answer (decision record 22). The list is a text file in Resources/RQ2.
    /// </summary>
    public static class SearchBenchmark
    {
        /// <summary>
        /// Reads the test list: one request per line as "request | expected place IDs, comma-separated | note";
        /// an empty second field means "no match is right". Lines starting with # are comments.
        /// </summary>
        public static IReadOnlyList<SearchCase> Parse(string text)
        {
            var cases = new List<SearchCase>();
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split('|');
                string request = parts[0].Trim();
                if (request.Length == 0) continue;
                string[] expected = parts.Length > 1
                    ? parts[1].Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray()
                    : Array.Empty<string>();
                cases.Add(new SearchCase(request, expected, parts.Length > 2 ? parts[2].Trim() : ""));
            }

            return cases;
        }

        /// <summary>
        /// Runs every case through each search in turn, waiting for each answer before the next request, and
        /// reports progress as "3/24 model". A search that throws is recorded with its error, not stopped on.
        /// </summary>
        public static async Task<IReadOnlyList<SearchCaseResult>> RunAsync(
            IReadOnlyList<SearchCase> cases,
            IReadOnlyList<(string Name, Func<SearchRequest, CancellationToken, Task<SearchAnswer>> Search)> systems,
            Func<string, SearchRequest> request,
            IProgress<string> progress,
            CancellationToken cancel)
        {
            var results = new List<SearchCaseResult>();
            for (int i = 0; i < cases.Count; i++)
            {
                foreach ((string name, Func<SearchRequest, CancellationToken, Task<SearchAnswer>> search) in systems)
                {
                    cancel.ThrowIfCancellationRequested();
                    progress?.Report((i + 1).ToString(CultureInfo.InvariantCulture) + "/" + cases.Count.ToString(CultureInfo.InvariantCulture) + " " + name);
                    var result = new SearchCaseResult { Case = cases[i], System = name };
                    Stopwatch clock = Stopwatch.StartNew();
                    try
                    {
                        SearchAnswer answer = await search(request(cases[i].Request), cancel);
                        result.Kind = answer.Kind;
                        result.Places = PlacesOf(answer);
                        result.ViaKeywords = answer.ViaKeywords;
                        result.FallbackReason = answer.FallbackReason;
                        result.Need = answer.Need;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        result.Kind = SearchAnswerKind.NoMatch;
                        result.Error = e.GetType().Name + ": " + e.Message;
                    }

                    result.Seconds = clock.Elapsed.TotalSeconds;
                    results.Add(result);
                }
            }

            return results;
        }

        /// <summary>The places an answer offers: its suggestions, or every place a question's answers lead to.</summary>
        public static IReadOnlyList<string> PlacesOf(SearchAnswer answer)
        {
            if (answer == null) return Array.Empty<string>();
            if (answer.Kind == SearchAnswerKind.Suggestions) return answer.Suggestions.Select(s => s.PlaceId).ToList();
            if (answer.Kind == SearchAnswerKind.Question && answer.OptionPlaces != null)
                return answer.OptionPlaces.SelectMany(p => p).Distinct().ToList();
            return Array.Empty<string>();
        }

        /// <summary>One line per search: success at 1 and 3, questions, fallbacks and the median time.</summary>
        public static string Summary(IReadOnlyList<SearchCaseResult> results)
        {
            var text = new StringBuilder();
            foreach (IGrouping<string, SearchCaseResult> system in results.GroupBy(r => r.System))
            {
                List<SearchCaseResult> all = system.ToList();
                int n = all.Count;
                double[] times = all.Select(r => r.Seconds).OrderBy(t => t).ToArray();
                double median = n == 0 ? 0 : (n % 2 == 1 ? times[n / 2] : (times[n / 2 - 1] + times[n / 2]) / 2);
                text.Append(system.Key).Append(": top 1 ").Append(all.Count(r => r.Top1)).Append('/').Append(n)
                    .Append(", top 3 ").Append(all.Count(r => r.Top3)).Append('/').Append(n)
                    .Append(", questions ").Append(all.Count(r => r.Kind == SearchAnswerKind.Question))
                    .Append(", keyword fallbacks ").Append(all.Count(r => r.ViaKeywords))
                    .Append(", errors ").Append(all.Count(r => r.Error != null))
                    .Append(", median ").Append(median.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s\n");
            }

            return text.ToString().TrimEnd('\n');
        }

        /// <summary>The results as CSV, one row per request and search, for the RQ2 analysis.</summary>
        public static string Csv(IReadOnlyList<SearchCaseResult> results)
        {
            var csv = new StringBuilder("request,note,system,kind,places,expected,top1,top3,seconds,via_keywords,fallback_reason,need,error\n");
            foreach (SearchCaseResult r in results)
            {
                csv.Append(Cell(r.Case.Request)).Append(',').Append(Cell(r.Case.Note)).Append(',').Append(Cell(r.System)).Append(',')
                    .Append(r.Kind.ToString().ToLowerInvariant()).Append(',').Append(Cell(string.Join(" ", r.Places))).Append(',')
                    .Append(Cell(string.Join(" ", r.Case.Expected))).Append(',').Append(r.Top1 ? 1 : 0).Append(',').Append(r.Top3 ? 1 : 0).Append(',')
                    .Append(r.Seconds.ToString("0.000", CultureInfo.InvariantCulture)).Append(',').Append(r.ViaKeywords ? 1 : 0).Append(',')
                    .Append(Cell(r.FallbackReason)).Append(',').Append(Cell(r.Need)).Append(',').Append(Cell(r.Error)).Append('\n');
            }

            return csv.ToString();
        }

        private static string Cell(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.IndexOfAny(new[] { ',', '"', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
