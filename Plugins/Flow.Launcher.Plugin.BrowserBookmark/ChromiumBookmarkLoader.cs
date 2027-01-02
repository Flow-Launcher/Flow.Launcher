using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Flow.Launcher.Plugin.BrowserBookmark.Helper;
using Flow.Launcher.Plugin.BrowserBookmark.Models;
using Microsoft.Data.Sqlite;

namespace Flow.Launcher.Plugin.BrowserBookmark;

public abstract class ChromiumBookmarkLoader : IBookmarkLoader
{
    private static readonly string ClassName = nameof(ChromiumBookmarkLoader);

    private readonly string _faviconCacheDir;

    protected ChromiumBookmarkLoader()
    {
        _faviconCacheDir = Main._faviconCacheDir;
    }

    public abstract List<Bookmark> GetBookmarks();

    protected List<Bookmark> LoadBookmarks(string browserDataPath, string name)
    {
        var bookmarks = new List<Bookmark>();
        if (!Directory.Exists(browserDataPath)) return bookmarks;
        var paths = Directory.GetDirectories(browserDataPath);

        foreach (var profile in paths)
        {
            var bookmarkPath = Path.Combine(profile, "Bookmarks");
            if (!File.Exists(bookmarkPath))
                continue;

            // Register bookmark file monitoring (direct call to Main.RegisterBookmarkFile)
            try
            {
                if (File.Exists(bookmarkPath))
                {
                    Main.RegisterBookmarkFile(bookmarkPath);
                }
            }
            catch (Exception ex)
            {
                Main.Context.API.LogException(ClassName, $"Failed to register bookmark file monitoring: {bookmarkPath}", ex);
                continue;
            }

            var source = name + (Path.GetFileName(profile) == "Default" ? "" : $" ({Path.GetFileName(profile)})");
            List<Bookmark> profileBookmarks;
            try
            {
                profileBookmarks = LoadBookmarksFromFile(bookmarkPath, source);
            }
            catch (Exception ex)
            {
                // Skip a profile whose bookmarks cannot be read, e.g. locked or access denied.
                Main.Context.API.LogException(ClassName, $"Failed to load bookmarks: {bookmarkPath}", ex);
                continue;
            }

            // Load favicons after loading bookmarks
            if (Main._settings.EnableFavicons)
            {
                var faviconDbPath = Path.Combine(profile, "Favicons");
                if (File.Exists(faviconDbPath))
                {
                    Main.Context.API.StopwatchLogInfo(ClassName, $"Load {profileBookmarks.Count} favicons cost", () =>
                    {
                        LoadFaviconsFromDb(faviconDbPath, profileBookmarks);
                    });
                }
            }

            bookmarks.AddRange(profileBookmarks);
        }

        return bookmarks;
    }

    protected static List<Bookmark> LoadBookmarksFromFile(string path, string source)
    {
        var bookmarks = new List<Bookmark>();

        if (!File.Exists(path))
            return bookmarks;

        using var jsonDocument = JsonDocument.Parse(File.ReadAllText(path));
        if (!jsonDocument.RootElement.TryGetProperty("roots", out var rootElement))
            return bookmarks;
        EnumerateRoot(rootElement, bookmarks, source);
        return bookmarks;
    }

    private static void EnumerateRoot(JsonElement rootElement, ICollection<Bookmark> bookmarks, string source)
    {
        foreach (var folder in rootElement.EnumerateObject())
        {
            if (folder.Value.ValueKind != JsonValueKind.Object)
                continue;

            // Fix for Opera. It stores bookmarks slightly different than chrome.
            if (folder.Name == "custom_root")
                EnumerateRoot(folder.Value, bookmarks, source);
            else
                EnumerateFolderBookmark(folder.Value, bookmarks, source);
        }
    }

    private static void EnumerateFolderBookmark(JsonElement folderElement, ICollection<Bookmark> bookmarks,
        string source)
    {
        if (!folderElement.TryGetProperty("children", out var childrenElement))
            return;
        foreach (var subElement in childrenElement.EnumerateArray())
        {
            if (subElement.TryGetProperty("type", out var type))
            {
                switch (type.GetString())
                {
                    case "folder":
                    case "workspace": // Edge Workspace
                        EnumerateFolderBookmark(subElement, bookmarks, source);
                        break;
                    default:
                        bookmarks.Add(new Bookmark(
                            subElement.GetProperty("name").GetString(),
                            subElement.GetProperty("url").GetString(),
                            source));
                        break;
                }
            }
            else
            {
                Main.Context.API.LogError(ClassName, $"type property not found for {subElement.GetString()}");
            }
        }
    }

    private void LoadFaviconsFromDb(string dbPath, List<Bookmark> bookmarks)
    {
        if (bookmarks.Count == 0)
            return;

        FaviconHelper.LoadFaviconsFromDb(_faviconCacheDir, dbPath, (tempDbPath) =>
        {
            // Use read-only connection to avoid locking issues
            // Do not use pooling so that we do not need to clear pool: https://github.com/dotnet/efcore/issues/26580
            using var connection = new SqliteConnection($"Data Source={tempDbPath};Mode=ReadOnly;Pooling=false");
            connection.Open();

            // Read the page list only once, because it can hold many thousands of pages
            var matcher = new FaviconMatcher(bookmarks);
            using (var pagesCommand = connection.CreateCommand())
            {
                pagesCommand.CommandText = @"
                    SELECT m.page_url, m.icon_id, b.width
                    FROM icon_mapping m
                    JOIN favicon_bitmaps b ON b.icon_id = m.icon_id";

                using var reader = pagesCommand.ExecuteReader();
                while (reader.Read())
                {
                    matcher.Add(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2));
                }
            }

            using var iconCommand = connection.CreateCommand();
            iconCommand.CommandText = @"
                SELECT image_data
                FROM favicon_bitmaps
                WHERE icon_id = @id
                ORDER BY width DESC
                LIMIT 1";
            var idParameter = iconCommand.Parameters.Add("@id", SqliteType.Integer);

            FaviconHelper.SetFavicons(matcher, (host, iconId) =>
            {
                idParameter.Value = iconId;
                if (iconCommand.ExecuteScalar() is not byte[] { Length: > 0 } imageData)
                    return null;

                var faviconPath = Path.Combine(_faviconCacheDir, $"chromium_{host}_{iconId}.png");
                FaviconHelper.SaveBitmapData(imageData, faviconPath);
                return faviconPath;
            });
        });
    }
}
