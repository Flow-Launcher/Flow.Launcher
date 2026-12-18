using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.BrowserBookmark;
using Flow.Launcher.Plugin.BrowserBookmark.Models;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins;

[TestFixture]
public class BrowserBookmarkTest
{
    private string _tempDirectory;

    private sealed class TestChromiumBookmarkLoader : ChromiumBookmarkLoader
    {
        public List<Bookmark> Load(string browserDataPath, string name) => LoadBookmarks(browserDataPath, name);

        public override List<Bookmark> GetBookmarks() => new();
    }

    [SetUp]
    public void SetUp()
    {
        new Main().Dispose();

        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "FlowLauncher.BrowserBookmarkTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        Main.Context = new PluginInitContext(new PluginMetadata(), new Mock<IPublicAPI>().Object);
        Main._settings = CreateEmptySettings();
        Main._faviconCacheDir = Path.Combine(_tempDirectory, "FaviconCache");
        Directory.CreateDirectory(Main._faviconCacheDir);
        SetInitialized(false);
    }

    [TearDown]
    public void TearDown()
    {
        Main.Context.CurrentPluginMetadata.Disabled = true;
        new Main().Dispose();

        try
        {
            Directory.Delete(_tempDirectory, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Test]
    public void LoadBookmarks_LoadsLegacyBookmarksFile()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks", ("Legacy bookmark", "https://legacy.example"));

        var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

        Assert.That(bookmarks.Select(x => (x.Name, x.Url, x.Source)), Is.EquivalentTo(new[]
        {
            ("Legacy bookmark", "https://legacy.example", "Google Chrome")
        }));
    }

    [Test]
    public void LoadBookmarks_LoadsAccountBookmarksFile()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "AccountBookmarks",
            ("Account bookmark", "https://account.example"));

        var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

