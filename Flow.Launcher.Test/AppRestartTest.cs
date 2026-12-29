using System;
using System.IO;
using Flow.Launcher.Core;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class AppRestartTest
{
    [Test]
    public void SquirrelUpdaterIsOnlyDetectedNextToApplicationDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "flow-restart-test-" + Guid.NewGuid());
        var appDir = Path.Combine(root, "app-2.1.4");
        Directory.CreateDirectory(appDir);
        try
        {
            Assert.That(AppRestart.HasSquirrelUpdater(appDir), Is.False);
            File.WriteAllBytes(Path.Combine(root, "Update.exe"), Array.Empty<byte>());
            Assert.That(AppRestart.HasSquirrelUpdater(appDir), Is.True);
            Assert.That(AppRestart.HasSquirrelUpdater(""), Is.False);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void RestartStartInfoPassesPreviousProcessId()
    {
        var executable = Path.Combine(Path.GetTempPath(), "Flow.Launcher.exe");
        var info = AppRestart.CreateRestartStartInfo(executable, 1234);

        Assert.That(info.FileName, Is.EqualTo(executable));
        Assert.That(info.Arguments, Is.EqualTo("--restart-after 1234"));
        Assert.That(info.WorkingDirectory, Is.EqualTo(Path.GetDirectoryName(executable)));
        Assert.That(info.UseShellExecute, Is.False);
    }

    [Test]
    public void RestartStartInfoPassesEntryAssemblyWhenHostedByDotnet()
    {
        var dotnet = Path.Combine(Path.GetTempPath(), "dotnet.exe");
        var assembly = Path.Combine(Path.GetTempPath(), "Flow.Launcher.dll");
        var info = AppRestart.CreateRestartStartInfo(dotnet, 1234, assembly);

        Assert.That(info.FileName, Is.EqualTo(dotnet));
        Assert.That(info.Arguments, Is.EqualTo($"\"{assembly}\" --restart-after 1234"));
        Assert.That(info.WorkingDirectory, Is.EqualTo(Path.GetDirectoryName(assembly)));
    }

    [Test]
    public void WaitForPreviousInstanceIgnoresMissingProcess()
    {
        Assert.DoesNotThrow(() => AppRestart.WaitForPreviousInstance(Array.Empty<string>()));
        Assert.DoesNotThrow(() => AppRestart.WaitForPreviousInstance(new[] { "--restart-after", "2147483647" }));
        Assert.DoesNotThrow(() => AppRestart.WaitForPreviousInstance(new[] { "--restart-after" }));
    }
}
