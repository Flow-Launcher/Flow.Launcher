using System.Collections.Generic;
using System.Linq;
using Flow.Launcher.Plugin.WindowsSettings.Classes;
using Flow.Launcher.Plugin.WindowsSettings.Properties;

namespace Flow.Launcher.Plugin.WindowsSettings.Helper
{
    /// <summary>
    /// Helper class to easier work with translations.
    /// </summary>
    internal static class TranslationHelper
    {
        /// <summary>
        /// Translate all settings of the given list with <see cref="WindowsSetting"/>.
        /// </summary>
        /// <param name="settingsList">The list that contains <see cref="WindowsSetting"/> to translate.</param>
        internal static IEnumerable<WindowsSetting> TranslateAllSettings(in IEnumerable<WindowsSetting>? settingsList)
        {
            var translatedSettings = new List<WindowsSetting>();

            if (settingsList is null)
                return new List<WindowsSetting>();

            foreach (var settings in settingsList)
            {
                var area = Resources.ResourceManager.GetString($"Area{settings.Area}");
                var name = Resources.ResourceManager.GetString(settings.Name);
                var type = Resources.ResourceManager.GetString(settings.Type);

                if (string.IsNullOrEmpty(area))
                {
                    Log.Warn($"Resource string for [Area{settings.Area}] not found", typeof(Main));
                }

                if (string.IsNullOrEmpty(name))
                {
                    Log.Warn($"Resource string for [{settings.Name}] not found", typeof(Main));
                }

                if (string.IsNullOrEmpty(type))
                {
                    Log.Warn($"Resource string for [{settings.Type}] not found", typeof(Main));
                }



                var translatedNote = settings.Note;
                if (!string.IsNullOrEmpty(settings.Note))
                {
                    translatedNote = Resources.ResourceManager.GetString(settings.Note) ?? settings.Note;
                }

                List<string>? translatedAltNames = null;
                if (settings.AltNames is not null && settings.AltNames.Any())
                {
                    translatedAltNames = new List<string>();
                    foreach (var altName in settings.AltNames)
                    {
                        if (string.IsNullOrWhiteSpace(altName))
                        {
                            continue;
                        }

                        var translatedAltName = Resources.ResourceManager.GetString(altName);

                        translatedAltNames.Add(translatedAltName ?? altName);
                    }

                }
                var translatedSetting = settings with
                {
                    Area = area ?? settings.Area,
                    Name = name ?? settings.Name,
                    DisplayType = type ?? settings.Type,
                    AltNames = translatedAltNames,
                    Note = translatedNote
                };

                translatedSettings.Add(translatedSetting);
            }
            return translatedSettings;
        }
    }
}
