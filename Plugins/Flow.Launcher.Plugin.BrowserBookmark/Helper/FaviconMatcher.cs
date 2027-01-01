using System;
using System.Collections.Generic;
using System.Linq;
using Flow.Launcher.Plugin.BrowserBookmark.Models;

namespace Flow.Launcher.Plugin.BrowserBookmark.Helper;

/// <summary>
/// Finds the favicon for each bookmark in one pass over the pages that the browser stored favicons for.
/// </summary>
public class FaviconMatcher
{
    // How well a page fits a bookmark. A better fit wins over a larger icon.
    private enum Fit
    {
        None,
        Subdomain,
        SameHost,
        SameHostAndPort,
        SamePage
    }

    private sealed class Candidate(Bookmark bookmark, Uri uri)
    {
        public Bookmark Bookmark { get; } = bookmark;
        public Uri Uri { get; } = uri;
        public Fit Fit { get; set; }
        public long IconId { get; set; }
        public long Width { get; set; }
    }

    private readonly ILookup<string, Candidate> _candidates;

    public FaviconMatcher(IEnumerable<Bookmark> bookmarks)
    {
        _candidates = bookmarks
            .Select(bookmark => Uri.TryCreate(bookmark.Url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host)
                ? new Candidate(bookmark, uri)
                : null)
            .Where(candidate => candidate != null)
            .ToLookup(candidate => WithoutWww(candidate.Uri.Host));
    }

    /// <summary>
    /// Offers an icon that the browser stored for a page to the bookmarks it fits.
    /// </summary>
    public void Add(string pageUrl, long iconId, long width)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var page) || string.IsNullOrEmpty(page.Host))
            return;

        var host = WithoutWww(page.Host);

        foreach (var candidate in _candidates[host])
        {
            var fit = candidate.Bookmark.Url == pageUrl ? Fit.SamePage
                : candidate.Uri.Port == page.Port ? Fit.SameHostAndPort
                : Fit.SameHost;
            Offer(candidate, fit, iconId, width);
        }

        if (page.HostNameType != UriHostNameType.Dns)
            return;

        // a.b.example.com is a subdomain of b.example.com and example.com
        for (var dot = host.IndexOf('.'); dot >= 0; dot = host.IndexOf('.', dot + 1))
        {
            foreach (var candidate in _candidates[host[(dot + 1)..]])
            {
                Offer(candidate, Fit.Subdomain, iconId, width);
            }
        }
    }

    /// <summary>
    /// The bookmarks that an icon was found for.
    /// </summary>
    public IEnumerable<(Bookmark Bookmark, string Host, long IconId)> GetMatches()
    {
        return _candidates
            .SelectMany(candidates => candidates)
            .Where(candidate => candidate.Fit != Fit.None)
            .Select(candidate => (candidate.Bookmark, candidate.Uri.Host, candidate.IconId));
    }

    private static void Offer(Candidate candidate, Fit fit, long iconId, long width)
    {
        if (fit < candidate.Fit || (fit == candidate.Fit && width <= candidate.Width))
            return;

        candidate.Fit = fit;
        candidate.IconId = iconId;
        candidate.Width = width;
    }

    private static string WithoutWww(string host)
    {
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }
}
