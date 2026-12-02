using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Search
{
    /// <summary>
    /// The words given to the language model (build 26). The instructions carry the rules of the
    /// architecture's search and the blueprint's "How search behaves":
    /// - only recorded places, cited by ID, with the facts behind each match;
    /// - ask at most one question, and only when the answer changes the result
    ///   (Amershi et al. 2019, G10 "scope services when in doubt");
    /// - say why (G11 "make clear why the system did what it did").
    /// The prompt carries the request, the answer to a question if there was one, and the places with
    /// their facts. Kept short: the on-device model has a small context window.
    ///
    /// Build 30 (decision record 24): the search reads the request first (<see cref="ReadingInstructions"/>,
    /// <see cref="RequestReading"/>), and the instructions give no example need. Build 29's example, "Print
    /// a document", was copied as the need of an unrelated request ("My phone is dead"); a prompt's
    /// examples are known to pull a model's answers towards them (Zhao et al. 2021).
    /// </summary>
    public static class SearchPrompt
    {
        /// <summary>The type the labelling tool gives an item with no category (package 1.7.x).</summary>
        public const string GenericType = "place";

        public static string Instructions(string buildingName) =>
            "You help a visitor find a place in one building, " + (buildingName ?? "the building") + ". "
            + "You only know the places in the list you are given, with their numbered facts. "
            + "Never invent a place, a fact, an opening time or a direction.\n"
            + "Decide one of three things:\n"
            + "- suggest: one or more places fit the request. Give up to three, best first. For each, cite the one or two fact IDs of that same place that show why it fits.\n"
            + "- ask: only when the best places meet different needs and the visitor's answer would change which place is best. Write one short question, a one-line reason (for example: This building has both.), and two or three short answers, each with the places it leads to.\n"
            + "- none: no place fits. Then give up to two short things to search for instead that the list does have.\n"
            + "Always write need: two to five plain English words for what the visitor needs. When you are given what the visitor needs, use it unless the request clearly says otherwise.\n"
            + "Choose places by what their name, other names and facts say they offer, and how that meets the need.\n"
            + "If the visitor has already answered a question, do not ask again.\n"
            + "The visitor may write in English or Swedish. Always answer in English.";

        /// <summary>
        /// The first step's instructions (build 30): read the request on its own, before any place is shown,
        /// and say what the visitor needs and what kinds of things would meet it. No example is given, so
        /// none can be copied.
        /// </summary>
        public static string ReadingInstructions() =>
            "A visitor in a building tells you what they want, sometimes only by describing their situation. "
            + "Work out what they need.\n"
            + "need: two to six plain English words for what the visitor needs to do or get.\n"
            + "helps: two to six kinds of things, services or places that would meet that need, each in one to three plain English words. "
            + "Think about the situation behind the request, not only its words.\n"
            + "Do not name a building, a room number or a direction. "
            + "The visitor may write in English or Swedish. Always answer in English.";

        /// <summary>The first step's prompt: the request, and the answer to a question if there was one.</summary>
        public static string ReadingPrompt(SearchRequest request)
        {
            var text = new StringBuilder();
            text.Append("Visitor's request: ").Append(request.Text?.Trim()).Append('\n');
            if (!string.IsNullOrWhiteSpace(request.Answer))
                text.Append("Their answer to a question about it: ").Append(request.Answer.Trim()).Append('\n');
            return text.ToString();
        }

        public static string Request(SearchRequest request, CatalogueFacts places, bool allowQuestion, RequestReading reading = null)
        {
            var text = new StringBuilder();
            text.Append("Visitor's request: ").Append(request.Text?.Trim()).Append('\n');
            if (!string.IsNullOrWhiteSpace(request.Answer))
                text.Append("Visitor's answer to your question: ").Append(request.Answer.Trim()).Append('\n');
            if (reading != null) text.Append(reading.PromptLines());
            if (request.AvoidStairs) text.Append("The visitor avoids stairs; every place below can be reached without them.\n");
            if (request.Widen) text.Append("Suggest every place that could fit the request, not only the most likely need.\n");
            if (!allowQuestion) text.Append("Do not ask a question this time.\n");
            text.Append("Places:\n");
            foreach (Place place in places.Places)
            {
                text.Append(place.Id).Append(": ").Append(place.Name);
                IReadOnlyList<string> also = CatalogueFacts.AlsoCalled(place);
                // "place" is the labelling tool's type for an item with no category: it tells the model nothing.
                bool typed = !string.IsNullOrWhiteSpace(place.Type) && !string.Equals(place.Type, GenericType, StringComparison.OrdinalIgnoreCase);
                if (typed || also.Count > 0)
                {
                    text.Append(" (");
                    if (typed) text.Append(place.Type);
                    if (typed && also.Count > 0) text.Append("; ");
                    if (also.Count > 0) text.Append("also called ").Append(string.Join(", ", also));
                    text.Append(')');
                }
                text.Append('\n');
                foreach (SearchFact fact in places.FactsOf(place.Id))
                    text.Append("  ").Append(fact.Id).Append(' ').Append(fact.Text).Append('\n');
            }

            return text.ToString();
        }

        /// <summary>4b's line when nothing matches, naming the need as understood ("…match “Gym”").</summary>
        public static string NoMatchText(string need) =>
            string.IsNullOrWhiteSpace(need)
                ? "This building's records don't list anything like that. Try other words, or browse the map."
                : "Nothing in this building's records matches \u201C" + need.Trim() + "\u201D. Try other words, or browse the map.";

        /// <summary>A rough size of the prompt, for the session log (about four characters per token).</summary>
        public static string Size(string instructions, string request) =>
            ((instructions.Length + request.Length) / 4).ToString(CultureInfo.InvariantCulture) + " tokens (estimated)";
    }
}
