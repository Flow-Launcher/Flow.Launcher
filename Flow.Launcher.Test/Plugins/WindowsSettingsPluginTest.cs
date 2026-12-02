using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Flow.Launcher.Plugin.WindowsSettings.Classes;
using Flow.Launcher.Plugin.WindowsSettings.Helper;
using NUnit.Framework;
using WindowsSettingsResources = Flow.Launcher.Plugin.WindowsSettings.Properties.Resources;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class WindowsSettingsPluginTest
    {
        [Test]
        public void TranslateAllSettings_TranslatesNoteAgainAfterLanguageChange()
        {
            var settingsList = new List<WindowsSetting>
            {
                new()
                {
                    Name = "BatterySaver",
                    Area = "System",
                    Type = "AppSettingsApp",
                    Note = "NoteBattery"
                }
            };
            var german = new CultureInfo("de-DE");
            var french = new CultureInfo("fr-FR");
            var originalCulture = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = german;
                var germanNote = TranslationHelper.TranslateAllSettings(settingsList).Single().Note;

                CultureInfo.CurrentUICulture = french;
                var frenchNote = TranslationHelper.TranslateAllSettings(settingsList).Single().Note;

                Assert.That(germanNote, Is.EqualTo(WindowsSettingsResources.ResourceManager.GetString("NoteBattery", german)));
                Assert.That(frenchNote, Is.EqualTo(WindowsSettingsResources.ResourceManager.GetString("NoteBattery", french)));
                Assert.That(frenchNote, Is.Not.EqualTo(germanNote));
                Assert.That(settingsList.Single().Note, Is.EqualTo("NoteBattery"));
            }
            finally
            {
                CultureInfo.CurrentUICulture = originalCulture;
            }
        }
    }
}
