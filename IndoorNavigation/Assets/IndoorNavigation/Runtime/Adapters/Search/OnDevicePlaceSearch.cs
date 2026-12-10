using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Search;
using IndoorNavigation.Core.Venue;
using UnityEngine;

namespace IndoorNavigation.Adapters.Search
{
    /// <summary>
    /// The language model behind <see cref="IPlaceSearch"/>, in the shape the adapter needs. The iPhone's
    /// is <see cref="Device.IosOnDeviceModel"/>; tests use a fake.
    /// </summary>
    public interface ILanguageModel
    {
        /// <summary>True when the model can answer now.</summary>
        bool Available { get; }

        /// <summary>Why it cannot, for the log ("unavailable: modelNotReady"), or "available".</summary>
        string Status { get; }

        /// <summary>Loads the model ahead of the first request (Apple: prewarm), so 3b is shorter.</summary>
        void Prewarm(string instructions);

        /// <summary>
        /// The model's answer as JSON, in the reply schema: the place IDs may only be
        /// <paramref name="placeIds"/>, the fact IDs only <paramref name="factIds"/>, and without
        /// <paramref name="allowQuestion"/> the decision cannot be a question.
        /// </summary>
        Task<string> RespondAsync(string instructions, string prompt, IReadOnlyList<string> placeIds, IReadOnlyList<string> factIds, bool allowQuestion);

        /// <summary>
        /// Build 30: the model's reading of a request as JSON, {"need": "...", "helps": ["...", ...]}, written
        /// before any place is shown to it (<see cref="RequestReading"/>).
        /// </summary>
        Task<string> ReadAsync(string instructions, string prompt);

        /// <summary>
        /// Build 34: stops every request still running. A request past the time limit otherwise keeps the model
        /// busy, heats the phone and delays the next request.
        /// </summary>
        void CancelPending();
    }

    /// <summary>
    /// RQ2's search (build 26, decision record 20): the request and the building's places with their
    /// facts go to the on-device language model, which answers with a question, up to three places
    /// with the facts that show why, or no match (<see cref="ModelReply"/>). The architecture's rules:
    /// - only catalogue IDs come back: the schema allows nothing else, and <see cref="ModelReply.ToAnswer"/>
    ///   checks them again;
    /// - with Avoid stairs, only places with a step-free route are offered;
    /// - "if the service cannot be reached or does not answer within about 10 s, the app does a plain
    ///   keyword match on its own copy of the catalogue and shows the results with a keyword-search
    ///   banner": the fallback is the keyword search, and the answer is marked
    ///   (<see cref="SearchAnswer.ViaKeywords"/>) so screen 4 shows the banner.
    ///
    /// Build 30 (decision record 24): two steps. The model first reads the request alone and says what
    /// the visitor needs and what kinds of things would help (<see cref="RequestReading"/>); the places are
    /// ordered by that reading (<see cref="PlaceRelevance"/>); then the model decides with the reading in
    /// its prompt. A reading that fails or comes late is skipped: the search goes on as in build 29.
    /// </summary>
    public sealed class OnDevicePlaceSearch : IPlaceSearch
    {
        /// <summary>The architecture's "about 10 s" before keyword search answers instead, for both steps together.</summary>
        public const double TimeoutSeconds = 10.0;

        /// <summary>The first step's share of that time; a later reading is skipped.</summary>
        public const double ReadingSeconds = 3.5;

        /// <summary>
        /// Build 34: how many places the decision step sees, when the reading found some that share its words: those
        /// places first, at least <see cref="MinShortlist"/> and at most <see cref="MaxShortlist"/>. All 27 places made a
        /// prompt of about 1,250 tokens; answers took 6-10 s and passed the 10 s limit once the phone was warm.
        /// </summary>
        public const int MinShortlist = 8;
        public const int MaxShortlist = 12;

        private readonly Func<VenuePackage> currentVenue;
        private readonly ILanguageModel model;
        private readonly IPlaceSearch keywords;
        private readonly Action<string, string> log;
        private VenuePackage prewarmed;

