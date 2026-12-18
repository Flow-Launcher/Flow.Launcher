using System;
using System.IO;
using Flow.Launcher.Plugin.SharedCommands;

namespace Flow.Launcher.Core.Plugin;

internal static class PluginPathValidator
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    internal static bool IsValidPathSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
            return false;

        // Windows strips trailing spaces and dots during path resolution (so ".. " resolves to "..").
        var trimmed = segment.TrimEnd(' ', '.');
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length != segment.Length)
            return false;

        if (Path.IsPathRooted(segment))
            return false;

        if (segment.IndexOfAny(InvalidFileNameChars) >= 0)
            return false;

        return !segment.Contains(Path.DirectorySeparatorChar)
               && !segment.Contains(Path.AltDirectorySeparatorChar)
               && !segment.Contains(Path.VolumeSeparatorChar);
    }

    internal static bool TryCombinePathSegment(string rootDirectory, string segment, out string fullPath)
    {
        fullPath = null;

        if (string.IsNullOrWhiteSpace(rootDirectory) || !IsValidPathSegment(segment))
            return false;

        try
        {
            var combined = Path.Combine(rootDirectory, segment);
            if (!FilesFolders.PathContains(rootDirectory, combined, allowEqual: false))
                return false;

            fullPath = Path.GetFullPath(combined);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    internal static bool TryResolveContainedPath(string rootDirectory, string relativePath, out string fullPath)
    {
        fullPath = null;

        if (string.IsNullOrWhiteSpace(rootDirectory)
            || string.IsNullOrWhiteSpace(relativePath)
            || Path.IsPathRooted(relativePath))
            return false;

        try
        {
            var combined = Path.Combine(rootDirectory, relativePath);
            if (!FilesFolders.PathContains(rootDirectory, combined, allowEqual: false))
                return false;

            fullPath = Path.GetFullPath(combined);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    internal static bool TryBuildPluginFolderName(string pluginName, string version, out string folderName)
    {
        folderName = null;

        if (!IsValidPathSegment(pluginName))
            return false;

        if (!string.IsNullOrEmpty(version) && !IsValidPathSegment(version))
            return false;

        var candidate = string.IsNullOrEmpty(version)
            ? $"{pluginName}-{Guid.NewGuid()}"
            : $"{pluginName}-{version}";

        if (!IsValidPathSegment(candidate))
            return false;

        folderName = candidate;
        return true;
    }

    internal static bool TryBuildTempPluginZipPath(string pluginName, string version, out string zipFilePath)
    {
        zipFilePath = null;

        if (!TryBuildPluginFolderName(pluginName, version, out var baseName))
            return false;

        return TryCombinePathSegment(Path.GetTempPath(), $"{baseName}.zip", out zipFilePath);
    }

    internal static bool IsContainedDirectoryPath(string rootDirectory, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || string.IsNullOrWhiteSpace(candidatePath))
            return false;

        try
        {
            return FilesFolders.PathContains(rootDirectory, candidatePath, allowEqual: false);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
