using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Search;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Build 26: what the on-device model may answer with, and how its answer is checked (decision record 20).</summary>
    public sealed class SearchReplyTests
    {
        private VenuePackage venue;
        private CatalogueFacts facts;

        [SetUp]
        public void SetUp()
        {
            venue = SampleVenue.Build();
            facts = new CatalogueFacts(venue);
        }

        private const string NoMatch = "Nothing matched.";

        [Test]
        public void Facts_AreTheCatalogueWords_NumberedPerPlace_AndOnlyForRoutablePlaces()
        {
            IReadOnlyList<SearchFact> drawer = facts.FactsOf("cable-drawer");
            Assert.AreEqual("cable-drawer#1", drawer[0].Id);
            Assert.AreEqual("USB-C and Lightning cables to borrow", drawer[0].Text);
            Assert.AreEqual("Second drawer from the top", drawer[1].Text);
            Assert.AreEqual("In Cabinet B.", drawer[2].Text, "An item names what it is in.");
            Assert.IsTrue(facts.HasPlace("colour-printer"), "Routed through its parent's approach node.");
            Assert.AreEqual("In Studio.", facts.FactsOf("colour-printer").Single().Text);
            Assert.AreEqual("VR lab, floor 1.", facts.FactsOf("vr-lab").Single().Text, "Every place has at least one fact.");
        }

        [Test]
        public void HowToGetIt_IsAFactToo()
        {
            Assert.AreEqual(new[] { "Ask at the desk for paper.", "In Office." }, facts.FactsOf("printer").Select(f => f.Text).ToArray());
        }

        [Test]
        public void Facts_CanBeLimited_ToStepFreePlaces()
        {
            var onlyFloor1 = new CatalogueFacts(venue, p => venue.FloorOf(p) == 1);
            Assert.IsFalse(onlyFloor1.HasPlace("cable-drawer"));
            Assert.IsTrue(onlyFloor1.HasPlace("printer"));
        }

        [Test]
        public void Suggestions_KeepOnlyCataloguePlaces_EachOnce_WithTheirOwnFacts()
        {
            var reply = new ModelReply
            {
                Need = "Borrow a cable",
                Decision = ModelReply.Suggest,
                Suggestions =
                {
                    new ModelPick { Place = "cable-drawer", Facts = { "cable-drawer#1", "printer#1" } },
                    new ModelPick { Place = "invented-place", Facts = { "x#1" } },
                    new ModelPick { Place = "cable-drawer", Facts = { "cable-drawer#2" } },
                    new ModelPick { Place = "office-1", Facts = { } },
                },
            };

            SearchAnswer answer = reply.ToAnswer(facts, true, NoMatch);
            Assert.AreEqual(SearchAnswerKind.Suggestions, answer.Kind);
            Assert.AreEqual(new[] { "cable-drawer", "office-1" }, answer.Suggestions.Select(s => s.PlaceId).ToArray());
            Assert.AreEqual(new[] { "USB-C and Lightning cables to borrow" }, answer.Suggestions[0].Facts.ToArray(), "Another place's fact is not a reason.");
            Assert.AreEqual(new[] { "Reception desk" }, answer.Suggestions[1].Facts.ToArray(), "No fact cited: the place's first fact.");
            Assert.AreEqual("Borrow a cable", answer.Need);
        }

        [Test]
        public void AtMostThreeSuggestions()
        {
            var reply = new ModelReply { Decision = ModelReply.Suggest };
            foreach (string id in new[] { "vr-lab", "office-1", "workshop", "kitchen" }) reply.Suggestions.Add(new ModelPick { Place = id });
            Assert.AreEqual(3, reply.ToAnswer(facts, true, NoMatch).Suggestions.Count);
        }

        [Test]
        public void AQuestion_NeedsTwoAnswers_ThatLeadToDifferentPlaces()
        {
            var question = new ModelReply
            {
                Decision = ModelReply.Ask,
                Need = "Charge a phone",
                Question = "Do you want to borrow a cable, or plug in your own charger?",
                QuestionReason = "This building has both.",
                Options =
                {
                    new ModelOption { Label = "Borrow a cable", Places = { "cable-drawer" } },
                    new ModelOption { Label = "Plug in my own charger", Places = { "office-1", "nowhere" } },
                },
            };

            SearchAnswer asked = question.ToAnswer(facts, true, NoMatch);
            Assert.AreEqual(SearchAnswerKind.Question, asked.Kind);
            Assert.AreEqual(new[] { "Borrow a cable", "Plug in my own charger" }, asked.Options.ToArray());
            Assert.AreEqual(new[] { "office-1" }, asked.OptionPlaces[1].ToArray(), "Unknown IDs are dropped from an answer too.");
            Assert.AreEqual("This building has both.", asked.QuestionReason);

            var same = new ModelReply
            {
                Decision = ModelReply.Ask,
                Question = "Which printer?",
                Options =
                {
                    new ModelOption { Label = "Black and white", Places = { "printer" } },
                    new ModelOption { Label = "Any", Places = { "printer" } },
                },
            };
            SearchAnswer notReally = same.ToAnswer(facts, true, NoMatch);
            Assert.AreEqual(SearchAnswerKind.Suggestions, notReally.Kind, "Both answers lead to the same place: no question.");
            Assert.AreEqual("printer", notReally.Suggestions.Single().PlaceId);
        }

        [Test]
        public void NoQuestion_AfterTheVisitorAnswered()
        {
            var reply = new ModelReply
            {
                Decision = ModelReply.Ask,
                Question = "Which one?",
                Options = { new ModelOption { Label = "A", Places = { "printer" } }, new ModelOption { Label = "B", Places = { "colour-printer" } } },
                Suggestions = { new ModelPick { Place = "printer" } },
            };
            SearchAnswer answer = reply.ToAnswer(facts, false, NoMatch);
            Assert.AreEqual(SearchAnswerKind.Suggestions, answer.Kind);
        }

        [Test]
        public void NotSure_ShowsEveryPlaceTheAnswersLeadTo()
        {
            SearchAnswer question = SearchAnswer.Question("Q?", "Why.", new[] { "A", "B" },
                new IReadOnlyList<string>[] { new[] { "cable-drawer" }, new[] { "office-1", "cable-drawer" } }, "Charge a phone");
            SearchAnswer all = ModelReply.AllOptions(question, facts);
            Assert.AreEqual(new[] { "cable-drawer", "office-1" }, all.Suggestions.Select(s => s.PlaceId).ToArray());
            Assert.AreEqual("Charge a phone", all.Need);
        }

        [Test]
        public void None_GivesNoMatch_WithAtMostTwoOtherSearches()
        {
            var reply = new ModelReply { Decision = ModelReply.None, Need = "A gym", TryInstead = { "Kitchen", "kitchen", "Printer", "Lab" } };
            SearchAnswer answer = reply.ToAnswer(facts, true, SearchPrompt.NoMatchText(reply.Need));
            Assert.AreEqual(SearchAnswerKind.NoMatch, answer.Kind);
            Assert.AreEqual(new[] { "Kitchen", "Printer" }, answer.TryInstead.ToArray());
            StringAssert.Contains("“A gym”", answer.Text);

            var empty = new ModelReply { Decision = ModelReply.Suggest, Suggestions = { new ModelPick { Place = "nowhere" } } };
            Assert.AreEqual(SearchAnswerKind.NoMatch, empty.ToAnswer(facts, true, NoMatch).Kind, "Only invented places: no match.");
        }

        [Test]
        public void ThePrompt_ListsThePlacesWithTheirFactIds_AndTheRequest()
        {
            var request = new SearchRequest("v", "1", "I need a document printed now", "Print it again", avoidStairs: true);
            string prompt = SearchPrompt.Request(request, facts, allowQuestion: false);
            StringAssert.Contains("Visitor's request: I need a document printed now", prompt);
            StringAssert.Contains("Visitor's answer to your question: Print it again", prompt);
            StringAssert.Contains("avoids stairs", prompt);
            StringAssert.Contains("Do not ask a question this time.", prompt);
            StringAssert.Contains("cable-drawer: Cable drawer", prompt);
            StringAssert.Contains("  cable-drawer#1 USB-C and Lightning cables to borrow", prompt);
            StringAssert.Contains("Never invent a place", SearchPrompt.Instructions("IKDC"));
            // Build 33: the model weighs the candidates' needs before deciding, and asks when they differ.
            StringAssert.Contains("serve different needs", SearchPrompt.Instructions("IKDC"));
            StringAssert.Contains("Do not ask when the candidates serve the same need", SearchPrompt.Instructions("IKDC"));
        }

        [Test]
        public void KeepFirst_DropsTheRestAndTheirFacts()
        {
            // Build 34: the shortlist the model reads.
            var shortlist = new CatalogueFacts(venue);
            int all = shortlist.Places.Count;
            string kept = shortlist.Places[0].Id, dropped = shortlist.Places[all - 1].Id;
            shortlist.KeepFirst(3);
            Assert.AreEqual(3, shortlist.Places.Count);
            Assert.IsTrue(shortlist.HasPlace(kept));
            Assert.IsFalse(shortlist.HasPlace(dropped));
            Assert.IsFalse(shortlist.FactIds().Any(f => f.StartsWith(dropped + "#", System.StringComparison.Ordinal)));
            shortlist.KeepFirst(10);
            Assert.AreEqual(3, shortlist.Places.Count, "Keeping more than there are changes nothing.");
        }

        [Test]
        public void ItemOrRoom_AsksWhenBothAnItemAndARoomFit()
        {
            // Build 33b: a printer (item) and the studio (room) both fit by their own names.
            SearchAnswer found = SearchAnswer.Found(new[] { new Suggestion("printer", null) }, "print a poster");
            SearchAnswer asked = Clarification.ItemOrRoom(found, new[] { "printer" }, facts, new[] { "print a poster", "printer", "studio" });
            Assert.IsNotNull(asked);
            Assert.AreEqual(SearchAnswerKind.Question, asked.Kind);
            Assert.AreEqual(Clarification.Question, asked.Text);
            Assert.AreEqual(2, asked.Options.Count);
            CollectionAssert.Contains(asked.OptionPlaces[0], "printer");
            CollectionAssert.Contains(asked.OptionPlaces[1], "studio");
            Assert.AreEqual("print a poster", asked.Need);
        }

        [Test]
        public void ItemOrRoom_KeepsTheSuggestions_WhenOnlyOneKindFits()
        {
            SearchAnswer cable = SearchAnswer.Found(new[] { new Suggestion("cable-drawer", null) }, "borrow a cable");
            Assert.IsNull(Clarification.ItemOrRoom(cable, new[] { "cable-drawer" }, facts, new[] { "borrow a cable", "cable drawer" }), "Only an item fits.");
            SearchAnswer workshop = SearchAnswer.Found(new[] { new Suggestion("workshop", null) }, "go to the workshop");
            Assert.IsNull(Clarification.ItemOrRoom(workshop, new[] { "workshop" }, facts, new[] { "go to the workshop" }), "Only a room fits.");
        }

        [Test]
        public void ItemOrRoom_IgnoresWhatAnItemOnlyInheritsFromItsRoom()
        {
            // The cable drawer sits in Lab 2, but a request for "lab" must not make it an item that fits.
            SearchAnswer lab = SearchAnswer.Found(new[] { new Suggestion("lab-2", null) }, "a lab");
            Assert.IsNull(Clarification.ItemOrRoom(lab, null, facts, new[] { "lab" }));
        }

        [Test]
        public void ItemOrRoom_NeverReplacesAQuestionOrNoMatch()
        {
            Assert.IsNull(Clarification.ItemOrRoom(SearchAnswer.NoMatch(NoMatch), null, facts, new[] { "printer", "studio" }));
        }

        [Test]
        public void KeywordFallback_IsMarked_ForTheBanner()
        {
            SearchAnswer found = SearchAnswer.Found(new[] { new Suggestion("printer", "Floor 1") }, "Print");
            SearchAnswer marked = found.FromKeywords("no answer within 10 s");
            Assert.IsTrue(marked.ViaKeywords);
            Assert.IsFalse(found.ViaKeywords);
            Assert.AreEqual("no answer within 10 s", marked.FallbackReason);
            Assert.AreEqual("Print", marked.Need);
        }
    }
}
