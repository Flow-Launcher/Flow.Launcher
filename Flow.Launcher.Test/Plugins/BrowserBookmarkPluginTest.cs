using System.Linq;
using Flow.Launcher.Plugin.BrowserBookmark.Helper;
using Flow.Launcher.Plugin.BrowserBookmark.Models;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class BrowserBookmarkPluginTest
    {
        private static long? FindIcon(string bookmarkUrl, params (string Url, long IconId, long Width)[] pages)
        {
            var matcher = new FaviconMatcher([new Bookmark("Bookmark", bookmarkUrl)]);
            foreach (var (url, iconId, width) in pages)
            {
                matcher.Add(url, iconId, width);
            }

            return matcher.GetMatches().Select(match => (long?)match.IconId).SingleOrDefault();
        }

        [TestCase("https://x.com/home", "https://www.netflix.com/browse")]
        [TestCase("https://go.dev/", "https://mango.dev/")]
        [TestCase("https://t.co/abc", "https://www.microsoft.com/")]
        [TestCase("https://x.com/home", "https://example.org/?redirect=https://x.com/home")]
        public void GivenPageOfAnotherSite_WhenItsUrlContainsTheBookmarkHost_ThenItsIconIsNotUsed(string bookmarkUrl, string pageUrl)
        {
            Assert.That(FindIcon(bookmarkUrl, (pageUrl, 1, 32)), Is.Null);
        }

        [TestCase("https://example.com/a", "https://example.com/b")]
        [TestCase("https://example.com/a", "https://www.example.com/b")]
        [TestCase("https://www.example.com/a", "https://example.com/b")]
        [TestCase("https://example.com/a", "https://docs.example.com/b")]
        [TestCase("http://192.168.0.2/", "http://192.168.0.2:8080/")]
        public void GivenPageOfTheSameSite_ThenItsIconIsUsed(string bookmarkUrl, string pageUrl)
        {
            Assert.That(FindIcon(bookmarkUrl, (pageUrl, 1, 32)), Is.EqualTo(1));
        }

        [Test]
        public void GivenSeveralPages_ThenTheBestFittingPageWinsOverALargerIcon()
        {
            var subdomain = ("https://docs.example.com/", 1L, 256L);
            var host = ("https://example.com:8080/", 2L, 128L);
            var port = ("https://example.com/other", 3L, 64L);
            var page = ("https://example.com/page", 4L, 16L);

            Assert.That(FindIcon("https://example.com/page", subdomain), Is.EqualTo(1));
            Assert.That(FindIcon("https://example.com/page", subdomain, host), Is.EqualTo(2));
            Assert.That(FindIcon("https://example.com/page", subdomain, port, host), Is.EqualTo(3));
            Assert.That(FindIcon("https://example.com/page", page, subdomain, port, host), Is.EqualTo(4));
        }

        [TestCase("https://example.com", "https://example.com/")]
        [TestCase("https://Example.com:443/page#part", "https://example.com/page")]
        public void GivenTheSamePageWrittenDifferently_ThenItsIconWinsOverALargerIcon(string bookmarkUrl, string pageUrl)
        {
            Assert.That(FindIcon(bookmarkUrl, (pageUrl, 1, 16), ("https://example.com/other", 2, 64)), Is.EqualTo(1));
        }

        [Test]
        public void GivenPagesThatFitEqually_ThenTheWidestIconIsUsed()
        {
            Assert.That(FindIcon("https://example.com/", ("https://example.com/a", 1, 16), ("https://example.com/b", 2, 64), ("https://example.com/c", 3, 32)),
                Is.EqualTo(2));
        }

        [TestCase("javascript:alert(1)")]
        [TestCase("place:sort=8&maxResults=10")]
        [TestCase("")]
        public void GivenBookmarkWithoutHost_ThenNoIconIsUsed(string bookmarkUrl)
        {
            Assert.That(FindIcon(bookmarkUrl, ("https://example.com/", 1, 32), ("about:blank", 2, 32)), Is.Null);
        }
    }
}
