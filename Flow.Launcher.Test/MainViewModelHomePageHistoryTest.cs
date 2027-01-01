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
    public async Task ApplyLastQueryModeOnHideAsync_WhenNoHistoryExecuted_DoesNotForceReQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: string.Empty);

        var calls = await RecordApplyLastQueryModeOnHideAsync(viewModel);

        Assert.That(calls.Any(c => c.IsReQuery), Is.False);
    }

    [TestCase(LastQueryMode.Empty)]
    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task ApplyLastQueryModeOnHideAsync_WhenHomePageHistoryExecuted_ForcesReQueryOnce(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var firstCalls = await RecordApplyLastQueryModeOnHideAsync(viewModel);
        Assert.That(firstCalls, Is.EqualTo(new[] { (string.Empty, true) }));

        // A subsequent Hide without executing a history item must not force another re-query.
        var secondCalls = await RecordApplyLastQueryModeOnHideAsync(viewModel);
        Assert.That(secondCalls.Any(c => c.IsReQuery), Is.False);
    }

    [Test]
    public async Task ApplyLastQueryModeOnHideAsync_WhenShowHomePageDisabledButHistoryEnabled_StillForcesReQuery()
    {
        var settings = CreateHomePageHistorySettings(LastQueryMode.Empty, showHomePage: false);
        var viewModel = CreateViewModel(settings, queryText: string.Empty);
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var calls = await RecordApplyLastQueryModeOnHideAsync(viewModel);

        Assert.That(calls, Is.EqualTo(new[] { (string.Empty, true) }));
    }

    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    public async Task ApplyLastQueryModeOnHideAsync_WhenPreservedQueryIsWhitespace_ForcesReQueryPreservingText(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "   ");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var calls = await RecordApplyLastQueryModeOnHideAsync(viewModel);

        Assert.That(calls, Is.EqualTo(new[] { ("   ", true) }));
    }

    [TestCase(LastQueryMode.Preserved)]
    [TestCase(LastQueryMode.Selected)]
    public async Task ApplyLastQueryModeOnHideAsync_WhenPreservedQueryIsNonEmpty_DoesNotOverwriteQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "existing query");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var calls = await RecordApplyLastQueryModeOnHideAsync(viewModel);

        Assert.That(calls, Is.Empty);
    }

    [TestCase(LastQueryMode.ActionKeywordPreserved)]
    [TestCase(LastQueryMode.ActionKeywordSelected)]
    public async Task ApplyLastQueryModeOnHideAsync_WhenActionKeywordPresent_DoesNotForceReQuery(LastQueryMode mode)
    {
        var viewModel = CreateViewModel(CreateHomePageHistorySettings(mode), queryText: "g search", lastQueryActionKeyword: "g");
        SetPendingHomePageHistoryRefresh(viewModel, true);

        var calls = await RecordApplyLastQueryModeOnHideAsync(viewModel);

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
                var hideCalls = await RecordApplyLastQueryModeOnHideAsync(viewModel);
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

    private static async Task<List<(string QueryText, bool IsReQuery)>> RecordApplyLastQueryModeOnHideAsync(MainViewModel viewModel)
    {
        var calls = new List<(string QueryText, bool IsReQuery)>();
        await viewModel.ApplyLastQueryModeOnHideAsync((text, isReQuery) =>
        {
            calls.Add((text, isReQuery));
            return Task.CompletedTask;
        });
        return calls;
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

        SetField(viewModel, "<Settings>k__BackingField", settings);
        SetField(viewModel, "<Results>k__BackingField", results);
        SetField(viewModel, "_selectedResults", results);
        SetField(viewModel, "_queryText", queryText);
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
        SetField(viewModel, "_pendingHomePageHistoryRefresh", value ? 1 : 0);
    }

    private static bool GetPendingHomePageHistoryRefresh(MainViewModel viewModel)
    {
        var field = typeof(MainViewModel).GetField("_pendingHomePageHistoryRefresh", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        return (int)field.GetValue(viewModel) == 1;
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
