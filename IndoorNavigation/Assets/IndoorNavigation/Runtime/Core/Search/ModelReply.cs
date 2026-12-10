using System;
using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Ports;

namespace IndoorNavigation.Core.Search
{
    /// <summary>One answer option of a question, as the model wrote it.</summary>
    public sealed class ModelOption
    {
        public string Label;
        public List<string> Places = new List<string>();
    }

    /// <summary>One suggested place, as the model wrote it, with the fact IDs it cited.</summary>
    public sealed class ModelPick
    {
        public string Place;
        public List<string> Facts = new List<string>();
    }

    /// <summary>
    /// The model's structured answer, read from its JSON by the adapter. The fields follow the schema
    /// the adapter gives the model (decision record 20); guided generation keeps the shape, and
    /// <see cref="ToAnswer"/> still checks every ID against the catalogue, as the architecture's step
    /// "IDs that are not in the catalogue are dropped" asks.
    /// </summary>
    public sealed class ModelReply
    {
        public const string Suggest = "suggest";
        public const string Ask = "ask";
        public const string None = "none";

        /// <summary>At most this many suggestions (screen 4) and options (screen 3, besides "Not sure").</summary>
        public const int MaxSuggestions = 3;
        public const int MaxOptions = 3;

        public string Need;
        public string Decision;
        public string Question;
        public string QuestionReason;
        public List<ModelOption> Options = new List<ModelOption>();
        public List<ModelPick> Suggestions = new List<ModelPick>();
        public List<string> TryInstead = new List<string>();

        /// <summary>Build 33: the places the model said could fit, before it decided (only when a question was allowed).</summary>
        public List<string> Candidates = new List<string>();

        /// <summary>
        /// The answer the screens show:
        /// - suggestions keep only catalogue places, each once, with only its own cited facts (the
        ///   place's first fact when none valid was cited);
        /// - a question needs at least two answers that lead to different places, else its places
        ///   become suggestions ("ask only when it matters");
        /// - no question when <paramref name="allowQuestion"/> is false (the visitor already answered one);
        /// - no valid place gives no match, with the try-instead words.
        /// </summary>
        public SearchAnswer ToAnswer(CatalogueFacts facts, bool allowQuestion, string noMatchText)
        {
            string need = Clean(Need);
            if (Decision == Ask && allowQuestion)
            {
                var labels = new List<string>();
                var leads = new List<IReadOnlyList<string>>();
                foreach (ModelOption option in Options ?? new List<ModelOption>())
                {
                    string label = Clean(option?.Label);
                    List<string> places = ValidPlaces(option?.Places, facts);
                    if (label == null || places.Count == 0 || labels.Contains(label, StringComparer.OrdinalIgnoreCase)) continue;
                    labels.Add(label);
                    leads.Add(places);
                    if (labels.Count == MaxOptions) break;
                }

                bool different = leads.Select(l => string.Join("|", l.OrderBy(x => x, StringComparer.Ordinal))).Distinct().Count() > 1;
                if (labels.Count >= 2 && different && Clean(Question) != null)
                {
                    return SearchAnswer.Question(Clean(Question), Clean(QuestionReason), labels, leads, need);
                }

                // Not a real choice: show the places the answers would have led to.
                var fromOptions = new List<ModelPick>();
                foreach (IReadOnlyList<string> lead in leads)
                    foreach (string place in lead) fromOptions.Add(new ModelPick { Place = place });
                List<Suggestion> merged = Picks(fromOptions.Concat(Suggestions ?? new List<ModelPick>()), facts);
                if (merged.Count > 0) return SearchAnswer.Found(merged, need);
            }

            if (Decision != None)
            {
                List<Suggestion> suggestions = Picks(Suggestions, facts);
                if (suggestions.Count > 0) return SearchAnswer.Found(suggestions, need);
            }

            var tryInstead = new List<string>();
            foreach (string t in TryInstead ?? new List<string>())
            {
                string c = Clean(t);
                if (c != null && c.Length <= 40 && !tryInstead.Contains(c, StringComparer.OrdinalIgnoreCase)) tryInstead.Add(c);
                if (tryInstead.Count == 2) break;
            }

            return SearchAnswer.NoMatch(noMatchText, tryInstead, need);
        }

        /// <summary>Suggestions for the places of a question's answers, all of them ("Not sure, show both").</summary>
        public static SearchAnswer AllOptions(SearchAnswer question, CatalogueFacts facts)
        {
            var picks = new List<ModelPick>();
            foreach (IReadOnlyList<string> lead in question.OptionPlaces)
                foreach (string place in lead) picks.Add(new ModelPick { Place = place });
            List<Suggestion> suggestions = Picks(picks, facts, int.MaxValue);
            return suggestions.Count > 0 ? SearchAnswer.Found(suggestions, question.Need) : SearchAnswer.NoMatch(null, null, question.Need);
        }

        private static List<Suggestion> Picks(IEnumerable<ModelPick> picks, CatalogueFacts facts, int max = MaxSuggestions)
        {
            var result = new List<Suggestion>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ModelPick pick in picks ?? Enumerable.Empty<ModelPick>())
            {
                string id = Clean(pick?.Place);
                if (id == null || !facts.HasPlace(id) || !seen.Add(id)) continue;
                var cited = new List<string>();
                foreach (string factId in pick.Facts ?? new List<string>())
                {
                    if (facts.TryFact(Clean(factId), id, out SearchFact fact) && !cited.Contains(fact.Text)) cited.Add(fact.Text);
                    if (cited.Count == 2) break;
                }

                if (cited.Count == 0)
                {
                    IReadOnlyList<SearchFact> own = facts.FactsOf(id);
                    if (own.Count > 0) cited.Add(own[0].Text);
                }

                result.Add(new Suggestion(id, null, cited));
                if (result.Count == max) break;
            }

            return result;
        }

        private static List<string> ValidPlaces(IEnumerable<string> ids, CatalogueFacts facts)
        {
            var result = new List<string>();
            foreach (string raw in ids ?? Enumerable.Empty<string>())
            {
                string id = Clean(raw);
                if (id != null && facts.HasPlace(id) && !result.Contains(id)) result.Add(id);
            }

            return result;
        }

        private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
