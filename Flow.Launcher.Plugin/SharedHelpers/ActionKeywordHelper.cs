using System.Collections.Generic;
using System.Linq;

namespace Flow.Launcher.Plugin.SharedHelpers;

/// <summary>
/// Provides helpers for action keyword strings.
/// </summary>
public static class ActionKeywordHelper
{
    /// <summary>
    /// Splits a string of action keywords separated by <see cref="Query.ActionKeywordSeparator"/>
    /// into distinct, non-empty keywords.
    /// </summary>
    /// <param name="keyword">Action keyword text.</param>
    /// <returns>List of action keywords.</returns>
    public static List<string> SplitActionKeyword(string keyword)
    {
        if (string.IsNullOrEmpty(keyword))
            return [];

        return keyword.Split(Query.ActionKeywordSeparator)
                      .Where(s => !string.IsNullOrEmpty(s))
                      .Distinct()
                      .ToList();
    }

    /// <summary>
    /// Checks whether the action keyword text contains the specified action keyword.
    /// </summary>
    /// <param name="actionKeywordStr">Action keyword text.</param>
    /// <param name="action">Action keyword to find.</param>
    /// <returns>True if the action keyword text contains the action keyword.</returns>
    public static bool ContainsActionKeyword(string actionKeywordStr, string action)
    {
        return SplitActionKeyword(actionKeywordStr).Contains(action);
    }

    /// <summary>
    /// Checks whether the action keyword text contains any of the specified action keywords.
    /// </summary>
    /// <param name="actionKeywordStr">Action keyword text.</param>
    /// <param name="actionKeywords">Action keywords to find.</param>
    /// <returns>True if the action keyword text contains any of the action keywords.</returns>
    public static bool ContainsAnyActionKeyword(string actionKeywordStr, IEnumerable<string> actionKeywords)
    {
        var keywords = SplitActionKeyword(actionKeywordStr);
        return actionKeywords.Any(keywords.Contains);
    }
}
