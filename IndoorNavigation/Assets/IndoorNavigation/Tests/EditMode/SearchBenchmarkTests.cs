using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Search;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Build 28: RQ2's offline test list, scored the same way for the model and the keyword search.</summary>
    public sealed class SearchBenchmarkTests
    {
        private const string List =
            "# comment\n" +
            "I need a document printed now | printer-3 | printer\n" +
            "\n" +
            "I need the bathroom | toilet-1, toilet-2 | toilet\n" +
            "Where is the gym? |  | no match\n";

        [Test]
        public void TheList_IsOneRequestPerLine_WithItsRightPlaces()
        {
            IReadOnlyList<SearchCase> cases = SearchBenchmark.Parse(List);
            Assert.AreEqual(3, cases.Count, "Comments and empty lines are skipped.");
            Assert.AreEqual("I need a document printed now", cases[0].Request);
            Assert.AreEqual(new[] { "toilet-1", "toilet-2" }, cases[1].Expected.ToArray());
            Assert.IsTrue(cases[2].ExpectsNoMatch);
            Assert.AreEqual("no match", cases[2].Note);
        }

        [Test]
        public void EachSearch_AnswersEachRequest_AndIsScoredAtOneAndThree()
        {
            IReadOnlyList<SearchCase> cases = SearchBenchmark.Parse(List);
            var model = new Dictionary<string, SearchAnswer>
            {
                ["I need a document printed now"] = SearchAnswer.Found(new[] { new Suggestion("printer-3", "r") }, "Print a document"),
                ["I need the bathroom"] = SearchAnswer.Question("Which?", "Why.", new[] { "A", "B" },
                    new IReadOnlyList<string>[] { new[] { "wc-2" }, new[] { "toilet-2" } }, "Use a toilet"),
                ["Where is the gym?"] = SearchAnswer.NoMatch("Nothing."),
            };
            var keywords = new Dictionary<string, SearchAnswer>
            {
                ["I need a document printed now"] = SearchAnswer.Found(new[] { new Suggestion("room-308", "r"), new Suggestion("printer-3", "r") }),
                ["I need the bathroom"] = SearchAnswer.NoMatch("Nothing."),
                ["Where is the gym?"] = SearchAnswer.Found(new[] { new Suggestion("room-308", "r") }).FromKeywords("model unavailable"),
            };
            var steps = new List<string>();
            var systems = new List<(string, Func<SearchRequest, CancellationToken, Task<SearchAnswer>>)>
            {
                ("model", (r, c) => Task.FromResult(model[r.Text])),
                ("keywords", (r, c) => Task.FromResult(keywords[r.Text])),
            };

            IReadOnlyList<SearchCaseResult> results = SearchBenchmark.RunAsync(cases, systems,
                text => new SearchRequest("v", "1", text, null, false), new SyncProgress(steps), CancellationToken.None).Result;

            Assert.AreEqual(6, results.Count);
            Assert.AreEqual("1/3 model", steps[0]);
            SearchCaseResult[] m = results.Where(r => r.System == "model").ToArray();
            SearchCaseResult[] k = results.Where(r => r.System == "keywords").ToArray();
            Assert.IsTrue(m[0].Top1 && m[0].Top3);
            Assert.IsFalse(m[1].Top1, "A question offers every place its answers lead to: wc-2 first.");
            Assert.IsTrue(m[1].Top3);
            Assert.IsTrue(m[2].Top1, "Nothing offered for the gym: right.");
            Assert.IsFalse(k[0].Top1);
            Assert.IsTrue(k[0].Top3);
            Assert.IsFalse(k[2].Top3, "Offering a place for the gym is wrong.");
            Assert.IsTrue(k[2].ViaKeywords);
            Assert.AreEqual("Print a document", m[0].Need);

            string summary = SearchBenchmark.Summary(results);
            StringAssert.Contains("model: top 1 2/3, top 3 3/3, questions 1, keyword fallbacks 0", summary);
            StringAssert.Contains("keywords: top 1 0/3, top 3 1/3, questions 0, keyword fallbacks 1", summary);
        }

        [Test]
        public void ASearchThatFails_IsRecorded_NotStoppedOn()
        {
            IReadOnlyList<SearchCase> cases = SearchBenchmark.Parse("a | x\nb | y\n");
            var systems = new List<(string, Func<SearchRequest, CancellationToken, Task<SearchAnswer>>)>
            {
                ("model", (r, c) => r.Text == "a" ? throw new InvalidOperationException("boom") : Task.FromResult(SearchAnswer.Found(new[] { new Suggestion("y", "r") }))),
            };
            IReadOnlyList<SearchCaseResult> results = SearchBenchmark.RunAsync(cases, systems,
                text => new SearchRequest("v", "1", text, null, false), null, CancellationToken.None).Result;
            Assert.AreEqual("InvalidOperationException: boom", results[0].Error);
            Assert.IsTrue(results[1].Top1);
        }

        [Test]
        public void TheCsv_HasOneRowPerAnswer_WithQuotedCells()
        {
            var result = new SearchCaseResult
            {
                Case = new SearchCase("Print, now", new[] { "printer-3" }, "printer"),
                System = "model",
                Kind = SearchAnswerKind.Suggestions,
                Places = new[] { "printer-3", "room-308" },
                Seconds = 1.25,
                Need = "Print a \"document\"",
            };
            string[] lines = SearchBenchmark.Csv(new[] { result }).TrimEnd('\n').Split('\n');
            Assert.AreEqual(2, lines.Length);
            StringAssert.StartsWith("request,note,system,kind,places,expected,top1,top3,seconds", lines[0]);
            Assert.AreEqual("\"Print, now\",printer,model,suggestions,printer-3 room-308,printer-3,1,1,1.250,0,,\"Print a \"\"document\"\"\",", lines[1]);
        }

        private sealed class SyncProgress : IProgress<string>
        {
            private readonly List<string> lines;
            public SyncProgress(List<string> lines) => this.lines = lines;
            public void Report(string value) => lines.Add(value);
        }
    }
}
