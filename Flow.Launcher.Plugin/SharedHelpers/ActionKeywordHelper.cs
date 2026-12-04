using System.Collections.Generic;
using System.Linq;

namespace Flow.Launcher.Plugin.SharedHelpers;

public sealed class ActionKeywordHelper
{
    public static List<string> GetActionKeywords(string keyword)
    {
        var keywords = keyword.Split(Query.ActionKeywordSeparator)
                     .Where(s => !string.IsNullOrEmpty(s))
                     .Distinct()
                     .ToList();
        return keywords;
    }
} 
