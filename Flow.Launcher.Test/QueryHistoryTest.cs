using System;
using System.Runtime.CompilerServices;
using Flow.Launcher.Plugin;
using Flow.Launcher.Storage;
using NUnit.Framework;

namespace Flow.Launcher.Test
{
    [TestFixture]
    public class QueryHistoryTest
    {
        [Test]
        public void Add_KeepsTheQueryWithoutRetainingThePluginResultOrItsPayload()
        {
            var history = new History();
            var (result, payload) = AddResultWithPayload(history);

            GC.Collect();

            var entry = history.LastOpenedHistoryItems[0];
            Assert.That(entry.Query, Is.EqualTo("open file"));
            Assert.That(entry.Action, Is.Not.Null);
            Assert.That(result.TryGetTarget(out _), Is.False, "History retained the plugin result");
            Assert.That(payload.TryGetTarget(out _), Is.False, "History retained the plugin payload");
            GC.KeepAlive(history);
        }

        // Keep the strong references off the test's stack during collection.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference<Result>, WeakReference<object>) AddResultWithPayload(History history)
        {
            var result = new Result
            {
                Title = "File",
                PluginID = "Plugin",
                OriginQuery = new Query { TrimmedQuery = "open file" },
                ContextData = new object()
            };
            history.Add(result);
            return (new WeakReference<Result>(result), new WeakReference<object>(result.ContextData));
        }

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
