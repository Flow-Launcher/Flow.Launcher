using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Flow.Launcher.Plugin.Explorer.Search.Arke;

/// <summary>
/// The JSON format of Arke's integration API (version 1), sent with <c>arke.exe --api</c>.
/// See https://github.com/Koimsurai/Arke/blob/main/docs/integration.md
/// </summary>
public static class ArkeProtocol
{
    /// <summary>The largest number of hits Arke returns for one search.</summary>
    public const int MaxLimit = 1000;

    // Hits arrive best first. A small score keeps that order in Flow's result list without
    // lifting files above the results of other plugins.
    private const int TopRankScore = 49;

    public static string CreateSearchRequest(string query, int limit) => JsonSerializer.Serialize(new
    {
        v = 1,
        cmd = "search",
        query,
        limit = Math.Clamp(limit, 1, MaxLimit),
        scope = "computer"
    });

    /// <summary>
    /// Tells apart the errors the user can do something about. They all carry the same
    /// error code, so only the message differs.
    /// </summary>
    public static ArkeProblem Classify(string errorMessage)
    {
        if (errorMessage?.Contains("not running", StringComparison.OrdinalIgnoreCase) == true)
            return ArkeProblem.NotRunning;

        return errorMessage?.Contains("index is off", StringComparison.OrdinalIgnoreCase) == true
            ? ArkeProblem.IndexOff
            : ArkeProblem.Other;
    }

    /// <summary>
    /// Reads the reply to a search request.
    /// </summary>
    /// <exception cref="ArkeReplyException">Arke answered with an error.</exception>
    /// <exception cref="JsonException">The text is not a reply of the expected shape.</exception>
    public static List<SearchResult> ParseSearchReply(string reply)
    {
        try
        {
            return ReadHits(reply);
        }
        catch (InvalidOperationException e)
        {
            // thrown by JsonElement for a value of another type than expected
            throw new JsonException("Arke's reply has a value of an unexpected type", e);
        }
    }

    private static List<SearchResult> ReadHits(string reply)
    {
        using var document = JsonDocument.Parse(reply);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Arke's reply is not a JSON object");

        if (root.TryGetProperty("error", out var error))
        {
            throw new ArkeReplyException(
                error.TryGetProperty("message", out var message) ? message.GetString() : error.ToString());
        }

        if (!root.TryGetProperty("hits", out var hits) || hits.ValueKind != JsonValueKind.Array)
            throw new JsonException("Arke's reply has no list of hits");

        var results = new List<SearchResult>(hits.GetArrayLength());

        foreach (var hit in hits.EnumerateArray())
        {
            var path = hit.TryGetProperty("path", out var value) ? value.GetString() : null;
            if (string.IsNullOrEmpty(path))
                continue;

            var isDirectory = hit.TryGetProperty("is_dir", out var flag) && flag.ValueKind == JsonValueKind.True;

            results.Add(new SearchResult
            {
                FullPath = path,
                Type = !isDirectory ? ResultType.File
                    : string.Equals(Path.GetPathRoot(path), path, StringComparison.OrdinalIgnoreCase) ? ResultType.Volume
                    : ResultType.Folder,
                Score = Math.Max(0, TopRankScore - results.Count),
                IsRanked = true
            });
        }

        return results;
    }
}

public enum ArkeProblem
{
    NotRunning,
    IndexOff,
    Other
}

/// <summary>Arke answered a request with an error.</summary>
public class ArkeReplyException : Exception
{
    public ArkeReplyException(string message) : base(message)
    {
    }
}
