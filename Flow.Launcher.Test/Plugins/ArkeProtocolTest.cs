using System.Linq;
using System.Text.Json;
using Flow.Launcher.Plugin.Explorer.Search;
using Flow.Launcher.Plugin.Explorer.Search.Arke;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class ArkeProtocolTest
    {
        [TestCase("report")]
        [TestCase("say \"hi\" \\ there")]
        [TestCase("résumé 日本")]
        public void GivenSearch_WhenRequestCreated_ThenQueryIsSentUnchanged(string search)
        {
            using var request = JsonDocument.Parse(ArkeProtocol.CreateSearchRequest(search, 100));
            var root = request.RootElement;

            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("v").GetInt32(), Is.EqualTo(1));
                Assert.That(root.GetProperty("cmd").GetString(), Is.EqualTo("search"));
                Assert.That(root.GetProperty("query").GetString(), Is.EqualTo(search));
                Assert.That(root.GetProperty("limit").GetInt32(), Is.EqualTo(100));
                Assert.That(root.GetProperty("scope").GetString(), Is.EqualTo("computer"));
            });
        }

        [TestCase(0, 1)]
        [TestCase(-5, 1)]
        [TestCase(5000, 1000)]
        public void GivenLimitOutOfRange_WhenRequestCreated_ThenItIsClamped(int limit, int expected)
        {
            using var request = JsonDocument.Parse(ArkeProtocol.CreateSearchRequest("a", limit));

            Assert.That(request.RootElement.GetProperty("limit").GetInt32(), Is.EqualTo(expected));
        }

        [Test]
        public void GivenHits_WhenReplyParsed_ThenTypesAreSet()
        {
            var results = ArkeProtocol.ParseSearchReply(
                """
                {"v":1,"hits":[
                  {"path":"C:\\a\\report.pdf","is_dir":false,"size":12},
                  {"path":"C:\\a\\reports","is_dir":true,"size":null},
                  {"path":"C:\\","is_dir":true,"size":null}
                ]}
                """);

            Assert.That(results.Select(x => x.FullPath), Is.EqualTo(new[] { @"C:\a\report.pdf", @"C:\a\reports", @"C:\" }));
            Assert.That(results.Select(x => x.Type), Is.EqualTo(new[] { ResultType.File, ResultType.Folder, ResultType.Volume }));
            Assert.That(results.Select(x => x.IsRanked), Is.All.True);
        }

        [Test]
        public void GivenManyHits_WhenReplyParsed_ThenScoreKeepsArkeOrderBelowHomeFolderBoost()
        {
            var hits = string.Join(",", Enumerable.Range(0, 60).Select(i => $$"""{"path":"C:\\f{{i}}","is_dir":false,"size":1}"""));

            var scores = ArkeProtocol.ParseSearchReply($$"""{"v":1,"hits":[{{hits}}]}""").Select(x => x.Score).ToList();

            Assert.That(scores, Is.Ordered.Descending);
            Assert.That(scores.First(), Is.EqualTo(49));
            Assert.That(scores.Last(), Is.Zero);
        }

        [Test]
        public void GivenNoHits_WhenReplyParsed_ThenResultIsEmpty()
        {
            Assert.That(ArkeProtocol.ParseSearchReply("""{"v":1,"hits":[]}"""), Is.Empty);
        }

        [Test]
        public void GivenErrorReply_WhenReplyParsed_ThenArkeMessageIsThrown()
        {
            var exception = Assert.Throws<ArkeReplyException>(() => ArkeProtocol.ParseSearchReply(
                """{"v":1,"error":{"code":"unavailable","message":"the computer index is off"}}"""));

            Assert.That(exception.Message, Is.EqualTo("the computer index is off"));
        }

        // The messages Arke sends, from its crates/app/src/api.rs and global_search.rs
        [TestCase("Arke is not running", ArkeProblem.NotRunning)]
        [TestCase("the computer index is off", ArkeProblem.IndexOff)]
        [TestCase("the computer index is still being built", ArkeProblem.Other)]
        [TestCase("the search did not finish in time", ArkeProblem.Other)]
        [TestCase(null, ArkeProblem.Other)]
        public void GivenArkeErrorMessage_WhenClassified_ThenProblemMatches(string message, ArkeProblem expected)
        {
            Assert.That(ArkeProtocol.Classify(message), Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase("not json")]
        [TestCase("[]")]
        [TestCase("""{"v":1}""")]
        [TestCase("""{"v":1,"hits":[1]}""")]
        [TestCase("""{"v":1,"hits":[{"path":5}]}""")]
        [TestCase("""{"v":1,"error":"broken"}""")]
        [TestCase("""{"v":1,"error":{"message":5}}""")]
        public void GivenUnexpectedText_WhenReplyParsed_ThenJsonExceptionIsThrown(string reply)
        {
            Assert.That(() => ArkeProtocol.ParseSearchReply(reply), Throws.InstanceOf<JsonException>());
        }
    }
}
