using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Adapters.Data;
using IndoorNavigation.Adapters.Search;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;
using UnityEngine;

namespace IndoorNavigation.Adapters.Tests
{
    /// <summary>Build 26: the on-device model's search, with a fake model on the sample package (decision record 20).</summary>
    public sealed class OnDevicePlaceSearchTests
    {
        private sealed class FakeModel : ILanguageModel
        {
            public bool Ready = true;
            public string Json;
            public Exception Fail;
            public bool Never;
            public string LastPrompt;
            public IReadOnlyList<string> LastPlaceIds;
            public bool LastAllowQuestion;
            public string ReadingJson;
            public Exception ReadingFail;
            public int Readings;
            public readonly List<string> Prewarmed = new List<string>();

            public bool Available => Ready;
            public string Status => Ready ? "available" : "unavailable: appleIntelligenceNotEnabled";
            public void Prewarm(string instructions) => Prewarmed.Add(instructions);
            public int Cancels;
            public void CancelPending() => Cancels++;

            public Task<string> ReadAsync(string instructions, string prompt)
            {
                Readings++;
                if (ReadingFail != null) return Task.FromException<string>(ReadingFail);
                return Task.FromResult(ReadingJson);
            }

            public Task<string> RespondAsync(string instructions, string prompt, IReadOnlyList<string> placeIds, IReadOnlyList<string> factIds, bool allowQuestion)
            {
                LastPrompt = prompt;
                LastPlaceIds = placeIds;
                LastAllowQuestion = allowQuestion;
                if (Never) return new TaskCompletionSource<string>().Task;
                return Fail != null ? Task.FromException<string>(Fail) : Task.FromResult(Json);
            }
        }

        private sealed class Keywords : IPlaceSearch
        {
            public int Calls;
            public Task<SearchAnswer> SearchAsync(SearchRequest request, CancellationToken cancel)
            {
                Calls++;
                return Task.FromResult(SearchAnswer.Found(new[] { new Suggestion("printer", "keyword match") }));
            }
        }

