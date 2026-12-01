using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace IndoorNavigation.Core.Ports
{
    /// <summary>What the user asked for, and their answer to a clarifying question if there was one.</summary>
    public sealed class SearchRequest
    {
        public SearchRequest(string venueId, string packageVersion, string text, string answer, bool avoidStairs, bool widen = false)
        {
            VenueId = venueId;
            PackageVersion = packageVersion;
            Text = text;
            Answer = answer;
            AvoidStairs = avoidStairs;
            Widen = widen;
        }

        public string VenueId { get; }
        public string PackageVersion { get; }
        public string Text { get; }
        public string Answer { get; }
        public bool AvoidStairs { get; }

        /// <summary>
        /// Build 26, screen 4's need chip removed: show every place that could fit the words, not only
        /// the most likely need, and ask nothing (the glossary: "Remove it to widen the search").
        /// </summary>
        public bool Widen { get; }
    }

    public sealed class Suggestion
    {
        public Suggestion(string placeId, string reason, IReadOnlyList<string> facts = null)
        {
            PlaceId = placeId;
            Facts = facts ?? Array.Empty<string>();
            Reason = !string.IsNullOrWhiteSpace(reason) ? reason : string.Join(" · ", Facts);
        }

        public string PlaceId { get; }

        /// <summary>A one-line reason taken from the recorded facts (Amershi et al. 2019, G11).</summary>
        public string Reason { get; }

        /// <summary>
        /// The recorded facts the match rests on, word for word from the catalogue (build 26, screen 4's
        /// tick lines and the glossary's "Show why": every suggestion lists the recorded facts it
        /// matches). Empty when the search gave only a reason.
        /// </summary>
        public IReadOnlyList<string> Facts { get; }
    }

    public enum SearchAnswerKind { Question, Suggestions, NoMatch }

    /// <summary>
    /// A clarifying question, up to three ranked suggestions, or no match (screens 3, 4 and 4b).
    /// Build 26 adds what the blueprint shows around them: the need as the app understood it (4's
    /// "Looking for" chip), the question's one-line reason (3), the places each answer leads to, other
    /// searches to try (4b), and whether keyword search answered instead of the model (the banner).
    /// </summary>
    public sealed class SearchAnswer
    {
        private SearchAnswer(SearchAnswerKind kind, string text, IReadOnlyList<string> options, IReadOnlyList<Suggestion> suggestions)
        {
            Kind = kind;
            Text = text;
            Options = options ?? Array.Empty<string>();
            Suggestions = suggestions ?? Array.Empty<Suggestion>();
        }

        public SearchAnswerKind Kind { get; }

        /// <summary>The question, or the no-match message.</summary>
        public string Text { get; }

        /// <summary>Two to four answer options for a question.</summary>
        public IReadOnlyList<string> Options { get; }

        public IReadOnlyList<Suggestion> Suggestions { get; }

        /// <summary>What the person needs, in a few words ("Print a document"), or null.</summary>
        public string Need { get; private set; }

        /// <summary>For a question: why it is asked, in one line ("This building has both."), or null.</summary>
        public string QuestionReason { get; private set; }

        /// <summary>For a question: the place IDs each option leads to, in the order of <see cref="Options"/>.</summary>
        public IReadOnlyList<IReadOnlyList<string>> OptionPlaces { get; private set; } = Array.Empty<IReadOnlyList<string>>();

        /// <summary>For no match: other short searches the building can answer (4b's "You could try").</summary>
        public IReadOnlyList<string> TryInstead { get; private set; } = Array.Empty<string>();

        /// <summary>True when keyword search answered because the language model could not (the keyword banner).</summary>
        public bool ViaKeywords { get; private set; }

        /// <summary>Why keyword search answered instead ("timeout", "unavailable: …"), for the session log.</summary>
        public string FallbackReason { get; private set; }

        public static SearchAnswer Question(string question, IReadOnlyList<string> options) =>
            new SearchAnswer(SearchAnswerKind.Question, question, options, null);

        public static SearchAnswer Question(string question, string reason, IReadOnlyList<string> options, IReadOnlyList<IReadOnlyList<string>> optionPlaces, string need) =>
            new SearchAnswer(SearchAnswerKind.Question, question, options, null)
            {
                QuestionReason = Clean(reason),
                OptionPlaces = optionPlaces ?? Array.Empty<IReadOnlyList<string>>(),
                Need = Clean(need),
            };

        public static SearchAnswer Found(IReadOnlyList<Suggestion> suggestions) =>
            new SearchAnswer(SearchAnswerKind.Suggestions, null, null, suggestions);

        public static SearchAnswer Found(IReadOnlyList<Suggestion> suggestions, string need) =>
            new SearchAnswer(SearchAnswerKind.Suggestions, null, null, suggestions) { Need = Clean(need) };

        public static SearchAnswer NoMatch(string message) =>
            new SearchAnswer(SearchAnswerKind.NoMatch, message, null, null);

        public static SearchAnswer NoMatch(string message, IReadOnlyList<string> tryInstead, string need) =>
            new SearchAnswer(SearchAnswerKind.NoMatch, message, null, null)
            {
                TryInstead = tryInstead ?? Array.Empty<string>(),
                Need = Clean(need),
            };

        /// <summary>The same answer, marked as coming from keyword search because the model could not answer.</summary>
        public SearchAnswer FromKeywords(string reason)
        {
            var copy = new SearchAnswer(Kind, Text, Options, Suggestions)
            {
                Need = Need,
                QuestionReason = QuestionReason,
                OptionPlaces = OptionPlaces,
                TryInstead = TryInstead,
                ViaKeywords = true,
                FallbackReason = reason,
            };
            return copy;
        }

        private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Understands a request. Placeholder: canned answers, or the catalogue's words. Real (build 26,
    /// decision record 20): Apple's on-device language model, which only returns IDs from the
    /// catalogue, with keyword search as the fallback.
    /// </summary>
    public interface IPlaceSearch
    {
        Task<SearchAnswer> SearchAsync(SearchRequest request, CancellationToken cancel);
    }
}