        /// <param name="keywords">The keyword search that answers when the model cannot.</param>
        /// <param name="log">Writes a line to the session log (event, detail); may be null.</param>
        public OnDevicePlaceSearch(Func<VenuePackage> venue, ILanguageModel languageModel, IPlaceSearch keywords, Action<string, string> log = null)
        {
            currentVenue = venue ?? throw new ArgumentNullException(nameof(venue));
            model = languageModel ?? throw new ArgumentNullException(nameof(languageModel));
            this.keywords = keywords ?? throw new ArgumentNullException(nameof(keywords));
            this.log = log;
        }

        /// <summary>Loads the model once per building, when screen 2 opens, so the first search answers sooner.</summary>
        public void Prewarm()
        {
            VenuePackage venue = currentVenue();
            if (venue == null || venue == prewarmed || !model.Available) return;
            prewarmed = venue;
            model.Prewarm(SearchPrompt.ReadingInstructions());
            model.Prewarm(SearchPrompt.Instructions(venue.Name));
        }

        public async Task<SearchAnswer> SearchAsync(SearchRequest request, CancellationToken cancel)
        {
            VenuePackage venue = currentVenue();
            if (venue == null) return await Keywords(request, cancel, "no building loaded");
            if (!model.Available) return await Keywords(request, cancel, model.Status);

            model.CancelPending(); // an earlier search that is still running only delays this one
            using CancellationTokenRegistration stop = cancel.Register(model.CancelPending);
            Task deadline = Task.Delay(TimeSpan.FromSeconds(TimeoutSeconds), cancel); // both steps share it
            RequestReading reading = await ReadRequest(request, cancel);

            GraphNode start = request.AvoidStairs ? StartNode(venue) : null;
            var facts = new CatalogueFacts(venue, request.AvoidStairs ? (Func<Place, bool>)(p => StepFree(venue, start, p)) : null);
            if (facts.Places.Count == 0) return SearchAnswer.NoMatch(SearchPrompt.NoMatchText(null));

            IEnumerable<string> cues = reading != null && !reading.IsEmpty ? reading.Cues(request.Text) : new[] { request.Text ?? "" };
            facts.Reorder(PlaceRelevance.Order(facts.Places, facts.TextsOf, cues));
            if (reading != null && !reading.IsEmpty)
            {
                HashSet<string> wanted = PlaceRelevance.Words(cues);
                int matched = facts.Places.Count(p => PlaceRelevance.Score(PlaceRelevance.Words(facts.TextsOf(p)), wanted) > 0);
                // Without a reading, or when nothing shares a word, every place stays: the right one may share none.
                if (matched > 0) facts.KeepFirst(Math.Max(MinShortlist, Math.Min(matched, MaxShortlist)));
            }

            bool allowQuestion = string.IsNullOrWhiteSpace(request.Answer) && !request.Widen;
            string instructions = SearchPrompt.Instructions(venue.Name);
            string prompt = SearchPrompt.Request(request, facts, allowQuestion, reading);
            log?.Invoke("model", "asked: " + facts.Places.Count + " places, " + SearchPrompt.Size(instructions, prompt));

            Task<string> answer = model.RespondAsync(instructions, prompt, new List<string>(facts.PlaceIds()), new List<string>(facts.FactIds()), allowQuestion);
            Task done = await Task.WhenAny(answer, deadline);
            if (done != answer)
            {
                model.CancelPending(); // stop the generation: it would keep the phone busy and warm
                return await Keywords(request, cancel, "no answer within " + TimeoutSeconds.ToString("F0") + " s");
            }

            string json;
            try
            {
                json = await answer;
            }
            catch (Exception e)
            {
                return await Keywords(request, cancel, "model error: " + e.Message);
            }

            ModelReply reply = Read(json);
            if (reply == null) return await Keywords(request, cancel, "unreadable answer");
            log?.Invoke("model", "answer: " + json);
            if (string.IsNullOrWhiteSpace(reply.Need) && reading != null) reply.Need = reading.Need;
            SearchAnswer result = reply.ToAnswer(facts, allowQuestion, SearchPrompt.NoMatchText(reply.Need));
            if (!allowQuestion) return result;
            // Build 33b: the small model rarely asks by itself; ask whether an item or a room is wanted when both fit.
            SearchAnswer question = Clarification.ItemOrRoom(result, reply.Candidates, facts, cues);
            if (question == null) return result;
            log?.Invoke("model", "asked back: an item and a room both fit (" + string.Join(" | ", question.Options) + ")");
            return question;
        }

