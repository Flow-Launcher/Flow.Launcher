using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Flow.Launcher.Infrastructure;
using Flow.Launcher.Plugin;
using System.Text.Json;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin.SharedCommands;
using Version = SemanticVersioning.Version;

namespace Flow.Launcher.Core.Plugin
{
    internal abstract class PluginConfig
    {
        private static readonly string ClassName = nameof(PluginConfig);

        /// <summary>
        /// Parse plugin metadata in the given directories
        /// </summary>
        /// <param name="pluginDirectories"></param>
        /// <returns></returns>
        public static List<PluginMetadata> Parse(string[] pluginDirectories)
        {
            var allPluginMetadata = new List<PluginMetadata>();
            var directories = pluginDirectories.SelectMany(Directory.EnumerateDirectories);

            // todo use linq when diable plugin is implmented since parallel.foreach + list is not thread saft
            foreach (var directory in directories)
            {
                if (File.Exists(Path.Combine(directory, DataLocation.PluginDeleteFile)))
                {
                    try
                    {
                        var fullyDeleted = FilesFolders.TryDeleteDirectoryRobust(directory, maxRetries: 3, retryDelayMs: 200);
                        if (!fullyDeleted)
                        {
                            PublicApi.Instance.LogWarn(ClassName, $"Directory <{directory}> was not fully deleted.");

                            // Directory was not fully deleted, recreate the marker file so deletion will be retried on next startup
                            var markerFilePath = Path.Combine(directory, DataLocation.PluginDeleteFile);
                            if (!File.Exists(markerFilePath))
                            {
                                File.WriteAllText(markerFilePath, string.Empty);
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        PublicApi.Instance.LogException(ClassName, $"Can't delete <{directory}>", e);
                    }
                }
                else
                {
                    PluginMetadata metadata = GetPluginMetadata(directory);
                    if (metadata != null)
                    {
                        allPluginMetadata.Add(metadata);
                    }
                }
            }

            (List<PluginMetadata> uniqueList, List<PluginMetadata> duplicateList) = GetUniqueLatestPluginMetadata(allPluginMetadata);

            duplicateList
                .ForEach(
                    x => PublicApi.Instance.LogWarn(ClassName, 
                        string.Format("Duplicate plugin name: {0}, id: {1}, version: {2} " +
                            "not loaded due to version not the highest of the duplicates",
                            x.Name, x.ID, x.Version),
                            "GetUniqueLatestPluginMetadata"));

            return uniqueList;
        }

        internal static (List<PluginMetadata>, List<PluginMetadata>) GetUniqueLatestPluginMetadata(List<PluginMetadata> allPluginMetadata)
        {
            var duplicate_list = new List<PluginMetadata>();
            var unique_list = new List<PluginMetadata>();

            var duplicateGroups = allPluginMetadata.GroupBy(x => x.ID).Where(g => g.Count() > 1).Select(y => y).ToList();

            foreach (var group in duplicateGroups)
            {
                // Use a single consistent comparison strategy for the entire group
                // to avoid cycles when mixing semantic and non-semantic versions.
                var allSemantic = group.All(x => TryParseSemanticVersion(x.Version, out _));

                // Use the same comparison strategy for both the sort and the tie check so
                // that equal semantic precedence expressed with different text (e.g.
                // "1.0" vs "1.0.0") is detected as a tie.
                IOrderedEnumerable<PluginMetadata> sorted;
                if (allSemantic)
                {
                    sorted = group.OrderByDescending(x =>
                    {
                        TryParseSemanticVersion(x.Version, out var v);
                        return v;
                    });
                }
                else
                {
                    sorted = group.OrderByDescending(x => x.Version, StringComparer.InvariantCulture);
                }

                var ordered = sorted.ToList();

                // If the top two versions are tied, no single copy is uniquely highest,
                // so treat all as duplicates (preserves original behavior).
                bool isTie;
                if (ordered.Count < 2)
                {
                    isTie = false;
                }
                else if (allSemantic)
                {
                    TryParseSemanticVersion(ordered[0].Version, out var v0);
                    TryParseSemanticVersion(ordered[1].Version, out var v1);
                    isTie = v0.Equals(v1);
                }
                else
                {
                    isTie = StringComparer.InvariantCulture.Equals(ordered[0].Version, ordered[1].Version);
                }

                if (!isTie)
                {
                    unique_list.Add(ordered[0]);
                    duplicate_list.AddRange(ordered.Skip(1));
                }
                else
                {
                    duplicate_list.AddRange(ordered);
                }
            }

            // Add plugins that have no duplicates
            foreach (var metadata in allPluginMetadata)
            {
                if (!duplicateGroups.Any(g => g.Key == metadata.ID))
                {
                    unique_list.Add(metadata);
                }
            }

            return (unique_list, duplicate_list);
        }

        private static bool TryParseSemanticVersion(string value, out Version version)
        {
            if (Version.TryParse(value, out version))
            {
                return true;
            }

            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            var suffixIndex = value.IndexOfAny(new[] { '-', '+' });
            var coreLength = suffixIndex >= 0 ? suffixIndex : value.Length;
            var componentCount = value[..coreLength].Split('.').Length;

            if (componentCount is not (1 or 2))
            {
                return false;
            }

            var missingComponents = componentCount == 1 ? ".0.0" : ".0";
            var normalized = suffixIndex >= 0
                ? value.Insert(suffixIndex, missingComponents)
                : value + missingComponents;

            return Version.TryParse(normalized, out version);
        }

        private static PluginMetadata GetPluginMetadata(string pluginDirectory)
        {
            var metadata = TryLoadPluginMetadata(pluginDirectory, out var errorMessage, out var exception);
            if (metadata == null && errorMessage != null)
            {
                if (exception != null)
                    PublicApi.Instance.LogException(ClassName, errorMessage, exception);
                else
                    PublicApi.Instance.LogError(ClassName, errorMessage);
            }

            return metadata;
        }

        internal static PluginMetadata TryLoadPluginMetadata(
            string pluginDirectory,
            out string errorMessage,
            out Exception exception)
        {
            errorMessage = null;
            exception = null;

            string configPath = Path.Combine(pluginDirectory, Constant.PluginMetadataFileName);
            if (!File.Exists(configPath))
            {
                errorMessage = $"Didn't find config file <{configPath}>";
                return null;
            }

            PluginMetadata metadata;
            try
            {
                metadata = JsonSerializer.Deserialize<PluginMetadata>(File.ReadAllText(configPath));
                if (metadata == null)
                {
                    errorMessage = $"Invalid json for config <{configPath}>";
                    return null;
                }
            }
            catch (Exception e)
            {
                errorMessage = $"Invalid json for config <{configPath}>";
                exception = e;
                return null;
            }

            if (!PluginPathValidator.TryResolveContainedPath(pluginDirectory, metadata.ExecuteFileName, out _))
            {
                errorMessage = $"Invalid execute file path <{metadata.ExecuteFileName}> for config <{configPath}>";
                return null;
            }

            if (!string.IsNullOrEmpty(metadata.IcoPath)
                && !PluginPathValidator.TryResolveContainedPath(pluginDirectory, metadata.IcoPath, out _))
            {
                errorMessage = $"Invalid icon path <{metadata.IcoPath}> for config <{configPath}>";
                return null;
            }

            try
            {
                metadata.PluginDirectory = pluginDirectory;
                // for plugins which doesn't has ActionKeywords key
                metadata.ActionKeywords ??= new List<string> { metadata.ActionKeyword };
                // for plugin still use old ActionKeyword
                metadata.ActionKeyword = metadata.ActionKeywords?[0];
            }
            catch (Exception e)
            {
                errorMessage = $"Invalid plugin metadata for config <{configPath}>";
                exception = e;
                return null;
            }

            if (!AllowedLanguage.IsAllowed(metadata.Language))
            {
                errorMessage = $"Invalid language <{metadata.Language}> for config <{configPath}>";
                return null;
            }

            if (!File.Exists(metadata.ExecuteFilePath))
            {
                errorMessage = $"Execute file path didn't exist <{metadata.ExecuteFilePath}> for conifg <{configPath}";
                return null;
            }

            return metadata;
        }
    }
}
