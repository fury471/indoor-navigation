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
            "You help a visitor find the right place or recorded item in one building, " + (buildingName ?? "the building") + ". "
            + "The list has rooms and spaces, and specific equipment or items marked (item) that are kept in the building. "
            + "You only know the entries in the list, with their numbered facts. "
            + "Never invent a place, an item, a fact, an opening time or a direction.\n"
            + "First list every entry that could fit (candidates), and say whether they serve different needs (choice). Then decide one of three things:\n"
            + "- suggest: one or more entries fit the visitor's request. Give up to three, best first. For each, cite the one or two fact IDs of that same entry that show why it fits.\n"
            + "- ask: when the candidates serve different needs (such as an item to borrow and a room to use, or different kinds of item) and the request does not already say which one the visitor wants. Do not ask when the candidates serve the same need. Write one short question, a one-line reason (for example: This building has both.), and two or three short answers, each with the entries it leads to.\n"
            + "- none: no entry fits. Then give up to two short things to search for instead that the list does have.\n"
            + "Judge matches against the visitor's own request first; treat any reading lines as hints, and correct them if they narrowed away what the visitor asked for. "
            + "When suggesting for a device, tool or item and a recorded (item) is that kind of thing (including a specific product or model of it), put that (item) ahead of the general room that holds it.\n"
            + "Always write need: two to five plain English words for what the visitor is looking for.\n"
            + "If the visitor has already answered a question, do not ask again.\n"
            + "The visitor may write in English or Swedish. Always answer in English.";

        /// <summary>
        /// The first step's instructions (build 30): read the request on its own, before any place is shown,
        /// and say what the visitor needs and what kinds of things would meet it. No example is given, so
        /// none can be copied.
        /// </summary>
        public static string ReadingInstructions() =>
            "A visitor in a building tells you what they want, sometimes only by describing their situation. "
            + "Work out what they are actually looking to find, borrow or use.\n"
            + "need: two to six plain English words for what the visitor wants to get, use or find. "
            + "When they ask for a device, tool, item or room for a purpose, keep both what they want and its purpose, not only the task.\n"
            + "helps: two to six concrete kinds of equipment, items, services or rooms that would meet that need, each in one to three plain English words. "
            + "When they ask for a device, tool or item, list specific kinds of hardware or items first. "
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
                bool isItem = place.Kind != PlaceKind.Space;
                // "place" is the labelling tool's type for an item with no category: it tells the model nothing,
                // whereas knowing an entry is an item distinguishes borrowable/usable equipment from a room.
                bool typed = !string.IsNullOrWhiteSpace(place.Type) && !string.Equals(place.Type, GenericType, StringComparison.OrdinalIgnoreCase);
                string kindLabel = isItem && typed ? "item, " + place.Type : isItem ? "item" : typed ? place.Type : null;
                if (kindLabel != null || also.Count > 0)
                {
                    text.Append(" (");
                    if (kindLabel != null) text.Append(kindLabel);
                    if (kindLabel != null && also.Count > 0) text.Append("; ");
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
