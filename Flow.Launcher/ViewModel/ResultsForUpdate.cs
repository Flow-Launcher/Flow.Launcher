using Flow.Launcher.Plugin;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Flow.Launcher.ViewModel
{
    public record struct ResultsForUpdate(
        IReadOnlyList<Result> Results,
        PluginMetadata Metadata,
        Query Query,
        CancellationToken Token,
        bool ReSelectFirstResult = true,
        bool ShouldClearExistingResults = false)
    {
        private const int UpdateDelayMs = 20;

        internal InitialResultBatch InitialBatch { get; init; }

        internal Task WaitForBatchAsync()
        {
            if (Token.IsCancellationRequested)
                return Task.CompletedTask;

            return InitialBatch?.WaitAsync(UpdateDelayMs, Token) ?? Task.Delay(UpdateDelayMs);
        }

        public string ID { get; } = Metadata.ID;
    }

    internal sealed class InitialResultBatch(int pluginCount)
    {
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining = pluginCount;

        internal bool IsReady => _ready.Task.IsCompleted;

        internal Task WaitAsync(int timeoutMs, CancellationToken token)
        {
            return IsReady ? Task.CompletedTask : Task.WhenAny(_ready.Task, Task.Delay(timeoutMs, token));
        }

        internal bool TryWrite(ChannelWriter<ResultsForUpdate> writer, ResultsForUpdate update)
        {
            if (!IsReady)
                update = update with { InitialBatch = this };

            if (!writer.TryWrite(update))
                return false;

            if (update.Results.Count > 0 || Interlocked.Decrement(ref _remaining) == 0)
                _ready.TrySetResult();

            return true;
        }
    }
}
