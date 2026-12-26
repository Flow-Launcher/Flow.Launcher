using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin;
using Flow.Launcher.ViewModel;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ResultsViewModelSelectionTest
{
    private static readonly PluginMetadata LivePlugin = new() { ID = "live", Name = "Live", IcoPath = "", ActionKeywords = [] };
    private static readonly PluginMetadata OtherPlugin = new() { ID = "other", Name = "Other", IcoPath = "", ActionKeywords = [] };

    private IPublicAPI _originalApi;

    [SetUp]
    public void SetUp()
    {
        _originalApi = App.API;
        SetApi(Mock.Of<IPublicAPI>());
    }

    [TearDown]
    public void TearDown() => SetApi(_originalApi);

    [Test]
    public void SelectionFollowsUpdatedResultWithSameRecordKey()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Live("a", 30, "10%"), Live("b", 20, "10%"), Live("c", 10, "10%"));
        Select(viewModel, listBox, 1);

        // The text changes and "b" moves to the end
        Update(viewModel, false, LivePlugin, Live("a", 30, "11%"), Live("c", 20, "11%"), Live("b", 10, "11%"));

        AssertSelected(viewModel, listBox, 2, "b 11%");
    }

    [Test]
    public void SelectionFollowsUpdatedResultWithSameTitleWhenThereIsNoRecordKey()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Plain("a", 30), Plain("b", 20), Plain("c", 10));
        Select(viewModel, listBox, 1);

        Update(viewModel, false, LivePlugin, Plain("a", 30), Plain("c", 20), Plain("b", 10));

        AssertSelected(viewModel, listBox, 2, "b");
    }

    [Test]
    public void SelectionPrefersSameRecordKeyOverSameTitle()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Live("a", 30, "10%"), Live("b", 20, "10%"));
        Select(viewModel, listBox, 1);

        // A result without a key has the old title of "b" and comes first
        Update(viewModel, false, LivePlugin, Plain("b 10%", 30), Live("b", 20, "11%"));

        AssertSelected(viewModel, listBox, 1, "b 11%");
    }

    [Test]
    public void SelectionStaysAtSamePositionWhenUpdatedResultCannotBeRecognized()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Plain("a 10%", 30), Plain("b 10%", 20), Plain("c 10%", 10));
        Select(viewModel, listBox, 1);

        Update(viewModel, false, LivePlugin, Plain("a 11%", 30), Plain("b 11%", 20), Plain("c 11%", 10));

        AssertSelected(viewModel, listBox, 1, "b 11%");
    }

    [Test]
    public void SelectionMovesToLastResultWhenListBecomesShorter()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Plain("a", 30), Plain("b", 20), Plain("c", 10));
        Select(viewModel, listBox, 2);

        Update(viewModel, false, LivePlugin, Plain("a", 30), Plain("b", 20));

        AssertSelected(viewModel, listBox, 1, "b");
    }

    [Test]
    public void SelectionStaysOnResultOfAnotherPlugin()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, OtherPlugin, new Result { Title = "other", PluginID = OtherPlugin.ID, Score = 15 });
        Update(viewModel, true, LivePlugin, Live("a", 20, "10%"));
        Select(viewModel, listBox, 1);

        Update(viewModel, false, LivePlugin, Live("a", 20, "11%"), Live("b", 18, "11%"));

        AssertSelected(viewModel, listBox, 2, "other");
    }

    [Test]
    public void SelectionSurvivesManyUpdatesOfLongList()
    {
        // ResultCollection adds the items in bulk after the tenth update of a long list
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, LongList(0));
        Select(viewModel, listBox, 25);

        for (var i = 1; i <= 15; i++)
        {
            Update(viewModel, false, LivePlugin, LongList(i));
            AssertSelected(viewModel, listBox, 25, $"item25 {i}%");
        }

        static Result[] LongList(int percent) =>
            Enumerable.Range(0, 40).Select(n => Live($"item{n}", 100 - n, $"{percent}%")).ToArray();
    }

    [Test]
    public void SelectionIsKeptWhenListBoxHasNotHandledThePreviousUpdateYet()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Live("a", 30, "10%"), Live("b", 20, "10%"));
        Select(viewModel, listBox, 1);

        // The query results select "a", the plugin then moves it down before the UI thread has seen the first change
        Update(viewModel,
            (true, [Live("a", 30, "11%"), Live("b", 20, "11%")]),
            (false, [Live("b", 30, "12%"), Live("a", 20, "12%"), Live("c", 10, "12%")]));

        AssertSelected(viewModel, listBox, 1, "a 12%");
        Assert.That(listBox.Items.Cast<ResultViewModel>().Select(r => r.Result.Title), Is.EqualTo(new[] { "b 12%", "a 12%", "c 12%" }));
    }

    [Test]
    public void UpdateIsDroppedWhenDispatcherShutsDownBeforeHandlingIt()
    {
        ResultsViewModel viewModel = null;
        Task update = null;
        var posted = false;
        // The other tests still need the dispatcher of the test thread
        var uiThread = new Thread(() =>
        {
            (viewModel, _) = CreateBoundViewModel();
            using var updatePosted = new ManualResetEventSlim();
            Dispatcher.CurrentDispatcher.Hooks.OperationPosted += (_, _) => updatePosted.Set();
            update = Task.Run(() => AddResults(viewModel, false, LivePlugin, [Plain("a", 10)]));
            posted = updatePosted.Wait(TimeSpan.FromSeconds(10));
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.Start();
        uiThread.Join();

        Assert.That(posted, Is.True);
        Assert.That(() => update.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult(), Throws.Nothing);
        Assert.That(viewModel.Results, Is.Empty);
    }

    [Test]
    public void FirstResultIsSelectedByDefault()
    {
        var (viewModel, listBox) = CreateBoundViewModel();
        Update(viewModel, true, LivePlugin, Live("a", 30, "10%"), Live("b", 20, "10%"));
        Select(viewModel, listBox, 1);

        Update(viewModel, true, LivePlugin, Live("a", 30, "11%"), Live("b", 20, "11%"));

        AssertSelected(viewModel, listBox, 0, "a 11%");
    }

    [Test]
    public void ReplacedUpdateKeepsItsRequestUntilItsOwnTokenIsCanceled()
    {
        using var query = new CancellationTokenSource();
        using var plugin = new CancellationTokenSource();
        var queryResults = new ResultsForUpdate([], LivePlugin, null, query.Token);
        var firstUpdate = new ResultsForUpdate([], LivePlugin, null, plugin.Token, false);
        var secondUpdate = new ResultsForUpdate([], LivePlugin, null, plugin.Token, false);

        firstUpdate.KeepReSelectRequests(queryResults);
        secondUpdate.KeepReSelectRequests(firstUpdate);
        Assert.That(secondUpdate.ShouldReSelectFirstResult, Is.True);

        query.Cancel();
        Assert.That(secondUpdate.ShouldReSelectFirstResult, Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PluginUpdatePassesOnReSelectFirstResult(bool reSelect)
    {
        var query = new Query();
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        // The constructor needs the whole application, the event handler only needs these two fields
        var viewModel = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        SetField(viewModel, "_updateQuery", query);
        SetField(viewModel, "_resultsUpdateChannelWriter", channel.Writer);
        var plugin = new Mock<IAsyncPlugin>();
        var updated = plugin.As<IResultUpdated>();
        viewModel.RegisterResultsUpdatedEvent(new PluginPair { Plugin = plugin.Object, Metadata = LivePlugin });

        updated.Raise(p => p.ResultsUpdated += null, plugin.Object, new ResultUpdatedEventArgs
        {
            Query = query,
            Results = [Live("a", 10, "10%")],
            ReSelectFirstResult = reSelect
        });

        Assert.That(channel.Reader.TryRead(out var update), Is.True);
        Assert.That(update.ReSelectFirstResult, Is.EqualTo(reSelect));
    }

    [Test]
    public void PluginUpdateSelectsFirstResultByDefault() =>
        Assert.That(new ResultUpdatedEventArgs().ReSelectFirstResult, Is.True);

    private static Result Live(string key, int score, string text) =>
        new() { Title = $"{key} {text}", RecordKey = key, PluginID = LivePlugin.ID, Score = score };

    private static Result Plain(string title, int score) =>
        new() { Title = title, PluginID = LivePlugin.ID, Score = score };

    private static (ResultsViewModel, ListBox) CreateBoundViewModel()
    {
        var viewModel = new ResultsViewModel(new Settings(), null);

        // The same selection bindings as in ResultListBox.xaml
        var listBox = new ListBox { IsSynchronizedWithCurrentItem = true, DataContext = viewModel };
        listBox.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(viewModel.Results)));
        listBox.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty,
            new Binding(nameof(viewModel.SelectedIndex)) { Mode = BindingMode.TwoWay });
        listBox.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            new Binding(nameof(viewModel.SelectedItem)) { Mode = BindingMode.TwoWay });
        ProcessDispatcher();
        return (viewModel, listBox);
    }

    private static void Update(ResultsViewModel viewModel, bool reselect, PluginMetadata metadata, params Result[] results) =>
        RunInBackground(() => AddResults(viewModel, reselect, metadata, results));

    private static void Update(ResultsViewModel viewModel, params (bool Reselect, Result[] Results)[] updates) =>
        RunInBackground(() =>
        {
            foreach (var (reselect, results) in updates)
                AddResults(viewModel, reselect, LivePlugin, results);
        });

    private static void AddResults(ResultsViewModel viewModel, bool reselect, PluginMetadata metadata, Result[] results) =>
        viewModel.AddResults(
            new List<ResultsForUpdate> { new(results, metadata, new Query(), CancellationToken.None, reselect) },
            CancellationToken.None, reselect);

    // Results are always updated from a background thread
    private static void RunInBackground(Action action)
    {
        var update = Task.Run(action);
        while (!update.IsCompleted)
            ProcessDispatcher();
        update.GetAwaiter().GetResult();
        ProcessDispatcher();
    }

    private static void Select(ResultsViewModel viewModel, ListBox listBox, int index)
    {
        viewModel.SelectedIndex = index;
        ProcessDispatcher();
        Assert.That(listBox.SelectedIndex, Is.EqualTo(index));
        Assert.That(viewModel.SelectedItem, Is.SameAs(viewModel.Results[index]));
    }

    private static void AssertSelected(ResultsViewModel viewModel, ListBox listBox, int index, string title)
    {
        Assert.Multiple(() =>
        {
            Assert.That((listBox.SelectedItem as ResultViewModel)?.Result.Title, Is.EqualTo(title));
            Assert.That(listBox.SelectedIndex, Is.EqualTo(index));
            Assert.That(viewModel.SelectedItem?.Result.Title, Is.EqualTo(title));
            Assert.That(viewModel.SelectedIndex, Is.EqualTo(index));
        });
    }

    private static void ProcessDispatcher() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void SetField(MainViewModel viewModel, string name, object value) =>
        typeof(MainViewModel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(viewModel, value);

    private static void SetApi(IPublicAPI api) =>
        typeof(App).GetProperty(nameof(App.API))!.GetSetMethod(true)!.Invoke(null, [api]);
}
