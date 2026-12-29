using Flow.Launcher.Plugin;
using System;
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

    internal sealed class InitialResultBatch(int pluginCount, TimeProvider timeProvider = null)
    {
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
        private long _firstReply = long.MinValue;
        private int _remaining = pluginCount;

        internal bool IsReady => _ready.Task.IsCompleted;

        internal Task WaitAsync(int timeoutMs, CancellationToken token)
        {
            if (IsReady)
                return Task.CompletedTask;

            var start = Volatile.Read(ref _firstReply);
            var remaining = TimeSpan.FromMilliseconds(timeoutMs);
            if (start != long.MinValue)
                remaining -= _clock.GetElapsedTime(start);

            return remaining <= TimeSpan.Zero
                ? Task.CompletedTask
                : Task.WhenAny(_ready.Task, Task.Delay(remaining, token));
        }

        internal bool TryWrite(ChannelWriter<ResultsForUpdate> writer, ResultsForUpdate update)
        {
            if (!IsReady)
                update = update with { InitialBatch = this };

            var timestamp = _clock.GetTimestamp();
            if (!writer.TryWrite(update))
                return false;

            Interlocked.CompareExchange(ref _firstReply, timestamp, long.MinValue);
            if (update.Results.Count > 0 || Interlocked.Decrement(ref _remaining) == 0)
                _ready.TrySetResult();

            return true;
        }
    }
}
