using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.WebSearch;
using Flow.Launcher.Plugin.WebSearch.SuggestionSources;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class WebSearchPluginTest
    {
        private static PluginMetadata CreateMetadata()
        {
            var directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, nameof(WebSearchPluginTest));
            Directory.CreateDirectory(Path.Combine(directory, "Images"));
            return new PluginMetadata
            {
                ID = "web-search",
                ExecuteFileName = "WebSearch.dll",
                IcoPath = "web_search.png",
                PluginDirectory = directory,
                PluginSettingsDirectoryPath = directory,
                ActionKeywords = [],
            };
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task InitRegistersOnlyKeywordsOfEnabledSourcesAsync(bool enableGlobalSearch)
        {
            var metadata = CreateMetadata();
            metadata.ActionKeywords = ["*", "disabled", "shared", "stale"];
            var settings = new Settings
            {
                SearchSources =
                [
                    new() { ActionKeyword = "*", Enabled = enableGlobalSearch },
                    new() { ActionKeyword = "disabled", Enabled = false },
                    new() { ActionKeyword = "shared", Enabled = false },
                    new() { ActionKeyword = "shared", Enabled = true },
                    new() { ActionKeyword = "custom", Enabled = true },
                ],
            };
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.LoadSettingJsonStorage<Settings>()).Returns(settings);
            api.Setup(x => x.AddActionKeyword(metadata.ID, It.IsAny<string>()))
                .Callback<string, string>((_, keyword) => metadata.ActionKeywords.Add(keyword));
            api.Setup(x => x.RemoveActionKeyword(metadata.ID, It.IsAny<string>()))
                .Callback<string, string>((_, keyword) => metadata.ActionKeywords.Remove(keyword));

            await new Main().InitAsync(new PluginInitContext(metadata, api.Object));

            string[] expected = enableGlobalSearch ? ["*", "shared", "custom"] : ["shared", "custom"];
            Assert.That(metadata.ActionKeywords, Is.EquivalentTo(expected));
        }

        private static async Task<(Mock<IPublicAPI> Api, List<Result> Results)> QueryAsync(string url)
        {
            var suggestions = new Mock<SuggestionSource>();
            suggestions.Setup(x => x.SuggestionsAsync("a & b", CancellationToken.None)).ReturnsAsync(["a + b"]);
            var settings = new Settings
            {
                SearchSources =
                [
                    new() { Title = "Example", ActionKeyword = "ex", Enabled = true, Url = url, IsPrivateMode = true }
                ],
                EnableSuggestion = true,
                SelectedSuggestion = suggestions.Object,
            };
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.LoadSettingJsonStorage<Settings>()).Returns(settings);
            api.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns((string key) => key);
            var plugin = new Main();
            await plugin.InitAsync(new PluginInitContext(CreateMetadata(), api.Object));
            var results = await plugin.QueryAsync(new Query { ActionKeyword = "ex", Search = "a & b" }, CancellationToken.None);
            return (api, results);
        }

        [TestCase("bad scheme://example.org/?q={q}", 0)]
        [TestCase("bad scheme://example.org/?q={q}", 1)]
        [TestCase("example.org/?q={q}", 0)]
        [TestCase(null, 0)]
        public async Task InvalidSearchUrlKeepsLauncherOpenAsync(string url, int index)
        {
            var (api, results) = await QueryAsync(url);

            Assert.That(results[index].Action(new ActionContext()), Is.False);
            api.Verify(x => x.ShowMsgError("flowlauncher_plugin_websearch_invalid_web_search", "Example"), Times.Once);
            api.Verify(x => x.OpenWebUrl(It.IsAny<string>(), It.IsAny<bool?>()), Times.Never);
            api.Verify(x => x.OpenWebUrl(It.IsAny<Uri>(), It.IsAny<bool?>()), Times.Never);
        }

        [TestCase(0, "a%20%26%20b")]
        [TestCase(1, "a%20%2B%20b")]
        public async Task ValidSearchOpensCopiedUrlInPrivateModeAsync(int index, string escaped)
        {
            var (api, results) = await QueryAsync("https://example.org/?q={q}");
            var url = "https://example.org/?q=" + escaped;

            Assert.That(results[index].ContextData, Is.EqualTo(url));
            Assert.That(results[index].Action(new ActionContext()), Is.True);
            api.Verify(x => x.OpenWebUrl(new Uri(url), true), Times.Once);
        }
    }
}
