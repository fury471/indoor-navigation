using System;
using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Search
{
    /// <summary>
    /// Build 33b: one clarifying question the app asks on the model's behalf. On the phone (10 Dec) the on-device
    /// model listed its candidates but still chose "suggest" every time, even for "I want to try VR", which both
    /// the VR lab (a room to use) and the Meta Quest headsets (an item to borrow) fit.
    ///
    /// The rule asks about one facet only: whether the visitor wants a recorded item or a room. It asks when both
    /// an item and a room fit the request by their own names and keywords, among the places the model named and the
    /// places that share words with the request or its reading. A good clarifying question comes from knowing the
    /// request's aspects (Zamani et al. 2020); combining a question template with facets of what is available is an
    /// established way to ask one without a trained model (Wang et al. 2023). It still asks only when the answer
    /// changes the result (Amershi et al. 2019, G10). Nothing here names a place or a request.
    /// </summary>
    public static class Clarification
    {
        public const string Question = "Are you looking for an item or a room?";
        public const string Reason = "Both fit what you asked for.";

        /// <summary>At most this many places on each side of the question.</summary>
        public const int MaxPerSide = 2;

        /// <summary>
        /// The question, or null when the suggestions stand: when it is not a suggestion list, or not both an item
        /// and a room fit. <paramref name="candidates"/> are the places the model said could fit; <paramref name="cues"/>
        /// are the request and its reading.
        /// </summary>
        public static SearchAnswer ItemOrRoom(SearchAnswer found, IEnumerable<string> candidates, CatalogueFacts facts, IEnumerable<string> cues)
        {
            if (found == null || found.Kind != SearchAnswerKind.Suggestions || facts == null) return null;
            HashSet<string> wanted = PlaceRelevance.Words(cues);
            if (wanted.Count == 0) return null;

            var byId = new Dictionary<string, Place>(StringComparer.Ordinal);
            foreach (Place place in facts.Places) byId[place.Id] = place;

            // The model's own picks first, then every place that names what was asked for (in relevance order).
            var pool = new List<Place>();
            void Add(Place place)
            {
                if (place != null && !pool.Contains(place) && Fits(place, wanted)) pool.Add(place);
            }

            foreach (Suggestion suggestion in found.Suggestions ?? Array.Empty<Suggestion>())
                Add(suggestion.PlaceId != null && byId.TryGetValue(suggestion.PlaceId, out Place s) ? s : null);
            foreach (string id in candidates ?? Enumerable.Empty<string>())
                Add(id != null && byId.TryGetValue(id.Trim(), out Place c) ? c : null);
            foreach (Place place in facts.Places) Add(place);

            List<Place> items = pool.Where(p => p.Kind != PlaceKind.Space).Take(MaxPerSide).ToList();
            List<Place> rooms = pool.Where(p => p.Kind == PlaceKind.Space).Take(MaxPerSide).ToList();
            if (items.Count == 0 || rooms.Count == 0) return null;

            var labels = new List<string> { items[0].Name, rooms[0].Name };
            var leads = new List<IReadOnlyList<string>> { items.Select(p => p.Id).ToList(), rooms.Select(p => p.Id).ToList() };
            return SearchAnswer.Question(Question, Reason, labels, leads, found.Need);
        }

        /// <summary>
        /// True when the place's own name, type or keywords share a word with the request or its reading. A place's
        /// facts and its parents are left out on purpose: an item kept in the VR lab is not a match for "VR lab".
        /// </summary>
        public static bool Fits(Place place, HashSet<string> wanted)
        {
            var own = new List<string> { place.Name };
            if (!string.IsNullOrWhiteSpace(place.Type) && !string.Equals(place.Type, SearchPrompt.GenericType, StringComparison.OrdinalIgnoreCase))
                own.Add(place.Type);
            own.AddRange(place.Keywords ?? Array.Empty<string>());
            return PlaceRelevance.Score(PlaceRelevance.Words(own), wanted) > 0;
        }
    }
}
