using System.Text.Json;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Storage;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class UserSelectedRecordTest
{
    [Test]
    public void Remove_ClearsSelectedCountToZero()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("Chrome", "Browser", "ch");
        record.Add(result);
        record.Add(result);

        var removed = record.Remove(result);

        Assert.That(removed, Is.True);
        Assert.That(record.GetSelectedCount(result), Is.EqualTo(0));
    }

    [Test]
    public void Remove_WhenResultIsNull_ReturnsFalse()
    {
        var record = new UserSelectedRecord();

        var removed = record.Remove(null);

        Assert.That(removed, Is.False);
    }

    [Test]
    public void GetSelectedCount_WhenLegacyRecordsExist_TransformsAndReturnsCount()
    {
        var record = JsonSerializer.Deserialize<UserSelectedRecord>(
            """{"recordsWithQuery":{},"records":{"legacy-item":4}}""");
        var legacyResult = CreateResult("Legacy", "Item", "leg", recordKey: "legacy-item");

        Assert.That(record.GetSelectedCount(legacyResult), Is.EqualTo(4));
    }

    [Test]
    public void Remove_WhenLegacyRecordsExist_TransformsBeforeRemovingSoEntryDoesNotResurrect()
    {
        var record = JsonSerializer.Deserialize<UserSelectedRecord>(
            """{"recordsWithQuery":{},"records":{"legacy-item":4}}""");
        var legacyResult = CreateResult("Legacy", "Item", "leg", recordKey: "legacy-item");
        var unrelatedResult = CreateResult("Other", "Item", "oth");

        var removed = record.Remove(legacyResult);
        record.Add(unrelatedResult);

        Assert.That(removed, Is.True);
        Assert.That(record.GetSelectedCount(legacyResult), Is.EqualTo(0));
    }

    [Test]
    public void Remove_WhenResultNotRecorded_ReturnsFalse()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("Chrome", "Browser", "ch");

        var removed = record.Remove(result);

        Assert.That(removed, Is.False);
        Assert.That(record.GetSelectedCount(result), Is.EqualTo(0));
    }

    [Test]
    public void Remove_PreservesOtherResultsAndOtherQuerySpecificCounts()
    {
        var record = new UserSelectedRecord();
        var sameResultQueryA = CreateResult("Chrome", "Browser", "ch");
        var sameResultQueryB = CreateResult("Chrome", "Browser", "chr");
        var otherResult = CreateResult("Character Map", "Utility", "ch");

        record.Add(sameResultQueryA);
        record.Add(sameResultQueryB);
        record.Add(otherResult);

        var removed = record.Remove(sameResultQueryA);

        Assert.That(removed, Is.True);
        Assert.That(record.GetSelectedCount(sameResultQueryA), Is.EqualTo(0));
        // Query B's query-specific boost (1 * 5 = 5) remains intact even though the shared result key was cleared.
        Assert.That(record.GetSelectedCount(sameResultQueryB), Is.EqualTo(5));
        // Unrelated result keeps both its query-specific (5) and global (1) counts.
        Assert.That(record.GetSelectedCount(otherResult), Is.EqualTo(6));
    }

    [Test]
    public void Remove_WithRecordKey_ClearsMatchingRecordKeyRegardlessOfTitleChange()
    {
        var record = new UserSelectedRecord();
        var recorded = CreateResult("Chrome v1", "Browser", "ch", recordKey: "app:chrome");
        var renamed = CreateResult("Chrome v2", "Web Browser", "ch", recordKey: "app:chrome");
        record.Add(recorded);

        var removed = record.Remove(renamed);

        Assert.That(removed, Is.True);
        Assert.That(record.GetSelectedCount(recorded), Is.EqualTo(0));
        Assert.That(record.GetSelectedCount(renamed), Is.EqualTo(0));
    }

    [Test]
    public void Remove_WhenOriginQueryIsNull_ClearsSelectedCountToZero()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("Chrome", "Browser", search: null);
        record.Add(result);

        var removed = record.Remove(result);

        Assert.That(removed, Is.True);
        Assert.That(record.GetSelectedCount(result), Is.EqualTo(0));
    }

    [Test]
    public void Deserialize_WithNullRecordsWithQueryAndLegacyRecords_MigratesSafely()
    {
        var record = JsonSerializer.Deserialize<UserSelectedRecord>(
            """{"recordsWithQuery":null,"records":{"legacy-item":4}}""");
        var legacyResult = CreateResult("Legacy", "Item", "leg", recordKey: "legacy-item");

        Assert.That(record.GetSelectedCount(legacyResult), Is.EqualTo(4));
        Assert.That(record.records, Is.Null);
    }

    [Test]
    public void SerializeAndDeserialize_RoundTripsCountsAndRemovals()
    {
        var record = new UserSelectedRecord();
        var kept = CreateResult("Chrome", "Browser", "ch");
        var cleared = CreateResult("Character Map", "Utility", "ch");
        record.Add(kept);
        record.Add(cleared);
        record.Remove(cleared);

        var json = JsonSerializer.Serialize(record);
        var restored = JsonSerializer.Deserialize<UserSelectedRecord>(json);

        Assert.That(restored.GetSelectedCount(kept), Is.EqualTo(6));
        Assert.That(restored.GetSelectedCount(cleared), Is.EqualTo(0));
    }

    [Test]
    public async Task ConcurrentAddRemoveGetAndSerialize_DoesNotThrow()
    {
        var record = new UserSelectedRecord();
        var results = new[]
        {
            CreateResult("Chrome", "Browser", "ch"),
            CreateResult("Code", "Editor", "co"),
            CreateResult("Calc", "Utility", "ca")
        };

        var writer = Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                var item = results[i % results.Length];
                record.Add(item);
                if ((i % 5) == 0)
                {
                    record.Remove(item);
                }
            }
        });

        var reader = Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                _ = record.GetSelectedCount(results[i % results.Length]);
            }
        });

        var serializer = Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                _ = JsonSerializer.Serialize(record);
            }
        });

        await Task.WhenAll(writer, reader, serializer);
        Assert.Pass();
    }

    private static Result CreateResult(string title, string subTitle, string search, string recordKey = null)
    {
        return new Result
        {
            Title = title,
            SubTitle = subTitle,
            RecordKey = recordKey,
            OriginQuery = search == null
                ? null
                : new Query
                {
                    ActionKeyword = string.Empty,
                    Search = search
                }
        };
    }
}
