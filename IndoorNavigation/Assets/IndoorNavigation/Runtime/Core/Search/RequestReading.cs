using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Search
{
    /// <summary>
    /// The model's first reading of a request (build 30, decision record 24): what the visitor needs, and
    /// the kinds of things that would meet that need. "My phone is dead" reads as "charge a phone", helped
    /// by "charger", "power adapter", "USB-C cable".
    ///
    /// Why a separate first step:
    /// - The request's words often do not name what helps. Asking a language model to write what would
    ///   answer a query, and searching with that, is query expansion by prompting (Jagerman et al. 2023;
    ///   query2doc, Wang et al. 2023).
    /// - The reading is written before any place is seen, so the building's list cannot pull it towards the
    ///   first or the best-known place.
    /// - The reading then orders the places for the second step (<see cref="PlaceRelevance"/>), so the
    ///   places that fit stand first: models use information at the start of a long context better than in
    ///   its middle (Liu et al. 2024, "Lost in the middle").
    /// </summary>
    public sealed class RequestReading
    {
        /// <summary>At most this many helpful things are used, as the reading's schema allows.</summary>
        public const int MaxHelps = 6;

        public RequestReading(string need, IEnumerable<string> helps)
        {
            Need = Clean(need);
            Helps = (helps ?? Enumerable.Empty<string>())
                .Select(Clean)
                .Where(h => h.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxHelps)
                .ToList();
        }

        /// <summary>What the visitor needs, in a few plain words ("Charge a phone"); empty when not read.</summary>
        public string Need { get; }

        /// <summary>Kinds of things or places that would meet the need ("charger", "power adapter").</summary>
        public IReadOnlyList<string> Helps { get; }

        public bool IsEmpty => Need.Length == 0 && Helps.Count == 0;

        /// <summary>The words the places are ranked by: the request's, the need's and the helpful things'.</summary>
        public IEnumerable<string> Cues(string request)
        {
            yield return request ?? "";
            yield return Need;
            foreach (string help in Helps) yield return help;
        }

        /// <summary>The lines the second step's prompt gives the model, before the places.</summary>
        public string PromptLines()
        {
            if (IsEmpty) return "";
            var text = new StringBuilder();
            if (Need.Length > 0) text.Append("What the visitor needs: ").Append(Need).Append('\n');
            if (Helps.Count > 0) text.Append("Things that would help: ").Append(string.Join(", ", Helps)).Append('\n');
            return text.ToString();
        }

        private static string Clean(string text) => (text ?? "").Trim().TrimEnd('.').Trim();
    }

    /// <summary>
    /// Orders the building's places by how many of a reading's words they share (build 30). A plain word
    /// overlap over each place's name, type, keywords and recorded facts, in either English or Swedish as
    /// the catalogue holds them; nothing about any particular place or need is written here. Places that
    /// share no word keep their catalogue order after the others, so the model still sees every place.
    /// </summary>
    public static class PlaceRelevance
    {
        // Words that say nothing about a place. English and Swedish, as the visitor may write either.
        private static readonly HashSet<string> Ignored = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "an", "the", "and", "or", "of", "to", "in", "on", "at", "for", "by", "with", "from", "is", "are", "be",
            "it", "its", "my", "me", "i", "we", "you", "your", "this", "that", "there", "here", "some", "any", "can",
            "need", "needs", "want", "where", "what", "how", "get", "find", "place", "please", "now", "do", "have", "has",
            "en", "ett", "och", "att", "jag", "min", "mitt", "var", "vad", "det", "den", "som", "har", "behöver", "vill", "på", "i", "till",
        };

        /// <summary>The places, best match first; ties and places that share no word keep catalogue order.</summary>
        public static IReadOnlyList<Place> Order(IReadOnlyList<Place> places, Func<Place, IEnumerable<string>> texts, IEnumerable<string> cues)
        {
            if (places == null) throw new ArgumentNullException(nameof(places));
            HashSet<string> wanted = Words(cues);
            if (wanted.Count == 0) return places;
            return places
                .Select((place, index) => (place, index, score: Score(Words(texts(place)), wanted)))
                .OrderByDescending(p => p.score)
                .ThenBy(p => p.index)
                .Select(p => p.place)
                .ToList();
        }

        /// <summary>How many of the wanted words a place's words contain.</summary>
        public static int Score(HashSet<string> placeWords, HashSet<string> wanted)
        {
            int score = 0;
            foreach (string word in wanted)
                if (placeWords.Contains(word)) score++;
            return score;
        }

        /// <summary>The distinct content words of some texts, lower case and with a plural "s" removed.</summary>
        public static HashSet<string> Words(IEnumerable<string> texts)
        {
            var words = new HashSet<string>(StringComparer.Ordinal);
            if (texts == null) return words;
            var word = new StringBuilder();
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                foreach (char c in text.ToLower(CultureInfo.InvariantCulture) + " ")
                {
                    if (char.IsLetterOrDigit(c))
                    {
                        word.Append(c);
                        continue;
                    }

                    Add(words, word.ToString());
                    word.Clear();
                }
            }

            return words;
        }

        private static void Add(HashSet<string> words, string word)
        {
            if (word.Length < 2 || Ignored.Contains(word)) return;
            words.Add(Stem(word));
        }

        /// <summary>A light stem: "chargers" and "charger" are one word; "glass" and "bus" stay as they are.</summary>
        private static string Stem(string word)
        {
            if (word.Length > 4 && word.EndsWith("ies", StringComparison.Ordinal)) return word.Substring(0, word.Length - 3) + "y";
            if (word.Length > 3 && word.EndsWith("s", StringComparison.Ordinal) && !word.EndsWith("ss", StringComparison.Ordinal) && !word.EndsWith("us", StringComparison.Ordinal))
                return word.Substring(0, word.Length - 1);
            return word;
        }
    }
}
