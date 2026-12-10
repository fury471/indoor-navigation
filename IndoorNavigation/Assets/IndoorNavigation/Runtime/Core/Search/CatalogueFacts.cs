using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Search
{
    /// <summary>One recorded fact about a place, with an id the language model can cite ("printer-3#1").</summary>
    public readonly struct SearchFact
    {
        public SearchFact(string id, string placeId, string text)
        {
            Id = id;
            PlaceId = placeId;
            Text = text;
        }

        public string Id { get; }
        public string PlaceId { get; }
        public string Text { get; }
    }

    /// <summary>
    /// The building's places as the language model sees them (build 26, decision record 20): each
    /// place that has a route, with numbered facts taken word for word from the catalogue. The model
    /// may only answer with these place IDs and fact IDs, so a suggestion can only rest on what is
    /// recorded, the architecture's "the LLM answers only from the catalogue" (the idea behind
    /// retrieval-augmented generation, Lewis et al. 2020). The screens show the cited facts as the
    /// reasons, the blueprint's "Show why: every suggestion lists the recorded facts it matches".
    /// </summary>
    public sealed class CatalogueFacts
    {
        /// <summary>Facts longer than this are cut at a word: the on-device model has a small context.</summary>
        public const int MaxFactLength = 140;

        private readonly VenuePackage venue;
        private readonly Dictionary<string, List<SearchFact>> byPlace = new Dictionary<string, List<SearchFact>>(StringComparer.Ordinal);
        private readonly Dictionary<string, SearchFact> byId = new Dictionary<string, SearchFact>(StringComparer.Ordinal);
        private readonly List<Place> places = new List<Place>();

        /// <param name="include">Which places may be suggested, such as only step-free ones; null for all with a route.</param>
        public CatalogueFacts(VenuePackage venue, Func<Place, bool> include = null)
        {
            this.venue = venue ?? throw new ArgumentNullException(nameof(venue));
            foreach (Place place in venue.Places)
            {
                if (venue.ApproachNodeOf(place) == null) continue; // the app could not route there
                if (include != null && !include(place)) continue;
                places.Add(place);
                var facts = new List<SearchFact>();
                foreach (string text in FactTexts(venue, place))
                {
                    var fact = new SearchFact(place.Id + "#" + (facts.Count + 1).ToString(CultureInfo.InvariantCulture), place.Id, text);
                    facts.Add(fact);
                    byId[fact.Id] = fact;
                }

                byPlace[place.Id] = facts;
            }
        }

        /// <summary>The places the model may suggest, in catalogue order.</summary>
        public IReadOnlyList<Place> Places => places;

        public IReadOnlyList<SearchFact> FactsOf(string placeId) =>
            placeId != null && byPlace.TryGetValue(placeId, out List<SearchFact> facts) ? facts : (IReadOnlyList<SearchFact>)Array.Empty<SearchFact>();

        /// <summary>
        /// Puts the places in a new order (build 30: the best match for the request's reading first, see
        /// <see cref="PlaceRelevance"/>). The order must hold the same places.
        /// </summary>
        public void Reorder(IReadOnlyList<Place> order)
        {
            if (order == null || order.Count != places.Count) throw new ArgumentException("The new order must hold the same places.", nameof(order));
            var ids = new HashSet<string>(places.Select(p => p.Id), StringComparer.Ordinal);
            if (!order.All(p => p != null && ids.Contains(p.Id))) throw new ArgumentException("The new order must hold the same places.", nameof(order));
            places.Clear();
            places.AddRange(order);
        }

        /// <summary>
        /// Build 34: keeps only the first <paramref name="count"/> places (after <see cref="Reorder"/>, the best
        /// matches), so the model reads a shorter prompt. The others and their facts can no longer be suggested.
        /// </summary>
        public void KeepFirst(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (count >= places.Count) return;
            foreach (Place dropped in places.Skip(count))
            {
                foreach (SearchFact fact in byPlace[dropped.Id]) byId.Remove(fact.Id);
                byPlace.Remove(dropped.Id);
            }

            places.RemoveRange(count, places.Count - count);
        }

        /// <summary>
        /// Everything recorded about a place in words, for ranking: name, type, kind, keywords, facts
        /// and the names and keywords of the parent spaces it sits inside.
        /// </summary>
        public IEnumerable<string> TextsOf(Place place)
        {
            if (place == null) yield break;
            yield return place.Name;
            if (!string.Equals(place.Type, SearchPrompt.GenericType, StringComparison.OrdinalIgnoreCase)) yield return place.Type;
            if (place.Kind != PlaceKind.Space) yield return "item";
            foreach (string keyword in place.Keywords ?? Array.Empty<string>()) yield return keyword;
            foreach (SearchFact fact in FactsOf(place.Id)) yield return fact.Text;
            for (Place ancestor = venue.ParentOf(place); ancestor != null; ancestor = venue.ParentOf(ancestor))
            {
                yield return ancestor.Name;
                foreach (string keyword in ancestor.Keywords ?? Array.Empty<string>()) yield return keyword;
            }
        }

        /// <summary>
        /// The place's keywords that its name does not already say (build 30), at most
        /// <see cref="MaxAlsoCalled"/>: other words visitors use for it, such as "copier" for a printer.
        /// </summary>
        public static IReadOnlyList<string> AlsoCalled(Place place)
        {
            if (place?.Keywords == null || place.Keywords.Count == 0) return Array.Empty<string>();
            HashSet<string> named = PlaceRelevance.Words(new[] { place.Name });
            var also = new List<string>();
            foreach (string keyword in place.Keywords)
            {
                string k = keyword?.Trim();
                if (string.IsNullOrEmpty(k) || also.Contains(k, StringComparer.OrdinalIgnoreCase)) continue;
                if (PlaceRelevance.Words(new[] { k }).All(named.Contains)) continue; // the name says it already
                also.Add(k);
                if (also.Count == MaxAlsoCalled) break;
            }

            return also;
        }

        /// <summary>At most this many other names per place in the prompt: the on-device model's context is small.</summary>
        public const int MaxAlsoCalled = 6;

        public bool HasPlace(string placeId) => placeId != null && byPlace.ContainsKey(placeId);

        /// <summary>The fact with this id when it belongs to <paramref name="placeId"/>; false otherwise.</summary>
        public bool TryFact(string factId, string placeId, out SearchFact fact)
        {
            if (factId != null && byId.TryGetValue(factId, out fact) && fact.PlaceId == placeId) return true;
            fact = default;
            return false;
        }

        public IEnumerable<string> PlaceIds()
        {
            foreach (Place place in places) yield return place.Id;
        }

        public IEnumerable<string> FactIds()
        {
            foreach (Place place in places)
                foreach (SearchFact fact in byPlace[place.Id]) yield return fact.Id;
        }

        /// <summary>
        /// What is recorded about a place, as sentences: its description, its location hint and how to
        /// get or use it (build 26), then
        /// what its parent is, so an item names the room it is in. A place with neither gets its name
        /// and floor, so every place has at least one fact to cite.
        /// </summary>
        private static IEnumerable<string> FactTexts(VenuePackage venue, Place place)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in new[] { place.Description, place.Hint, place.Rules })
            {
                string text = Cut(raw);
                if (text != null && seen.Add(text)) yield return text;
            }

            Place parent = venue.ParentOf(place);
            if (parent != null && seen.Add("in " + parent.Name)) yield return "In " + parent.Name + ".";
            if (seen.Count == 0)
            {
                yield return place.Name + ", floor " + venue.FloorOf(place).ToString(CultureInfo.InvariantCulture) + ".";
            }
        }

        public static string Cut(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string t = text.Trim();
            if (t.Length <= MaxFactLength) return t;
            int space = t.LastIndexOf(' ', MaxFactLength - 1);
            return (space > 40 ? t.Substring(0, space) : t.Substring(0, MaxFactLength - 1)) + "…";
        }
    }
}
