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
        internal static readonly TimeSpan UpdateDelay = TimeSpan.FromMilliseconds(20);

        internal InitialResultBatch InitialBatch { get; init; }

        internal Task WaitForBatchAsync()
        {
            if (Token.IsCancellationRequested)
                return Task.CompletedTask;

            return InitialBatch?.WaitAsync(UpdateDelay, Token) ?? Task.Delay(UpdateDelay);
        }

        public string ID { get; } = Metadata.ID;
    }

    internal sealed class InitialResultBatch(int pluginCount, TimeProvider timeProvider = null)
    {
        private readonly Lock _writeLock = new();
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
        private long _firstReply = long.MinValue;
        private int _remaining = pluginCount;

        internal bool IsReady => _ready.Task.IsCompleted;

        internal Task WaitAsync(TimeSpan timeout, CancellationToken token)
        {
            if (IsReady)
                return Task.CompletedTask;

            var start = Volatile.Read(ref _firstReply);
            var remaining = timeout;
            if (start != long.MinValue)
                remaining -= _clock.GetElapsedTime(start);

            return remaining <= TimeSpan.Zero
                ? Task.CompletedTask
                : Task.WhenAny(_ready.Task, Task.Delay(remaining, token));
        }

        internal bool TryWrite(ChannelWriter<ResultsForUpdate> writer, ResultsForUpdate update)
        {
            lock (_writeLock)
            {
                var first = _firstReply == long.MinValue;
                if (IsReady || !first && _clock.GetElapsedTime(_firstReply) >= ResultsForUpdate.UpdateDelay)
                    return writer.TryWrite(update);

                if (first)
                    Volatile.Write(ref _firstReply, _clock.GetTimestamp());

                if (!writer.TryWrite(update with { InitialBatch = this }))
                {
                    if (first)
                        Volatile.Write(ref _firstReply, long.MinValue);
                    return false;
                }

                if (update.Results.Count > 0 || --_remaining == 0)
                    _ready.TrySetResult();

                return true;
            }
        }
    }
}