        private static VenuePackage Sample()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "SamplePackage");
            var plans = new List<FloorPlan>();
            foreach (string file in Directory.GetFiles(folder, "*.json"))
                if (VenueJsonReader.IsFloorPlanFile(file)) plans.Add(VenueJsonReader.ReadFloorPlan(File.ReadAllText(file), Path.GetFileName(file)));
            return VenueJsonReader.ReadPackage(
                File.ReadAllText(Path.Combine(folder, "manifest.json")),
                File.ReadAllText(Path.Combine(folder, "catalogue.json")),
                File.ReadAllText(Path.Combine(folder, "graph.json")),
                plans);
        }

        private VenuePackage venue;
        private FakeModel model;
        private Keywords keywords;
        private OnDevicePlaceSearch search;
        private readonly List<string> log = new List<string>();

        [SetUp]
        public void SetUp()
        {
            venue = Sample();
            model = new FakeModel();
            keywords = new Keywords();
            log.Clear();
            search = new OnDevicePlaceSearch(() => venue, model, keywords, (e, d) => log.Add(e + ": " + d));
        }

        private SearchAnswer Ask(string text, string answer = null) =>
            search.SearchAsync(new SearchRequest(venue.Id, venue.PackageVersion, text, answer, false), CancellationToken.None).GetAwaiter().GetResult();

        [Test]
        public void TheModelsAnswer_BecomesSuggestions_WithTheCitedFacts()
        {
            model.Json = "{\"need\":\"Print a document\",\"decision\":\"suggest\",\"question\":\"\",\"questionReason\":\"\",\"options\":[],"
                + "\"suggestions\":[{\"place\":\"printer\",\"facts\":[\"printer#1\"]},{\"place\":\"made-up\",\"facts\":[]}],\"tryInstead\":[]}";
            SearchAnswer answer = Ask("I need a document printed now");
            Assert.AreEqual(SearchAnswerKind.Suggestions, answer.Kind);
            Assert.AreEqual("printer", answer.Suggestions.Single().PlaceId, "An invented place is dropped.");
            Assert.AreEqual("Print a document", answer.Need);
            Assert.IsFalse(answer.ViaKeywords);
            CollectionAssert.Contains(model.LastPlaceIds, "printer");
            StringAssert.Contains("I need a document printed now", model.LastPrompt);
            Assert.IsTrue(model.LastAllowQuestion);
        }

        [Test]
        public void AfterAnAnswer_NoQuestionIsAllowed()
        {
            model.Json = "{\"need\":\"x\",\"decision\":\"suggest\",\"suggestions\":[{\"place\":\"printer\",\"facts\":[]}]}";
            Ask("charger", "Borrow a cable");
            Assert.IsFalse(model.LastAllowQuestion);
        }

        [Test]
        public void WithoutTheModel_KeywordSearchAnswers_AndSaysSo()
        {
            model.Ready = false;
            SearchAnswer answer = Ask("printer");
            Assert.AreEqual(1, keywords.Calls);
            Assert.IsTrue(answer.ViaKeywords);
            StringAssert.Contains("appleIntelligenceNotEnabled", answer.FallbackReason);
        }

        [Test]
        public void AFailedOrUnreadableAnswer_FallsBackToKeywords()
        {
            model.Fail = new InvalidOperationException("guardrailViolation");
            Assert.IsTrue(Ask("printer").ViaKeywords);
            model.Fail = null;
            model.Json = "not json";
            Assert.IsTrue(Ask("printer").ViaKeywords);
            Assert.AreEqual(2, keywords.Calls);
        }

        [Test]
        public void TheReading_OrdersThePlaces_AndGoesIntoThePrompt()
        {
            model.ReadingJson = "{\"need\":\"Charge a phone\",\"helps\":[\"charger\",\"USB cable\",\"power socket\"]}";
            model.Json = "{\"need\":\"\",\"decision\":\"suggest\",\"suggestions\":[{\"place\":\"cable-drawer\",\"facts\":[]}]}";
            SearchAnswer answer = Ask("My phone is dead");
            Assert.AreEqual(1, model.Readings);
            Assert.AreEqual("cable-drawer", model.LastPlaceIds[0], "The place that meets the need is listed first.");
            StringAssert.Contains("What the visitor needs: Charge a phone", model.LastPrompt);
            Assert.AreEqual("Charge a phone", answer.Need, "An empty need in the decision takes the reading's.");
            Assert.IsTrue(log.Any(l => l.StartsWith("model: read: ", StringComparison.Ordinal)));
        }

        [Test]
        public void TheDecision_SeesAShortlist_AndEarlierRequestsAreCancelled()
        {
            // Build 34: with a reading, only the best-matching places go to the model (at least MinShortlist).
            model.ReadingJson = "{\"need\":\"Charge a phone\",\"helps\":[\"charger\",\"USB cable\"]}";
            model.Json = "{\"need\":\"\",\"decision\":\"suggest\",\"suggestions\":[{\"place\":\"cable-drawer\",\"facts\":[]}]}";
            Ask("My phone is dead");
            Assert.LessOrEqual(model.LastPlaceIds.Count, OnDevicePlaceSearch.MaxShortlist);
            Assert.AreEqual("cable-drawer", model.LastPlaceIds[0]);
            Assert.GreaterOrEqual(model.Cancels, 1, "A search first stops any request still running.");
        }

        [Test]
        public void AFailedOrLateReading_IsSkipped_AndTheSearchGoesOn()
        {
            model.Json = "{\"need\":\"Print\",\"decision\":\"suggest\",\"suggestions\":[{\"place\":\"printer\",\"facts\":[]}]}";
            model.ReadingFail = new InvalidOperationException("guardrailViolation");
            Assert.IsFalse(Ask("printer").ViaKeywords);
            StringAssert.DoesNotContain("What the visitor needs", model.LastPrompt);
            model.ReadingFail = null;
            model.ReadingJson = "not json";
            Assert.IsFalse(Ask("printer").ViaKeywords);
            Assert.AreEqual(0, keywords.Calls);
        }

        [Test]
        public void Prewarm_LoadsBothSteps()
        {
            search.Prewarm();
            Assert.AreEqual(2, model.Prewarmed.Count);
            CollectionAssert.Contains(model.Prewarmed, IndoorNavigation.Core.Search.SearchPrompt.ReadingInstructions());
        }

        [Test]
        public void ReplyJson_IsReadIntoTheModelReply()
        {
            var reply = OnDevicePlaceSearch.Read("{\"need\":\"Charge a phone\",\"decision\":\"ask\",\"question\":\"Borrow or plug in?\",\"questionReason\":\"This building has both.\","
                + "\"options\":[{\"label\":\"Borrow a cable\",\"places\":[\"cable-drawer\"]}],\"suggestions\":[],\"tryInstead\":[\"Kitchen\"]}");
            Assert.AreEqual("ask", reply.Decision);
            Assert.AreEqual("cable-drawer", reply.Options.Single().Places.Single());
            Assert.AreEqual("Kitchen", reply.TryInstead.Single());
            Assert.IsNull(OnDevicePlaceSearch.Read(""));
        }
    }
}
