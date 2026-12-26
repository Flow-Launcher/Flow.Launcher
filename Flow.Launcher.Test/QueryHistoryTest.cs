using System;
using System.IO;
using System.Linq;
using Flow.Launcher.Infrastructure.Storage;
using Flow.Launcher.Plugin;
using Flow.Launcher.Storage;
using NUnit.Framework;

namespace Flow.Launcher.Test
{
    [TestFixture]
    public class QueryHistoryTest
    {
        [Test]
        public void Remove_RemovesOnlySelectedEntryByDefault()
        {
            var history = new History();
            var selected = CreateHistoryItem("query one");
            var otherQuery = CreateHistoryItem("query two");
            history.LastOpenedHistoryItems.AddRange([selected, otherQuery]);

            var removedCount = history.Remove(selected);

            Assert.That(removedCount, Is.EqualTo(1));
            Assert.That(history.LastOpenedHistoryItems, Is.EqualTo(new[] { otherQuery }));
        }

        [Test]
        public void Remove_WhenRemovingMatchingResults_RemovesEntriesFromAllQueries()
        {
            var history = new History();
            var selected = CreateHistoryItem("query one");
            var sameResultFromAnotherQuery = CreateHistoryItem("query two");
            var differentResult = CreateHistoryItem("query three", recordKey: "different");
            history.LastOpenedHistoryItems.AddRange([selected, sameResultFromAnotherQuery, differentResult]);

            var removedCount = history.Remove(selected, removeAllMatchingResults: true);

            Assert.That(removedCount, Is.EqualTo(2));
            Assert.That(history.LastOpenedHistoryItems, Is.EqualTo(new[] { differentResult }));
        }

        [Test]
        public void Add_WhenLoadedFileContainsNullEntries_SkipsNullEntries()
        {
            var history = LoadHistoryFromJson(
                """
                {
                  "Items": [
                    { "Query": "legacy query", "ExecutedDateTime": "2026-01-01T00:00:00" },
                    null
                  ],
                  "LastOpenedHistoryItems": [
                    null,
                    { "Title": "Result", "SubTitle": "Subtitle", "PluginID": "Plugin", "RecordKey": "same", "Query": "query one" },
                    null
                  ]
                }
                """);

            history.Add(CreateResult("query two"));

            Assert.That(history.Items.Select(item => item.Query), Is.EqualTo(new[] { "legacy query" }));
            Assert.That(history.LastOpenedHistoryItems.Select(item => item.Query), Is.EqualTo(new[] { "query one", "query two" }));
        }

        [Test]
        public void PopulateHistoryFromLegacyHistory_WhenLoadedFileContainsNullEntries_SkipsNullEntries()
        {
            var history = LoadHistoryFromJson("""{ "Items": [null, null], "LastOpenedHistoryItems": [] }""");

#pragma warning disable CS0618 // Type or member is obsolete
            history.PopulateHistoryFromLegacyHistory();
#pragma warning restore CS0618 // Type or member is obsolete

            Assert.That(history.Items, Is.Empty);
            Assert.That(history.LastOpenedHistoryItems, Is.Empty);
        }

        [Test]
        public void Load_WhenLoadedFileContainsNullLists_ReturnsEmptyLists()
        {
            var history = LoadHistoryFromJson("""{ "Items": null, "LastOpenedHistoryItems": null }""");

            Assert.That(history.Items, Is.Empty);
            Assert.That(history.LastOpenedHistoryItems, Is.Empty);
        }

        private static History LoadHistoryFromJson(string json)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"query-history-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var filePath = Path.Combine(tempDir, "History.json");
                File.WriteAllText(filePath, json);

                return new JsonStorage<History>(filePath).Load();
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        private static Result CreateResult(string query)
        {
            return new Result
            {
                Title = "Result",
                SubTitle = "Subtitle",
                PluginID = "Plugin",
                RecordKey = "same",
                OriginQuery = new Query { TrimmedQuery = query }
            };
        }

        private static LastOpenedHistoryResult CreateHistoryItem(string query, string recordKey = "same")
        {
            return new LastOpenedHistoryResult
            {
                Title = "Result",
                SubTitle = "Subtitle",
                PluginID = "Plugin",
                RecordKey = recordKey,
                Query = query
            };
        }
    }
}
