using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin;
using Flow.Launcher.ViewModel;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class InitialResultBatchTest
{
    [Test]
    public void FirstMatchReleasesEarlierEmptyReplies()
    {
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var batch = new InitialResultBatch(3, new TestClock());
        var first = Queue(channel, batch, false);
        Assert.That(first.InitialBatch.IsReady, Is.False);

        var match = Queue(channel, batch, true);
        Assert.That(first.WaitForBatchAsync().IsCompletedSuccessfully, Is.True);
        Assert.That(match.Results, Has.Count.EqualTo(1));
        Assert.That(Queue(channel, batch, false).InitialBatch, Is.Null);
    }

    [TestCase(1)]
    [TestCase(3)]
    public void LastEmptyReplyReleasesTheBatch(int count)
    {
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var batch = new InitialResultBatch(count, new TestClock());
        for (var i = 0; i < count; i++)
        {
            var reply = Queue(channel, batch, false);
            Assert.That(reply.InitialBatch.IsReady, Is.EqualTo(i == count - 1));
        }
    }

    [Test]
    public void MatchDoesNotWaitForSlowerPlugins()
    {
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var match = Queue(channel, new InitialResultBatch(2), true);
        Assert.That(match.WaitForBatchAsync().IsCompletedSuccessfully, Is.True);
    }

    [Test]
    public async Task EmptyReplyCannotWaitIndefinitelyForAnotherPluginAsync()
    {
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var first = Queue(channel, new InitialResultBatch(2), false);
        await first.WaitForBatchAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(first.InitialBatch.IsReady, Is.False);
    }

    [Test]
    public async Task CancellingOneQueryDoesNotReleaseTheNextAsync()
    {
        using var source = new CancellationTokenSource();
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var previous = Queue(channel, new InitialResultBatch(2), false, source.Token);
        var current = Queue(channel, new InitialResultBatch(2), false);

        var waiting = previous.InitialBatch.WaitAsync(TimeSpan.FromSeconds(30), source.Token);
        await source.CancelAsync();
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(previous.InitialBatch.IsReady, Is.False);
        Assert.That(current.InitialBatch.IsReady, Is.False);
    }

    [Test]
    public void ABackloggedReaderDoesNotRestartTheBatchDelay()
    {
        var clock = new TestClock();
        var batch = new InitialResultBatch(3, clock);
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();

        var first = Queue(channel, batch, false);
        clock.Now = 15;
        var second = Queue(channel, batch, false);
        clock.Now = 20;

        Assert.That(first.WaitForBatchAsync().IsCompletedSuccessfully, Is.True);
        Assert.That(second.WaitForBatchAsync().IsCompletedSuccessfully, Is.True);
        Assert.That(batch.IsReady, Is.False);
    }

    [Test]
    public void ReplyAtTheDeadlineUsesTheRegularBatchDelay()
    {
        var clock = new TestClock();
        var batch = new InitialResultBatch(3, clock);
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        Queue(channel, batch, false);

        clock.Now = 20;
        Assert.That(Queue(channel, batch, true).InitialBatch, Is.Null);
    }

    [Test]
    public void ReaderSeesTheDeadlineBeforeTryWriteReturns()
    {
        var clock = new TestClock();
        var batch = new InitialResultBatch(2, clock);
        var writer = new Mock<ChannelWriter<ResultsForUpdate>>();
        writer.Setup(w => w.TryWrite(It.IsAny<ResultsForUpdate>())).Returns((ResultsForUpdate update) =>
        {
            clock.Now = 20;
            return update.WaitForBatchAsync().IsCompletedSuccessfully;
        });
        var first = new ResultsForUpdate([], new PluginMetadata { ID = "first" }, new Query(), default);

        Assert.That(batch.TryWrite(writer.Object, first), Is.True);
    }

    [Test]
    public void RejectedWriteDoesNotStartTheBatch()
    {
        var clock = new TestClock();
        var batch = new InitialResultBatch(2, clock);
        var rejected = Channel.CreateUnbounded<ResultsForUpdate>();
        rejected.Writer.Complete();
        var first = new ResultsForUpdate([], new PluginMetadata { ID = "first" }, new Query(), default);
        Assert.That(batch.TryWrite(rejected.Writer, first), Is.False);

        clock.Now = 40;
        var channel = Channel.CreateUnbounded<ResultsForUpdate>();
        var queued = Queue(channel, batch, false);
        Assert.That(queued.InitialBatch, Is.SameAs(batch));
        Assert.That(batch.IsReady, Is.False);
    }

    private sealed class TestClock : TimeProvider
    {
        public long Now { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Now;
    }

    [TestCase("other", false, false, false)]
    [TestCase("current", false, false, true)]
    [TestCase("other", true, false, true)]
    [TestCase("other", false, true, true)]
    [Apartment(ApartmentState.STA)]
    public void OnlySkipEmptyRepliesThatCannotChangeTheList(string pluginId, bool clear, bool match, bool expected)
    {
        var settings = new Settings();
        var viewModel = new ResultsViewModel(settings, null);
        var result = new Result { PluginID = "current", Title = "Match" };
        viewModel.Results.Add(new ResultViewModel(result, settings));

        Result[] results = match ? [new Result { Title = "New" }] : [];
        var update = new ResultsForUpdate(results, new PluginMetadata { ID = pluginId }, new Query(), default,
            ShouldClearExistingResults: clear);

        Assert.That(viewModel.HasResultChanges([update]), Is.EqualTo(expected));
    }

    [TestCase(Visibility.Visible, true)]
    [TestCase(Visibility.Collapsed, false)]
    [Apartment(ApartmentState.STA)]
    public void EmptyRepliesStillUpdateAnEmptyVisiblePanel(Visibility visibility, bool expected)
    {
        var viewModel = new ResultsViewModel { Visibility = visibility };
        var update = new ResultsForUpdate([], new PluginMetadata { ID = "other" }, new Query(), default);

        Assert.That(viewModel.HasResultChanges([update]), Is.EqualTo(expected));
    }

    private static ResultsForUpdate Queue(Channel<ResultsForUpdate> channel, InitialResultBatch batch,
        bool hasResults, CancellationToken token = default)
    {
        Result[] results = hasResults ? [new Result { Title = "Match" }] : [];
        var update = new ResultsForUpdate(results, new PluginMetadata { ID = "sample" }, new Query(), token);
        Assert.That(batch.TryWrite(channel.Writer, update), Is.True);
        Assert.That(channel.Reader.TryRead(out var queued), Is.True);
        return queued;
    }
}