        /// <summary>The first step: the model's reading of the request, or null when it fails or is late.</summary>
        private async Task<RequestReading> ReadRequest(SearchRequest request, CancellationToken cancel)
        {
            Task<string> read;
            try
            {
                read = model.ReadAsync(SearchPrompt.ReadingInstructions(), SearchPrompt.ReadingPrompt(request));
            }
            catch (Exception e)
            {
                log?.Invoke("model", "no reading: " + e.Message);
                return null;
            }

            Task done = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(ReadingSeconds), cancel));
            cancel.ThrowIfCancellationRequested();
            if (done != read)
            {
                model.CancelPending(); // the reading is skipped: stop it
                log?.Invoke("model", "no reading within " + ReadingSeconds.ToString("F0") + " s");
                return null;
            }

            if (read.IsFaulted || read.IsCanceled)
            {
                log?.Invoke("model", "no reading: " + (read.Exception?.GetBaseException().Message ?? "cancelled"));
                return null;
            }

            RequestReading reading = ReadReading(read.Result);
            log?.Invoke("model", reading == null ? "unreadable reading" : "read: " + read.Result);
            return reading;
        }

        /// <summary>The first step's JSON as a reading, or null when it cannot be read.</summary>
        public static RequestReading ReadReading(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            ReadingDto dto;
            try
            {
                dto = JsonUtility.FromJson<ReadingDto>(json);
            }
            catch (ArgumentException)
            {
                return null;
            }

            return dto == null ? null : new RequestReading(dto.need, dto.helps);
        }

        private async Task<SearchAnswer> Keywords(SearchRequest request, CancellationToken cancel, string why)
        {
            log?.Invoke("model", "keyword search instead: " + why);
            SearchAnswer answer = await keywords.SearchAsync(request, cancel);
            return answer.FromKeywords(why);
        }

        /// <summary>The model's JSON in the reply schema, or null when it cannot be read.</summary>
        public static ModelReply Read(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            ReplyDto dto;
            try
            {
                dto = JsonUtility.FromJson<ReplyDto>(json);
            }
            catch (ArgumentException)
            {
                return null;
            }

            if (dto == null) return null;
            var reply = new ModelReply
            {
                Need = dto.need,
                Decision = dto.decision,
                Question = dto.question,
                QuestionReason = dto.questionReason,
            };
            foreach (OptionDto o in dto.options ?? Array.Empty<OptionDto>())
                reply.Options.Add(new ModelOption { Label = o?.label, Places = new List<string>(o?.places ?? Array.Empty<string>()) });
            foreach (PickDto p in dto.suggestions ?? Array.Empty<PickDto>())
                reply.Suggestions.Add(new ModelPick { Place = p?.place, Facts = new List<string>(p?.facts ?? Array.Empty<string>()) });
            reply.TryInstead.AddRange(dto.tryInstead ?? Array.Empty<string>());
            reply.Candidates.AddRange(dto.candidates ?? Array.Empty<string>());
            return reply;
        }

        private static GraphNode StartNode(VenuePackage venue) =>
            venue.Graph.NearestNode(venue.Area(venue.StartAreaId)?.Floor ?? 1, 0, 0);

        private static bool StepFree(VenuePackage venue, GraphNode start, Place place)
        {
            string approach = venue.ApproachNodeOf(place);
            if (approach == null) return false;
            return start == null || RoutePlanner.FindRoute(venue.Graph, start.Id, approach, new RouteOptions(avoidStairs: true)) != null;
        }

        // The reply schema's field names (OnDeviceModelBridge.swift builds the same schema).
        [Serializable] internal sealed class ReplyDto
        {
            public string need;
            public string decision;
            public string question;
            public string questionReason;
            public string[] candidates;
            public OptionDto[] options;
            public PickDto[] suggestions;
            public string[] tryInstead;
        }

        [Serializable] internal sealed class ReadingDto
        {
            public string need;
            public string[] helps;
        }

        [Serializable] internal sealed class OptionDto
        {
            public string label;
            public string[] places;
        }

        [Serializable] internal sealed class PickDto
        {
            public string place;
            public string[] facts;
        }
    }
}
