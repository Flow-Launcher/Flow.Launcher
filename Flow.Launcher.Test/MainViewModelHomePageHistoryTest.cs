using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin;
using Flow.Launcher.Storage;
using Flow.Launcher.ViewModel;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class MainViewModelHomePageHistoryTest
{
    private IPublicAPI _previousApi;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _previousApi = App.API;
        SetAppApi(new Mock<IPublicAPI>().Object);
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        SetAppApi(_previousApi);
    }

    [TestCase(LastQueryMode.Empty)]
    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task HideAsync_WhenNoHistoryExecuted_DoesNotForceReQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: string.Empty);

        var (calls, _) = await RecordHideAsync(viewModel);

        Assert.That(calls.Any(c => c.IsReQuery), Is.False);
    }

    [TestCase(LastQueryMode.Empty)]
    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task HideAsync_WhenHomePageHistoryExecuted_HidesWindowBeforeForcingReQueryOnce(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var (firstCalls, firstEvents) = await RecordHideAsync(viewModel);
        Assert.That(firstCalls, Is.EqualTo(new[] { (string.Empty, true) }));
        Assert.That(firstEvents, Is.EqualTo(new[] { "hide-window", "query::True" }));

        // A subsequent Hide without executing a history item must not force another re-query.
        var (secondCalls, _) = await RecordHideAsync(viewModel);
        Assert.That(secondCalls.Any(c => c.IsReQuery), Is.False);
    }

    [TestCase(LastQueryMode.Empty)]
    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task HideAsync_WhenSlowPluginBlocksForcedRefresh_CompletesWindowHideBeforeRefreshFinishes(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var windowHidden = false;
        var refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSlowPlugin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var hideTask = viewModel.HideAsync(
            reset: true,
            changeQueryTextAsync: async (_, isReQuery) =>
            {
                if (isReQuery)
                {
                    Assert.That(windowHidden, Is.True);
                    refreshStarted.TrySetResult();
                    await releaseSlowPlugin.Task;
                }
            },
            hideWindowAsync: () =>
            {
                windowHidden = true;
                return Task.CompletedTask;
            });

        try
        {
            var completed = await Task.WhenAny(refreshStarted.Task, hideTask, Task.Delay(TimeSpan.FromSeconds(5)));
            if (completed == hideTask)
            {
                await hideTask;
                Assert.Fail("HideAsync completed before the forced refresh started.");
            }

            Assert.That(completed, Is.SameAs(refreshStarted.Task), "Timed out waiting for the forced refresh to start.");
            Assert.That(windowHidden, Is.True);
            Assert.That(hideTask.IsCompleted, Is.False);
        }
        finally
        {
            releaseSlowPlugin.TrySetResult();
        }

        await hideTask;
    }

    [Test]
    public async Task HideAsync_WhenQueryChangesDuringWindowHide_SkipsStaleForcedRefresh()
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(LastQueryMode.Empty), queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var calls = new List<(string QueryText, bool IsReQuery)>();
        await viewModel.HideAsync(
            reset: true,
            changeQueryTextAsync: (text, isReQuery) =>
            {
                calls.Add((text, isReQuery));
                return Task.CompletedTask;
            },
            hideWindowAsync: () =>
            {
                SetField(viewModel, "_queryText", "new query");
                return Task.CompletedTask;
            });

        Assert.That(calls, Is.Empty);
    }

    [Test]
    public async Task HideAsync_WhenShowHomePageDisabledButHistoryEnabled_StillForcesReQuery()
    {
        var settings = CreateHomePageHistorySettings(LastQueryMode.Empty, showHomePage: false);
        var viewModel = CreateViewModel(settings, queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var (calls, events) = await RecordHideAsync(viewModel);

        Assert.That(calls, Is.EqualTo(new[] { (string.Empty, true) }));
        Assert.That(events, Is.EqualTo(new[] { "hide-window", "query::True" }));
    }

    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    public async Task HideAsync_WhenPreservedQueryIsWhitespace_HidesWindowBeforeForcingReQueryPreservingText(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "   ");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var (calls, events) = await RecordHideAsync(viewModel);

        Assert.That(calls, Is.EqualTo(new[] { ("   ", true) }));
        Assert.That(events, Is.EqualTo(new[] { "hide-window", "query:   :True" }));
    }

    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    public async Task HideAsync_WhenPreservedQueryIsNonEmpty_DoesNotOverwriteQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "existing query");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var (calls, _) = await RecordHideAsync(viewModel);

        Assert.That(calls, Is.Empty);
    }

    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task HideAsync_WhenActionKeywordPresent_DoesNotForceReQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "g search", lastQueryActionKeyword: "g");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var (calls, _) = await RecordHideAsync(viewModel);

        Assert.That(calls, Is.EqualTo(new[] { ("g ", false) }));
    }

    [Test]
    public void ShouldQueueHomePageHistoryRefresh_OnlyMatchesLastOpenedHistoryInHomePageResults()
    {
        var settings = CreateHomePageHistorySettings(LastQueryMode.Empty);
        var viewModel = CreateViewModel(settings, queryText: string.Empty);
        var historyResult = new LastOpenedHistoryResult { Title = "Second" };
        var normalResult = new Result { Title = "Normal" };

        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: true), Is.True);
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: false), Is.False);
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(normalResult, queryResultsSelected: true), Is.False);

        // Home Page history is shown even when ShowHomePage (plugin home queries) is disabled.
        settings.ShowHomePage = false;
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: true), Is.True);

        SetField(viewModel, "_isDialogJump", true);
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: true), Is.False);
        SetField(viewModel, "_isDialogJump", false);

        settings.HistoryStyle = HistoryStyle.Query;
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: true), Is.False);

        settings.HistoryStyle = HistoryStyle.LastOpened;
        settings.ShowHistoryResultsForHomePage = false;
        Assert.That(viewModel.ShouldQueueHomePageHistoryRefresh(historyResult, queryResultsSelected: true), Is.False);
    }

    [Test]
    public async Task OpenResultAsync_WhenHomePageHistoryResultSelected_RecordsRankBeforeExecuteAndBumpsOnRefresh()
    {
        var settings = CreateHomePageHistorySettings(LastQueryMode.Empty);
        var userSelectedRecord = new UserSelectedRecord();
        var viewModel = CreateViewModel(settings, queryText: string.Empty, userSelectedRecord: userSelectedRecord);

        var firstTime = new DateTime(2027, 1, 1, 10, 5, 0);
        var secondTime = new DateTime(2027, 1, 1, 10, 0, 0);
        var first = CreateHistoryResult("First", "Last executed 10:05", "first", "key-first", firstTime);

        var observedCountDuringExecute = 0;
        var reQueryTriggeredDuringHide = false;
        LastOpenedHistoryResult second = null;
        second = CreateHistoryResult(
            "Second",
            "Last executed 10:00",
            "second",
            "key-second",
            secondTime,
            asyncAction: async _ =>
            {
                // Simulate a plugin action calling HideMainWindow() inside ExecuteAsync:
                // the selected count and pending refresh flag must already be set.
                observedCountDuringExecute = userSelectedRecord.GetSelectedCount(second);
                var (hideCalls, _) = await RecordHideAsync(viewModel);
                reQueryTriggeredDuringHide = hideCalls.Any(c => c.IsReQuery);
                return false;
            });

        PopulateHomePageResults(viewModel, [first, second]);
        Assert.That(viewModel.Results.Results.Select(r => r.Result.Title), Is.EqualTo(new[] { "First", "Second" }));

        // Execute the second history result (in WPF, ListBox keeps SelectedItem synced with SelectedIndex).
        viewModel.Results.SelectedItem = viewModel.Results.Results[1];
        await viewModel.OpenResultCommand.ExecuteAsync("1");

        Assert.That(observedCountDuringExecute, Is.GreaterThan(0));
        Assert.That(reQueryTriggeredDuringHide, Is.True);

        // Simulate the refreshed Home Page history query returning fresh result copies.
        var refreshedFirst = CreateHistoryResult("First", "Last executed 10:05", "first", "key-first", firstTime);
        var refreshedSecond = CreateHistoryResult("Second", "Last executed 10:00", "second", "key-second", secondTime);
        PopulateHomePageResults(viewModel, [refreshedFirst, refreshedSecond]);

        Assert.That(viewModel.Results.Results.Select(r => r.Result.Title), Is.EqualTo(new[] { "Second", "First" }));
    }

    [Test]
    public async Task OpenResultAsync_WhenHistoryFallbackChangesQuery_ClearsPendingRefreshWithoutOverwritingQuery()
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(LastQueryMode.Empty), queryText: string.Empty);

        var fallbackItem = CreateHistoryResult(
            "Fallback",
            "Last executed 10:00",
            "fallback query",
            recordKey: null,
            new DateTime(2027, 1, 1, 10, 0, 0),
            asyncAction: _ =>
            {
                // Simulate fallback when PopulateResultsAsync returns null: query text becomes non-empty.
                SetField(viewModel, "_queryText", "fallback query");
                return ValueTask.FromResult(false);
            });

        PopulateHomePageResults(viewModel, [fallbackItem]);

        await viewModel.OpenResultCommand.ExecuteAsync("0");

        Assert.That(viewModel.QueryText, Is.EqualTo("fallback query"));
        Assert.That(GetPendingHomePageHistoryRefresh(viewModel), Is.False);
    }

    [Test]
    public void OpenResultAsync_WhenHistoryExecutionThrows_ClearsPendingHomePageRefresh()
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(LastQueryMode.Empty), queryText: string.Empty);

        var failingItem = CreateHistoryResult(
            "Failing",
            "Last executed 10:00",
            "failing",
            recordKey: null,
            new DateTime(2027, 1, 1, 10, 0, 0),
            asyncAction: _ => throw new InvalidOperationException("boom"));

        PopulateHomePageResults(viewModel, [failingItem]);

        Assert.ThrowsAsync<InvalidOperationException>(async () => await viewModel.OpenResultCommand.ExecuteAsync("0"));
        Assert.That(GetPendingHomePageHistoryRefresh(viewModel), Is.False);
    }

    [Test]
    public Task OpenResultAsync_WhenOverlappingNonHistoryExecutionThrows_PreservesInFlightHistoryRefresh()
    {
        return AssertOverlappingExecutionPreservesInFlightHistoryRefreshAsync(
            createSecondItem: _ => new Result
            {
                Title = "Normal",
                PluginID = "test-plugin",
                OriginQuery = new Query { TrimmedQuery = "normal" },
                AsyncAction = _ => throw new InvalidOperationException("boom")
            },
            expectSecondThrow: true);
    }

    [Test]
    public Task OpenResultAsync_WhenOverlappingNonHistoryReturnsFalse_PreservesInFlightHistoryRefresh()
    {
        return AssertOverlappingExecutionPreservesInFlightHistoryRefreshAsync(
            createSecondItem: _ => new Result
            {
                Title = "Normal",
                PluginID = "test-plugin",
                OriginQuery = new Query { TrimmedQuery = "normal" },
                AsyncAction = _ => ValueTask.FromResult(false)
            },
            expectSecondThrow: false);
    }

    [Test]
    public Task OpenResultAsync_WhenOverlappingHistoryExecutionThrows_PreservesInFlightHistoryRefresh()
    {
        return AssertOverlappingExecutionPreservesInFlightHistoryRefreshAsync(
            createSecondItem: _ => CreateHistoryResult(
                "Second",
                "Last executed 10:00",
                "second",
                recordKey: null,
                new DateTime(2027, 1, 1, 10, 0, 0),
                asyncAction: _ => throw new InvalidOperationException("boom")),
            expectSecondThrow: true);
    }

    [Test]
    public Task OpenResultAsync_WhenOverlappingHistoryLeavesQueryResultsAndReturnsFalse_PreservesInFlightHistoryRefresh()
    {
        return AssertOverlappingExecutionPreservesInFlightHistoryRefreshAsync(
            createSecondItem: viewModel => CreateHistoryResult(
                "Second",
                "Last executed 10:00",
                "second",
                recordKey: null,
                new DateTime(2027, 1, 1, 10, 0, 0),
                asyncAction: _ =>
                {
                    SetField(viewModel, "_selectedResults", viewModel.ContextMenu);
                    return ValueTask.FromResult(false);
                }),
            expectSecondThrow: false);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OpenResultAsync_WhenEarlierHistoryHidesThenFinishesAfterNewerStarts_PreservesNewerRefresh(bool firstThrows)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(LastQueryMode.Empty), queryText: string.Empty);
        var firstHid = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecond = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstItem = CreateHistoryResult(
            "First",
            "Last executed 10:00",
            "first",
            recordKey: null,
            new DateTime(2027, 1, 1, 10, 0, 0),
            asyncAction: async _ =>
            {
                await RecordHideAsync(viewModel);
                firstHid.TrySetResult();
                await releaseFirstFinish.Task;
                if (firstThrows)
                {
                    throw new InvalidOperationException("late failure after hide");
                }

                return false;
            });

        var secondItem = CreateHistoryResult(
            "Second",
            "Last executed 10:05",
            "second",
            recordKey: null,
            new DateTime(2027, 1, 1, 10, 5, 0),
            asyncAction: async _ =>
            {
                secondEntered.TrySetResult();
                return await releaseSecond.Task;
            });

        PopulateHomePageResults(viewModel, [firstItem, secondItem]);

        viewModel.Results.SelectedItem = viewModel.Results.Results[0];
        var firstExecution = viewModel.OpenResultCommand.ExecuteAsync("0");
        await firstHid.Task;

        viewModel.Results.SelectedItem = viewModel.Results.Results[1];
        var secondExecution = viewModel.OpenResultCommand.ExecuteAsync("1");
        await secondEntered.Task;

        // First invocation finishes after its token was already consumed and after second queued its own token.
        releaseFirstFinish.SetResult();
        if (firstThrows)
        {
            Assert.ThrowsAsync<InvalidOperationException>(async () => await firstExecution);
        }
        else
        {
            await firstExecution;
        }

        Assert.That(GetPendingHomePageHistoryRefresh(viewModel), Is.True);

        var (hideCalls, _) = await RecordHideAsync(viewModel);
        Assert.That(hideCalls, Is.EqualTo(new[] { (string.Empty, true) }));

        releaseSecond.SetResult(false);
        await secondExecution;
    }

    private static async Task AssertOverlappingExecutionPreservesInFlightHistoryRefreshAsync(
        Func<MainViewModel, Result> createSecondItem,
        bool expectSecondThrow)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(LastQueryMode.Empty), queryText: string.Empty);
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstHistoryItem = CreateHistoryResult(
            "First",
            "Last executed 10:05",
            "first",
            recordKey: null,
            new DateTime(2027, 1, 1, 10, 5, 0),
            asyncAction: async _ =>
            {
                firstEntered.TrySetResult();
                return await releaseFirst.Task;
            });

        var secondItem = createSecondItem(viewModel);
        PopulateHomePageResults(viewModel, [firstHistoryItem, secondItem]);

        viewModel.Results.SelectedItem = viewModel.Results.Results[0];
        var firstExecution = viewModel.OpenResultCommand.ExecuteAsync("0");
        await firstEntered.Task;

        viewModel.Results.SelectedItem = viewModel.Results.Results[1];
        if (expectSecondThrow)
        {
            Assert.ThrowsAsync<InvalidOperationException>(async () => await viewModel.OpenResultCommand.ExecuteAsync("1"));
        }
        else
        {
            await viewModel.OpenResultCommand.ExecuteAsync("1");
        }

        Assert.That(GetPendingHomePageHistoryRefresh(viewModel), Is.True);

        var (hideCalls, _) = await RecordHideAsync(viewModel);
        Assert.That(hideCalls, Is.EqualTo(new[] { (string.Empty, true) }));

        releaseFirst.SetResult(false);
        await firstExecution;
    }

    private static Settings CreateHomePageHistorySettings(LastQueryMode mode, bool showHomePage = true)
    {
        return new Settings
        {
            ShowHomePage = showHomePage,
            ShowHistoryResultsForHomePage = true,
            HistoryStyle = HistoryStyle.LastOpened,
            LastQueryMode = mode
        };
    }

    private static async Task<(List<(string QueryText, bool IsReQuery)> Calls, List<string> Events)> RecordHideAsync(MainViewModel viewModel)
    {
        var calls = new List<(string QueryText, bool IsReQuery)>();
        var events = new List<string>();
        await viewModel.HideAsync(
            reset: true,
            changeQueryTextAsync: (text, isReQuery) =>
            {
                calls.Add((text, isReQuery));
                events.Add($"query:{text}:{isReQuery}");
                return Task.CompletedTask;
            },
            hideWindowAsync: () =>
            {
                events.Add("hide-window");
                return Task.CompletedTask;
            });
        return (calls, events);
    }

    private static LastOpenedHistoryResult CreateHistoryResult(
        string title,
        string subTitle,
        string query,
        string recordKey,
        DateTime executedDateTime,
        Func<ActionContext, ValueTask<bool>> asyncAction = null)
    {
        return new LastOpenedHistoryResult
        {
            Title = title,
            SubTitle = subTitle,
            PluginID = string.Empty,
            Query = query,
            OriginQuery = new Query { TrimmedQuery = query },
            RecordKey = recordKey,
            ExecutedDateTime = executedDateTime,
            AsyncAction = asyncAction
        };
    }

    private static void PopulateHomePageResults(MainViewModel viewModel, IReadOnlyList<Result> results)
    {
        var historyMetadata = new PluginMetadata { ID = "history-test-id", Priority = 0 };
        var homeQuery = new Query { IsHomeQuery = true, TrimmedQuery = string.Empty, OriginalQuery = string.Empty };
        var update = new ResultsForUpdate(results, historyMetadata, homeQuery, CancellationToken.None)
        {
            ShouldClearExistingResults = true
        };
        viewModel.UpdateResultView([update]);
    }

    private static MainViewModel CreateViewModel(
        Settings settings,
        string queryText,
        string lastQueryActionKeyword = "",
        UserSelectedRecord userSelectedRecord = null)
    {
        var viewModel = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        var results = new ResultsViewModel(settings, viewModel);
        var contextMenu = new ResultsViewModel(settings, viewModel);
        var historyResults = new ResultsViewModel(settings, viewModel);

        SetField(viewModel, "<Settings>k__BackingField", settings);
        SetField(viewModel, "<Results>k__BackingField", results);
        SetField(viewModel, "<ContextMenu>k__BackingField", contextMenu);
        SetField(viewModel, "<History>k__BackingField", historyResults);
        SetField(viewModel, "_selectedResults", results);
        SetField(viewModel, "_queryText", queryText);
        SetField(viewModel, "_queryTextBeforeLeaveResults", queryText);
        SetField(viewModel, "_lastQuery", new Query { ActionKeyword = lastQueryActionKeyword });
        SetField(viewModel, "_history", new History());
        SetField(viewModel, "_userSelectedRecord", userSelectedRecord ?? new UserSelectedRecord());
        SetField(viewModel, "_topMostRecord", CreateEmptyTopMostRecord());

        return viewModel;
    }

    private static FlowLauncherJsonStorageTopMostRecord CreateEmptyTopMostRecord()
    {
        var topMost = (FlowLauncherJsonStorageTopMostRecord)RuntimeHelpers.GetUninitializedObject(typeof(FlowLauncherJsonStorageTopMostRecord));
        SetField(topMost, "_topMostRecord", new MultipleTopMostRecord());
        return topMost;
    }

    private static void SetPendingHomePageHistoryRefresh(MainViewModel viewModel, bool value)
    {
        SetField(viewModel, "_pendingHomePageHistoryRefreshes", value ? new HashSet<long> { 1 } : new HashSet<long>());
    }

    private static bool GetPendingHomePageHistoryRefresh(MainViewModel viewModel)
    {
        var field = typeof(MainViewModel).GetField("_pendingHomePageHistoryRefreshes", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        return field.GetValue(viewModel) is HashSet<long> pendingRefreshes && pendingRefreshes.Count > 0;
    }

    private static void SetAppApi(IPublicAPI api)
    {
        var apiProperty = typeof(App).GetProperty(nameof(App.API), BindingFlags.Static | BindingFlags.Public);
        Assert.That(apiProperty, Is.Not.Null);
        apiProperty.SetValue(null, api);
    }

    private static void SetField(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Could not find field '{fieldName}' on {target.GetType().Name}.");
        field.SetValue(target, value);
    }
}
