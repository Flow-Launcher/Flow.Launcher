using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.WebSearch;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class WebSearchPluginTest
    {
        [TestCase(true)]
        [TestCase(false)]
        public async Task InitRegistersOnlyKeywordsOfEnabledSourcesAsync(bool enableGlobalSearch)
        {
            var directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, nameof(WebSearchPluginTest));
            Directory.CreateDirectory(Path.Combine(directory, "Images"));
            var metadata = new PluginMetadata
            {
                ID = "web-search",
                ExecuteFileName = "WebSearch.dll",
                IcoPath = "web_search.png",
                PluginDirectory = directory,
                PluginSettingsDirectoryPath = directory,
                ActionKeywords = ["*", "disabled", "shared", "stale"],
            };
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

        [TestCase("y", "cats", true, "YouTube")]
        [TestCase("y", "", true, "YouTube")]
        [TestCase("", "cats", true, "DuckDuckGo")]
        [TestCase("y", "cats", false, "DuckDuckGo")]
        public async Task QueryUsesGlobalSourceOnlyWithoutMatchingKeywordAsync(
            string actionKeyword, string search, bool enableKeywordSource, string expectedSource)
        {
            var directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, nameof(WebSearchPluginTest));
            Directory.CreateDirectory(Path.Combine(directory, "Images"));
            var metadata = new PluginMetadata
            {
                ID = "web-search",
                ExecuteFileName = "WebSearch.dll",
                IcoPath = "web_search.png",
                PluginDirectory = directory,
                PluginSettingsDirectoryPath = directory,
                ActionKeywords = ["*", "y"],
            };
            var settings = new Settings
            {
                EnableSuggestion = false,
                SearchSources =
                [
                    new() { Title = "DuckDuckGo", ActionKeyword = "*", Url = "https://duckduckgo.com/?q={q}", Enabled = true },
                    new() { Title = "YouTube", ActionKeyword = "y", Url = "https://www.youtube.com/results?search_query={q}", Enabled = enableKeywordSource },
                ],
            };
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.LoadSettingJsonStorage<Settings>()).Returns(settings);
            api.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns("Search");
            var plugin = new Main();
            await plugin.InitAsync(new PluginInitContext(metadata, api.Object));
            var query = new Query
            {
                ActionKeyword = actionKeyword,
                Search = search,
                TrimmedQuery = $"{actionKeyword} {search}".Trim(),
            };

            var results = await plugin.QueryAsync(query, CancellationToken.None);

            Assert.That(results, Has.Count.EqualTo(1));
            // The source name is in the title when nothing has been typed after the keyword
            var text = string.IsNullOrEmpty(search) ? results.Single().Title : results.Single().SubTitle;
            Assert.That(text, Is.EqualTo($"Search {expectedSource}"));
        }
    }
}
