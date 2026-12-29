using System;
using System.IO;
using System.Text.Json;
using Flow.Launcher.Core.Plugin;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.SharedCommands;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class PluginPathValidationTest
{
    private string _tempRoot;

    [SetUp]
    public void SetUp()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"FlowPluginPathTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, true);
    }

    [TestCase("MyPlugin.dll", true)]
    [TestCase(@"Images\icon.png", true)]
    [TestCase(@"sub\plugin.py", true)]
    [TestCase(@"..\outside.exe", false)]
    [TestCase(@"sub\..\..\outside.exe", false)]
    [TestCase(@"a/../../outside.exe", false)]
    [TestCase(@"C:\Windows\System32\calc.exe", false)]
    [TestCase(@"C:relative.exe", false)]
    [TestCase(@"\Windows\System32\calc.exe", false)]
    [TestCase(@"\\server\share\plugin.dll", false)]
    [TestCase(".", false)]
    [TestCase("..", false)]
    [TestCase(". ", false)]
    [TestCase(".. ", false)]
    [TestCase("...", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void TryResolveContainedPath_ValidatesContainment(string relativePath, bool expectedValid)
    {
        var pluginDir = Path.Combine(_tempRoot, "PluginA");
        Directory.CreateDirectory(pluginDir);

        var actual = PluginPathValidator.TryResolveContainedPath(pluginDir, relativePath, out var resolved);

        Assert.That(actual, Is.EqualTo(expectedValid));
        if (expectedValid)
            Assert.That(FilesFolders.PathContains(pluginDir, resolved, allowEqual: false), Is.True);
        else
            Assert.That(resolved, Is.Null);
    }

    [TestCase("Browser Bookmarks", "1.0.0", true)]
    [TestCase("MyPlugin", "", true)]
    [TestCase("MyPlugin", null, true)]
    [TestCase(@"..\evil", "1.0.0", false)]
    [TestCase(@"a\b", "1.0.0", false)]
    [TestCase(@"a/b", "1.0.0", false)]
    [TestCase("MyPlugin", @"..\1.0.0", false)]
    [TestCase("MyPlugin", @"1.0\0", false)]
    [TestCase(@"C:\evil", "1.0.0", false)]
    [TestCase("C:evil", "1.0.0", false)]
    [TestCase("MyPlugin:stream", "1.0.0", false)]
    [TestCase("..", "1.0.0", false)]
    [TestCase(".. ", "1.0.0", false)]
    [TestCase("MyPlugin ", "1.0.0", false)]
    [TestCase("MyPlugin.", "1.0.0", false)]
    [TestCase(".", "1.0.0", false)]
    [TestCase("", "1.0.0", false)]
    [TestCase(null, "1.0.0", false)]
    public void TryBuildTempPluginZipPath_ValidatesSegmentsAcrossCoreAndPluginsManager(
        string pluginName,
        string version,
        bool expectedValid)
    {
        var tempRoot = Path.GetTempPath();

        var coreActual = PluginPathValidator.TryBuildTempPluginZipPath(pluginName, version, out var corePath);
        var pmActual = Plugin.PluginsManager.PluginsManager.TryBuildTempPluginZipPath(pluginName, version, out var pmPath);

        Assert.That(coreActual, Is.EqualTo(expectedValid));
        Assert.That(pmActual, Is.EqualTo(expectedValid));

        if (expectedValid)
        {
            Assert.That(FilesFolders.PathContains(tempRoot, corePath, allowEqual: false), Is.True);
            Assert.That(FilesFolders.PathContains(tempRoot, pmPath, allowEqual: false), Is.True);
            Assert.That(Path.GetExtension(corePath), Is.EqualTo(".zip"));
            Assert.That(Path.GetExtension(pmPath), Is.EqualTo(".zip"));
        }
        else
        {
            Assert.That(corePath, Is.Null);
            Assert.That(pmPath, Is.Null);
        }
    }

    [TestCase(@"..\outside.exe", @"Images\icon.png", false)]
    [TestCase(@"C:\Windows\System32\cmd.exe", @"Images\icon.png", false)]
    [TestCase("plugin.py", @"..\outside.png", false)]
    [TestCase("plugin.py", @"Images\icon.png", true)]
    [TestCase("plugin.py", "", true)]
    public void TryLoadPluginMetadata_RejectsMetadataEscapingPluginDirectory(
        string executeFileName,
        string icoPath,
        bool expectedLoaded)
    {
        var pluginDir = Path.Combine(_tempRoot, "SamplePlugin");
        Directory.CreateDirectory(Path.Combine(pluginDir, "Images"));
        File.WriteAllText(Path.Combine(pluginDir, "plugin.py"), "# plugin");
        File.WriteAllText(Path.Combine(pluginDir, "Images", "icon.png"), "png");

        // Create real files outside pluginDir so File.Exists alone would succeed without containment checks.
        File.WriteAllText(Path.Combine(_tempRoot, "outside.exe"), "exe");
        File.WriteAllText(Path.Combine(_tempRoot, "outside.png"), "png");

        var metadataJson = JsonSerializer.Serialize(new
        {
            ID = "1234567890",
            Name = "SamplePlugin",
            Author = "Tester",
            Version = "1.0.0",
            Language = "python",
            Description = "Test plugin",
            ExecuteFileName = executeFileName,
            IcoPath = icoPath,
            ActionKeyword = "*"
        });
        File.WriteAllText(Path.Combine(pluginDir, "plugin.json"), metadataJson);

        var loaded = PluginConfig.TryLoadPluginMetadata(pluginDir, out var errorMessage, out var exception);

        Assert.That(exception, Is.Null);
        if (expectedLoaded)
        {
            Assert.That(loaded, Is.Not.Null);
            Assert.That(errorMessage, Is.Null);
            Assert.That(FilesFolders.PathContains(pluginDir, loaded.ExecuteFilePath, allowEqual: false), Is.True);
        }
        else
        {
            Assert.That(loaded, Is.Null);
            Assert.That(errorMessage, Is.Not.Null.And.Not.Empty);
        }
    }

    [Test]
    public void TryLoadPluginMetadata_WhenIcoPathOmittedOrActionKeywordsEmpty_ReturnsNullWithoutThrowing()
    {
        var omittedIcoDir = Path.Combine(_tempRoot, "OmittedIcoPlugin");
        Directory.CreateDirectory(omittedIcoDir);
        File.WriteAllText(Path.Combine(omittedIcoDir, "plugin.py"), "# plugin");
        File.WriteAllText(
            Path.Combine(omittedIcoDir, "plugin.json"),
            JsonSerializer.Serialize(new
            {
                ID = "1111111111",
                Name = "OmittedIco",
                Author = "Tester",
                Version = "1.0.0",
                Language = "python",
                Description = "Missing IcoPath",
                ExecuteFileName = "plugin.py",
                ActionKeyword = "*"
            }));

        var omittedResult = PluginConfig.TryLoadPluginMetadata(omittedIcoDir, out var omittedError, out var omittedEx);
        Assert.That(omittedResult, Is.Null);
        Assert.That(omittedError, Is.Not.Null.And.Not.Empty);
        Assert.That(omittedEx, Is.Not.Null);

        var emptyKeywordsDir = Path.Combine(_tempRoot, "EmptyKeywordsPlugin");
        Directory.CreateDirectory(Path.Combine(emptyKeywordsDir, "Images"));
        File.WriteAllText(Path.Combine(emptyKeywordsDir, "plugin.py"), "# plugin");
        File.WriteAllText(Path.Combine(emptyKeywordsDir, "Images", "icon.png"), "png");
        File.WriteAllText(
            Path.Combine(emptyKeywordsDir, "plugin.json"),
            JsonSerializer.Serialize(new
            {
                ID = "2222222222",
                Name = "EmptyKeywords",
                Author = "Tester",
                Version = "1.0.0",
                Language = "python",
                Description = "Empty ActionKeywords",
                ExecuteFileName = "plugin.py",
                IcoPath = @"Images\icon.png",
                ActionKeywords = Array.Empty<string>()
            }));

        var emptyKwResult = PluginConfig.TryLoadPluginMetadata(emptyKeywordsDir, out var emptyKwError, out var emptyKwEx);
        Assert.That(emptyKwResult, Is.Null);
        Assert.That(emptyKwError, Is.Not.Null.And.Not.Empty);
        Assert.That(emptyKwEx, Is.Not.Null);
    }

    [TestCase("python", "SamplePlugin", "SamplePlugin.Assembly", true)]
    [TestCase("csharp", "IgnoredName", "SamplePlugin.Assembly", true)]
    [TestCase("python", @"..\Outside", "SamplePlugin.Assembly", false)]
    [TestCase("python", @"C:\Outside", "SamplePlugin.Assembly", false)]
    [TestCase("python", ".. ", "SamplePlugin.Assembly", false)]
    [TestCase("csharp", "ValidName", @"..\Outside", false)]
    public void TryResolvePluginDataDirectories_ValidatesMetadataFolderSegment(
        string language,
        string name,
        string assemblyName,
        bool expectedValid)
    {
        var settingsRoot = Path.Combine(_tempRoot, "Settings");
        var cacheRoot = Path.Combine(_tempRoot, "Cache");
        var metadata = new PluginMetadata
        {
            Language = language,
            Name = name,
            AssemblyName = assemblyName
        };

        var actual = PluginManager.TryResolvePluginDataDirectories(
            metadata,
            settingsRoot,
            cacheRoot,
            out var settingsDir,
            out var cacheDir);

        Assert.That(actual, Is.EqualTo(expectedValid));
        if (expectedValid)
        {
            Assert.That(FilesFolders.PathContains(settingsRoot, settingsDir, allowEqual: false), Is.True);
            Assert.That(FilesFolders.PathContains(cacheRoot, cacheDir, allowEqual: false), Is.True);
        }
        else
        {
            Assert.That(settingsDir, Is.Null);
            Assert.That(cacheDir, Is.Null);
        }
    }

    [TestCase("ValidPlugin", "1.2.3", true)]
    [TestCase("ValidPlugin", "", true)]
    [TestCase(@"..\Escape", "1.0.0", false)]
    [TestCase("ValidPlugin", @"..\1.0.0", false)]
    public void TryResolveInstallDirectory_ValidatesTargetPath(
        string name,
        string version,
        bool expectedValid)
    {
        var pluginsRoot = Path.Combine(_tempRoot, "Plugins");

        var actual = PluginManager.TryResolveInstallDirectory(pluginsRoot, name, version, out var targetPath);

        Assert.That(actual, Is.EqualTo(expectedValid));
        if (expectedValid)
            Assert.That(FilesFolders.PathContains(pluginsRoot, targetPath, allowEqual: false), Is.True);
        else
            Assert.That(targetPath, Is.Null);
    }

    [Test]
    public void TryDeleteContainedDirectory_RefusesPathsOutsideRootAndDeletesContainedChild()
    {
        var settingsRoot = Path.Combine(_tempRoot, "PluginSettings");
        var siblingDir = Path.Combine(_tempRoot, "VictimSibling");
        var childDir = Path.Combine(settingsRoot, "LegitPlugin");
        Directory.CreateDirectory(settingsRoot);
        Directory.CreateDirectory(siblingDir);
        Directory.CreateDirectory(childDir);

        var siblingCanary = Path.Combine(siblingDir, "keep.txt");
        File.WriteAllText(siblingCanary, "do not delete");
        File.WriteAllText(Path.Combine(childDir, "settings.json"), "{}");

        var traversalAttempt = Path.Combine(settingsRoot, "..", "VictimSibling");
        Assert.That(PluginManager.TryDeleteContainedDirectory(settingsRoot, traversalAttempt), Is.False);
        Assert.That(PluginManager.TryDeleteContainedDirectory(settingsRoot, settingsRoot), Is.False);
        Assert.That(PluginManager.TryDeleteContainedDirectory(settingsRoot, siblingDir), Is.False);
        Assert.That(File.Exists(siblingCanary), Is.True);

        Assert.That(PluginManager.TryDeleteContainedDirectory(settingsRoot, childDir), Is.True);
        Assert.That(Directory.Exists(childDir), Is.False);
        Assert.That(File.Exists(siblingCanary), Is.True);
    }
}
