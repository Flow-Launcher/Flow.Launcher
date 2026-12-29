using System;
using System.Collections.Generic;
using System.IO;
using Flow.Launcher.Plugin.BrowserBookmark;
using Flow.Launcher.Plugin.BrowserBookmark.Models;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class BrowserBookmarkTest
    {
        private sealed class TestChromiumBookmarkLoader : ChromiumBookmarkLoader
        {
            private readonly string _dataPath;

            public TestChromiumBookmarkLoader(string dataPath)
            {
                _dataPath = dataPath;
            }

            public override List<Bookmark> GetBookmarks() => LoadBookmarks(_dataPath, "Chrome");
        }

        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "FlowLauncherBookmarkTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_tempDir, "Default"));
        }

        [TearDown]
        public void TearDown()
        {
            // LoadBookmarks registers static FileSystemWatchers on the temp files; release them
            // before deleting the directory so the fixture leaks no handles.
            new Main().Dispose();

            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void LoadBookmarks_LoadsAccountBookmarksWhenBookmarksFileIsMissing()
        {
            var accountBookmarksPath = Path.Combine(_tempDir, "Default", "AccountBookmarks");
            File.WriteAllText(accountBookmarksPath, """
            {
              "roots": {
                "bookmark_bar": {
                  "children": [
                    { "type": "url", "name": "Example One", "url": "https://example.com/1" },
                    { "type": "url", "name": "Example Two", "url": "https://example.com/2" }
                  ]
                }
              }
            }
            """);

            var loader = new TestChromiumBookmarkLoader(_tempDir);
            var results = loader.GetBookmarks();

            Assert.That(results, Has.Count.EqualTo(2));
            Assert.That(results[0].Name, Is.EqualTo("Example One"));
            Assert.That(results[1].Url, Is.EqualTo("https://example.com/2"));
        }

        [Test]
        public void LoadBookmarks_MergesAndDeduplicatesBookmarksAndAccountBookmarks()
        {
            File.WriteAllText(Path.Combine(_tempDir, "Default", "Bookmarks"), """
            {
              "roots": {
                "bookmark_bar": {
                  "children": [
                    { "type": "url", "name": "Shared", "url": "https://example.com/shared" },
                    { "type": "url", "name": "Local Only", "url": "https://example.com/local" }
                  ]
                }
              }
            }
            """);
            File.WriteAllText(Path.Combine(_tempDir, "Default", "AccountBookmarks"), """
            {
              "roots": {
                "bookmark_bar": {
                  "children": [
                    { "type": "url", "name": "Shared Account", "url": "HTTPS://EXAMPLE.COM/shared" },
                    { "type": "url", "name": "Account Only", "url": "https://example.com/account" }
                  ]
                }
              }
            }
            """);

            var loader = new TestChromiumBookmarkLoader(_tempDir);
            var results = loader.GetBookmarks();

            Assert.That(results, Has.Count.EqualTo(3));
            Assert.That(results.ConvertAll(b => b.Url), Is.EqualTo(new[]
            {
                "https://example.com/shared",
                "https://example.com/local",
                "https://example.com/account",
            }));
        }
    }
}
