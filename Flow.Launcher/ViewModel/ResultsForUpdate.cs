using Flow.Launcher.Plugin;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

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
        public string ID { get; } = Metadata.ID;

        // Tokens of the replaced updates that asked to select the first result
        private IReadOnlyList<CancellationToken> _replacedReSelectTokens = [];

        /// <summary>
        /// Whether this update, or one it replaced, asks to select the first result and is not canceled by now
        /// </summary>
        public readonly bool ShouldReSelectFirstResult =>
            (ReSelectFirstResult && !Token.IsCancellationRequested) ||
            _replacedReSelectTokens.Any(token => !token.IsCancellationRequested);

        /// <summary>
        /// Keep the requests to select the first result of an update that this one replaces, each with its own token
        /// </summary>
        public void KeepReSelectRequests(ResultsForUpdate replaced)
        {
            _replacedReSelectTokens = replaced.ReSelectFirstResult
                ? [.. replaced._replacedReSelectTokens, replaced.Token]
                : replaced._replacedReSelectTokens;
        }
    }
}