        Assert.That(bookmarks.Select(x => (x.Name, x.Url, x.Source)), Is.EquivalentTo(new[]
        {
            ("Account bookmark", "https://account.example", "Google Chrome")
        }));
    }

    [Test]
    public void LoadBookmarks_LoadsBothFiles_WithoutDuplicatingSharedBookmarks()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        var profileDirectory = Path.Combine(dataDirectory, "Default");
        WriteBookmarks(profileDirectory, "Bookmarks",
            ("Local bookmark", "https://local.example"),
            ("Shared bookmark", "https://shared.example"));
        WriteBookmarks(profileDirectory, "AccountBookmarks",
            ("Shared bookmark", "https://shared.example"),
            ("Account bookmark", "https://account.example"));

        var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

        Assert.That(bookmarks.Select(x => (x.Name, x.Url)).Distinct(), Is.EquivalentTo(new[]
        {
            ("Local bookmark", "https://local.example"),
            ("Shared bookmark", "https://shared.example"),
            ("Account bookmark", "https://account.example")
        }));
        Assert.That(bookmarks, Has.Count.EqualTo(3));
    }

    [Test]
    public void LoadBookmarks_LoadsMultipleProfiles_WithExpectedNames()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks", ("Default bookmark", "https://default.example"));
        WriteBookmarks(dataDirectory, "Profile 1", "AccountBookmarks",
            ("Account profile bookmark", "https://account-profile.example"));
        WriteBookmarks(dataDirectory, "Profile 2", "Bookmarks",
            ("Profile 2 local", "https://profile-2-local.example"));
        WriteBookmarks(dataDirectory, "Profile 2", "AccountBookmarks",
            ("Profile 2 account", "https://profile-2-account.example"));

        var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

        Assert.That(bookmarks.Select(x => (x.Name, x.Source)), Is.EquivalentTo(new[]
        {
            ("Default bookmark", "Google Chrome"),
            ("Account profile bookmark", "Google Chrome (Profile 1)"),
            ("Profile 2 local", "Google Chrome (Profile 2)"),
            ("Profile 2 account", "Google Chrome (Profile 2)")
        }));
    }

    [Test]
    public void LoadBookmarks_UnreadableFile_DoesNotPreventOtherFilesOrProfilesFromLoading()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks", ("Default bookmark", "https://default.example"));

        var lockedProfile = Path.Combine(dataDirectory, "Profile 1");
        WriteBookmarks(lockedProfile, "Bookmarks", ("Locked bookmark", "https://locked.example"));
        WriteBookmarks(lockedProfile, "AccountBookmarks", ("Readable bookmark", "https://readable.example"));

        using (new FileStream(
                   Path.Combine(lockedProfile, "Bookmarks"),
                   FileMode.Open,
                   FileAccess.ReadWrite,
                   FileShare.None))
        {
            var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

            Assert.That(bookmarks.Select(x => x.Name), Is.EquivalentTo(new[]
            {
                "Default bookmark",
                "Readable bookmark"
            }));
        }
    }

    [Test]
    public void LoadBookmarks_InvalidFile_DoesNotPreventOtherProfilesFromLoading()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks", ("Default bookmark", "https://default.example"));

        var invalidProfile = Path.Combine(dataDirectory, "Profile 1");
        Directory.CreateDirectory(invalidProfile);
        File.WriteAllText(Path.Combine(invalidProfile, "AccountBookmarks"), "{ not valid json");

        var bookmarks = new TestChromiumBookmarkLoader().Load(dataDirectory, "Google Chrome");

        Assert.That(bookmarks.Select(x => x.Name), Is.EquivalentTo(new[] { "Default bookmark" }));
    }

    [Test]
    public void RegisterBookmarkFile_MonitorsEachFileInTheSameProfileDirectory()
    {
        var profileDirectory = Path.Combine(_tempDirectory, "ChromeData", "Default");
        WriteBookmarks(profileDirectory, "Bookmarks", ("Legacy bookmark", "https://legacy.example"));
        WriteBookmarks(profileDirectory, "AccountBookmarks", ("Account bookmark", "https://account.example"));

        var watchedPaths = new[]
        {
            Path.Combine(profileDirectory, "Bookmarks"),
            Path.Combine(profileDirectory, "AccountBookmarks")
        };

        Main.RegisterBookmarkFile(watchedPaths[0]);
        Main.RegisterBookmarkFile(watchedPaths[1]);
        Main.RegisterBookmarkFile(watchedPaths[0]);

        var watchers = GetWatchers();

        Assert.That(watchers, Has.Count.EqualTo(2));
        Assert.That(watchers.Select(x => x.Path), Is.All.EqualTo(profileDirectory));
        Assert.That(watchers.Select(x => x.Filter), Is.EquivalentTo(new[] { "Bookmarks", "AccountBookmarks" }));
        Assert.That(watchers.All(x => x.EnableRaisingEvents), Is.True);
    }

    [Test]
    public void AccountBookmarksFileCreatedAfterInitialLoad_TriggersAutomaticReload()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks",
            ("Legacy bookmark", "https://legacy.example"));

        var settings = CreateEmptySettings();
        settings.CustomChromiumBrowsers.Add(new CustomBrowser
        {
            Name = "Test Chromium",
            DataDirectoryPath = dataDirectory
        });
        Main._settings = settings;

        var main = new Main();
        Assert.That(GetBookmarkTitles(main), Is.EquivalentTo(new[] { "Legacy bookmark" }));

        WriteBookmarks(dataDirectory, "Default", "AccountBookmarks",
            ("Account bookmark", "https://account.example"));
        WaitUntil(() => GetBookmarkTitles(main).OrderBy(x => x).SequenceEqual(new[]
        {
            "Account bookmark",
            "Legacy bookmark"
        }));
    }

    [Test]
    public void BookmarkFileChanges_TriggerAutomaticReload()
    {
        var dataDirectory = Path.Combine(_tempDirectory, "ChromeData");
        WriteBookmarks(dataDirectory, "Default", "Bookmarks",
            ("Legacy bookmark", "https://legacy.example"));
        WriteBookmarks(dataDirectory, "Default", "AccountBookmarks",
            ("Account bookmark", "https://account.example"));

        var settings = CreateEmptySettings();
        settings.CustomChromiumBrowsers.Add(new CustomBrowser
        {
            Name = "Test Chromium",
            DataDirectoryPath = dataDirectory
        });
        Main._settings = settings;

        var main = new Main();
        Assert.That(GetBookmarkTitles(main), Is.EquivalentTo(new[]
        {
            "Legacy bookmark",
            "Account bookmark"
        }));

        WriteBookmarks(dataDirectory, "Default", "AccountBookmarks",
            ("Account bookmark", "https://account.example"),
            ("New account bookmark", "https://account-new.example"));
        WaitUntil(() => GetBookmarkTitles(main).OrderBy(x => x).SequenceEqual(new[]
        {
            "Account bookmark",
            "Legacy bookmark",
            "New account bookmark"
        }));

        WriteBookmarks(dataDirectory, "Default", "Bookmarks",
            ("Legacy bookmark", "https://legacy.example"),
            ("New legacy bookmark", "https://legacy-new.example"));
        WaitUntil(() => GetBookmarkTitles(main).OrderBy(x => x).SequenceEqual(new[]
        {
            "Account bookmark",
            "Legacy bookmark",
            "New legacy bookmark",
            "New account bookmark"
        }.OrderBy(x => x)));

        File.Delete(Path.Combine(dataDirectory, "Default", "AccountBookmarks"));
        WaitUntil(() => GetBookmarkTitles(main).OrderBy(x => x).SequenceEqual(new[]
        {
            "Legacy bookmark",
            "New legacy bookmark"
        }));

        WriteBookmarks(dataDirectory, "Default", "AccountBookmarks",
            ("Recreated account bookmark", "https://account-recreated.example"));
        WaitUntil(() => GetBookmarkTitles(main).OrderBy(x => x).SequenceEqual(new[]
        {
            "Legacy bookmark",
            "New legacy bookmark",
            "Recreated account bookmark"
        }));
    }

    private static Settings CreateEmptySettings()
    {
        return new Settings
        {
            EnableFavicons = false,
            LoadChromeBookmark = false,
            LoadFirefoxBookmark = false,
            LoadEdgeBookmark = false,
            CustomChromiumBrowsers = new()
        };
    }

    private static void WriteBookmarks(string dataDirectory, string profileName, string fileName,
        params (string Name, string Url)[] bookmarks)
    {
        WriteBookmarks(Path.Combine(dataDirectory, profileName), fileName, bookmarks);
    }

    private static void WriteBookmarks(string profileDirectory, string fileName,
        params (string Name, string Url)[] bookmarks)
    {
        Directory.CreateDirectory(profileDirectory);

        var children = bookmarks.Select(bookmark => new Dictionary<string, object>
        {
            ["type"] = "url",
            ["name"] = bookmark.Name,
            ["url"] = bookmark.Url
        }).ToArray();

        var document = new Dictionary<string, object>
        {
            ["roots"] = new Dictionary<string, object>
            {
                ["bookmark_bar"] = new Dictionary<string, object>
                {
                    ["type"] = "folder",
                    ["name"] = "Bookmarks bar",
                    ["children"] = children
                }
            }
        };

        File.WriteAllText(
            Path.Combine(profileDirectory, fileName),
            JsonSerializer.Serialize(document));
    }

    private static string[] GetBookmarkTitles(Main main)
    {
        try
        {
            return main.Query(new Query { Search = string.Empty })
                .Select(result => result.Title)
                .ToArray();
        }
        catch (Exception)
        {
            // A reload can be swapping the cached list while the test polls it.
            return Array.Empty<string>();
        }
    }

    private static void WaitUntil(Func<bool> condition, int timeoutMilliseconds = 5000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            Thread.Sleep(50);
        }

        Assert.That(condition(), Is.True, "Expected the bookmark change to trigger a reload.");
    }

    private static void SetInitialized(bool initialized)
    {
        typeof(Main)
            .GetField("_initialized", BindingFlags.Static | BindingFlags.NonPublic)!
            .SetValue(null, initialized);
    }

    private static List<FileSystemWatcher> GetWatchers()
    {
        return (List<FileSystemWatcher>)typeof(Main)
            .GetField("Watchers", BindingFlags.Static | BindingFlags.NonPublic)!
            .GetValue(null);
    }
}
