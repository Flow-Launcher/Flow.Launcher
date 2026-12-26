using System.Globalization;
using System.Linq;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.WindowsSettings;
using Moq;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class WindowsSettingsPluginTest
    {
        private const string BatterySaverCommand = "ms-settings:batterysaver";

        private CultureInfo _originalUICulture;

        [SetUp]
        public void SetUp()
        {
            _originalUICulture = CultureInfo.CurrentUICulture;
        }

        [TearDown]
        public void TearDown()
        {
            CultureInfo.CurrentUICulture = _originalUICulture;
        }

        [Test]
        public void GivenLoadedPlugin_WhenLanguageChanges_ThenSettingNoteShouldUseNewLanguage()
        {
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            using var plugin = new Main();
            plugin.Init(new PluginInitContext(new PluginMetadata(), Mock.Of<IPublicAPI>()));
            Assert.That(GetBatterySaverToolTip(plugin), Does.Contain("die einen Akku haben"));

            CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
            plugin.OnCultureInfoChanged(CultureInfo.CurrentUICulture);

            Assert.That(GetBatterySaverToolTip(plugin), Does.Contain("dotés d'une batterie"));
        }

        private static string GetBatterySaverToolTip(Main plugin)
        {
            return plugin.Query(new Query())
                .Select(result => result.SubTitleToolTip)
                .First(toolTip => toolTip.Contains(BatterySaverCommand));
        }
    }
}
