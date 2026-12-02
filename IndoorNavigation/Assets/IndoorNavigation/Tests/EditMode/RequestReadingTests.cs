using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Search;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Build 30: the request is read first, and the places are ordered by that reading (decision record 24).</summary>
    public sealed class RequestReadingTests
    {
        private VenuePackage venue;
        private CatalogueFacts facts;

        [SetUp]
        public void SetUp()
        {
            venue = SampleVenue.Build();
            facts = new CatalogueFacts(venue);
        }

        [Test]
        public void TheReading_IsCleaned_AndCapped()
        {
            var reading = new RequestReading(" Charge a phone. ", new[] { "charger", "Charger", " ", "power adapter", "a", "b", "c", "d", "e" });
            Assert.AreEqual("Charge a phone", reading.Need);
            Assert.AreEqual(RequestReading.MaxHelps, reading.Helps.Count);
            Assert.AreEqual(new[] { "charger", "power adapter", "a", "b", "c", "d" }, reading.Helps.ToArray(), "Duplicates and blanks go.");
            Assert.IsTrue(new RequestReading(null, null).IsEmpty);
        }

        [Test]
        public void APlaceThatMeetsTheNeed_ComesFirst_EvenWhenTheRequestSharesNoWordWithIt()
        {
            var reading = new RequestReading("Charge a phone", new[] { "charger", "USB cable", "power socket" });
            Assert.IsEmpty(PlaceRelevance.Words(new[] { "My phone is dead" }).Intersect(PlaceRelevance.Words(facts.TextsOf(venue.FindPlace("cable-drawer")))),
                "The request alone shares no word with the drawer.");
            IReadOnlyList<Place> order = PlaceRelevance.Order(facts.Places, facts.TextsOf, reading.Cues("My phone is dead"));
            Assert.AreEqual("cable-drawer", order[0].Id);
            Assert.AreEqual(facts.Places.Count, order.Count, "Every place stays in the list.");
        }

        [Test]
        public void PlacesThatShareNoWord_KeepTheirCatalogueOrder()
        {
            IReadOnlyList<Place> order = PlaceRelevance.Order(facts.Places, facts.TextsOf, new[] { "zzz" });
            CollectionAssert.AreEqual(facts.Places.Select(p => p.Id), order.Select(p => p.Id));
        }

        [Test]
        public void Words_AreLowerCase_WithoutSmallWords_AndPluralsJoined()
        {
            CollectionAssert.AreEquivalent(new[] { "charger", "phone", "glass" }, PlaceRelevance.Words(new[] { "The CHARGERS for my phones", "glass" }));
        }

        [Test]
        public void ReorderingFacts_KeepsEveryFact_AndRefusesADifferentSet()
        {
            int before = facts.FactIds().Count();
            IReadOnlyList<Place> reversed = facts.Places.Reverse().ToList();
            facts.Reorder(reversed);
            Assert.AreEqual(reversed[0].Id, facts.Places[0].Id);
            Assert.AreEqual(before, facts.FactIds().Count());
            Assert.Throws<System.ArgumentException>(() => facts.Reorder(reversed.Skip(1).ToList()));
        }

        [Test]
        public void ThePrompt_GivesTheReading_MarksItems_AndHasNoExampleNeed()
        {
            var request = new SearchRequest("v", "1", "My phone is dead", null, avoidStairs: false);
            var reading = new RequestReading("Charge a phone", new[] { "charger", "power adapter" });
            string prompt = SearchPrompt.Request(request, facts, allowQuestion: true, reading);
            StringAssert.Contains("What the visitor needs: Charge a phone\n", prompt);
            StringAssert.Contains("Things that would help: charger, power adapter\n", prompt);
            StringAssert.Contains("cable-drawer: Cable drawer (item; also called charger, USB-C, Lightning)", prompt);
            StringAssert.Contains("printer: Printer (item, printer)", prompt);
            StringAssert.Contains("vr-lab: VR lab (lab)", prompt);
            StringAssert.DoesNotContain("Print a document", SearchPrompt.Instructions("IKDC"), "No example need to copy.");
            StringAssert.DoesNotContain("Print a document", SearchPrompt.ReadingInstructions());
            StringAssert.Contains("Visitor's request: My phone is dead", SearchPrompt.ReadingPrompt(request));
        }

        [Test]
        public void NestedItems_InheritAncestorSpaceWords_AndRankAheadWhenMatchingEquipment()
        {
            // An item recorded inside a sub-area of a room inherits the ancestor room's recorded words,
            // so equipment in a sub-space matches both the room's domain words and its own item words.
            var nestedVenue = new VenuePackage(
                SampleVenue.Manifest(),
                new[]
                {
                    new Place("main-lab", PlaceKind.Space, "Audio lab", "lab", floor: 1, approachNodeId: "d-vr-lab", keywords: new[] { "podcast", "recording", "lab" }),
                    new Place("lab-east", PlaceKind.Space, "Audio lab, east part", "lab", floor: 1, parentId: "main-lab", approachNodeId: "j-vr-lab"),
                    new Place("studio-mics", PlaceKind.Object, "Rode microphones", SearchPrompt.GenericType, floor: 1, parentId: "lab-east", approachNodeId: "d-meeting", keywords: new[] { "microphones", "rode" }, hint: "In the locker"),
                },
                SampleVenue.Graph());
            var nestedFacts = new CatalogueFacts(nestedVenue);
            var reading = new RequestReading("Device to record podcast", new[] { "microphone", "recording equipment", "audio lab" });
            IReadOnlyList<Place> order = PlaceRelevance.Order(nestedFacts.Places, nestedFacts.TextsOf, reading.Cues("I want some device to record my podcast"));
            Assert.AreEqual("studio-mics", order[0].Id, "The specific item matching both equipment and ancestor domain words stands first.");
            string prompt = SearchPrompt.Request(new SearchRequest("v", "1", "I want some device to record my podcast", null, false), nestedFacts, allowQuestion: true, reading);
            StringAssert.Contains("studio-mics: Rode microphones (item)", prompt);
        }
    }
}
