using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Program.Views.Models;
using Flow.Launcher.Plugin.SharedModels;
using Moq;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using ProgramMain = Flow.Launcher.Plugin.Program.Main;
using ProgramSettings = Flow.Launcher.Plugin.Program.Settings;
using ProgramWin32 = Flow.Launcher.Plugin.Program.Programs.Win32;
using UwpApp = Flow.Launcher.Plugin.Program.Programs.UWPApp;

namespace Flow.Launcher.Test.Plugins
{
    // TODO: Program.Main relies on static state (cache, locks, program lists, settings),
    // making it unsafe for parallel test execution and forcing these reflection workarounds. 
    // There's no better option right now,
    // but this should be replaced once dependency injection is added.
    [TestFixture]
    public class ProgramPluginTest
    {
        [TearDown]
        public void TearDown()
        {
            ResetProgramCache();
            SetStaticProperty("_settings", new ProgramSettings());
            SetStaticProperty("_win32s", new List<ProgramWin32>());
            SetStaticProperty("_uwps", new List<UwpApp>());
            SetStaticField("_win32sLock", new SemaphoreSlim(1, 1));
            SetStaticField("_uwpsLock", new SemaphoreSlim(1, 1));
            SetStaticProperty("Context", null);
        }

        [Test]
        public async Task QueryAsync_DoesNotCacheCanceledResultsAsync()
        {
            using var cancellation = new CancellationTokenSource();
            var searchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            SetStaticField("_win32sLock", new SemaphoreSlim(1, 1));
            SetStaticField("_uwpsLock", new SemaphoreSlim(1, 1));
            SetStaticProperty("_settings", new ProgramSettings());
            SetStaticProperty("_win32s", new List<ProgramWin32>
            {
                new()
                {
                    Name = "Visual Studio Code",
                    Description = string.Empty,
                    FullPath = @"C:\Users\Test\AppData\Local\Programs\Microsoft VS Code\Code.exe",
                    IcoPath = @"C:\Users\Test\AppData\Local\Programs\Microsoft VS Code\Code.exe",
                    ParentDirectory = @"C:\Users\Test\AppData\Local\Programs\Microsoft VS Code",
                    UniqueIdentifier = @"C:\Users\Test\AppData\Local\Programs\Microsoft VS Code\Code.exe",
                    Valid = true,
                    Enabled = true
                }
            });
            SetStaticProperty("_uwps", new List<UwpApp>());
            SetStaticProperty("Context", new PluginInitContext { API = CreateApi(cancellation, searchStarted).Object });
            ResetProgramCache();

            var plugin = new ProgramMain();
            var query = new Query
            {
                Search = "vsc",
                SearchTerms = ["vsc"],
                TrimmedQuery = "vsc",
                ActionKeyword = string.Empty
            };

            var canceledQuery = plugin.QueryAsync(query, cancellation.Token);
            await searchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await cancellation.CancelAsync();

            var canceledResults = await canceledQuery;
            ClassicAssert.AreEqual(0, canceledResults.Count);

            var results = await plugin.QueryAsync(query, CancellationToken.None);

            ClassicAssert.AreEqual(1, results.Count);
            ClassicAssert.AreEqual("Visual Studio Code", results[0].Title);
        }

        [Test]
        public void GetSuffixes_NormalizesCustomSuffixesCaseWhitespaceAndLeadingDot()
        {
            var settings = new ProgramSettings
            {
                UseCustomSuffixes = true,
                CustomSuffixes = ["URL", ".bat", " PS1 ", "  ", "."],
                BuiltinSuffixesStatus = new Dictionary<string, bool>
                {
                    { "exe", false },
                    { "appref-ms", false },
                    { "lnk", false }
                },
                BuiltinProtocolsStatus = new Dictionary<string, bool>
                {
                    { "steam", false },
                    { "epic", false },
                    { "http", false }
                },
                UseCustomProtocols = false
            };

            var suffixes = settings.GetSuffixes();

            CollectionAssert.AreEquivalent(new[] { "url", "bat", "ps1" }, suffixes);
        }

        [Test]
        public void Win32_CustomUrlSuffix_IncludesHttpUrlShortcuts()
        {
            var tempDir = CreateTempDirectory();
            try
            {
                var urlFilePath = Path.Combine(tempDir, "測試網站.url");
                File.WriteAllText(urlFilePath, "[InternetShortcut]\r\nURL=https://example.com\r\n");

                var settings = CreateIsolatedSettings(tempDir);
                settings.UseCustomSuffixes = true;
                settings.CustomSuffixes = [" .URL "];
                settings.BuiltinProtocolsStatus["steam"] = false;
                settings.BuiltinProtocolsStatus["epic"] = false;
                settings.BuiltinProtocolsStatus["http"] = false;
                SetStaticProperty("_settings", settings);

                var results = ProgramWin32.All(settings);

                ClassicAssert.AreEqual(1, results.Length);
                ClassicAssert.AreEqual(true, results[0].Valid);
                ClassicAssert.AreEqual("https://example.com", results[0].LnkResolvedPath);
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void Win32_WithoutCustomUrlSuffix_StillFiltersByEnabledProtocolsCaseInsensitively()
        {
            var tempDir = CreateTempDirectory();
            try
            {
                var httpsFilePath = Path.Combine(tempDir, "ExampleWeb.url");
                File.WriteAllText(httpsFilePath, "[InternetShortcut]\r\nURL=https://example.com\r\n");

                var steamFilePath = Path.Combine(tempDir, "ExampleGame.url");
                File.WriteAllText(steamFilePath, "[InternetShortcut]\r\nURL=STEAM://run/12345\r\n");

                var settings = CreateIsolatedSettings(tempDir);
                settings.UseCustomSuffixes = false;
                settings.BuiltinProtocolsStatus["steam"] = true;
                settings.BuiltinProtocolsStatus["http"] = false;
                SetStaticProperty("_settings", settings);

                var results = ProgramWin32.All(settings);

                ClassicAssert.IsFalse(results.Any(r => r.FullPath == httpsFilePath));
                ClassicAssert.IsTrue(results.Any(r => r.FullPath == steamFilePath && r.LnkResolvedPath == "STEAM://run/12345"));
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }

        private static string CreateTempDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), $"FlowLauncherProgramTest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(path);
            return path;
        }

        private static ProgramSettings CreateIsolatedSettings(string programSourceDir)
        {
            return new ProgramSettings
            {
                EnableStartMenuSource = false,
                EnableRegistrySource = false,
                EnablePathSource = false,
                EnableUWP = false,
                ProgramSources = [new ProgramSource(programSourceDir)]
            };
        }

        private static Mock<IPublicAPI> CreateApi(CancellationTokenSource cancellation, TaskCompletionSource<bool> searchStarted)
        {
            var callCount = 0;
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.FuzzySearch("vsc", "Visual Studio Code"))
                .Returns(() =>
                {
                    if (Interlocked.Increment(ref callCount) == 1)
                    {
                        searchStarted.SetResult(true);
                        if (!SpinWait.SpinUntil(() => cancellation.IsCancellationRequested, TimeSpan.FromSeconds(5)))
                            throw new AssertionException("Timed out waiting for query cancellation.");

                        throw new OperationCanceledException(cancellation.Token);
                    }

                    return new MatchResult(true, SearchPrecisionScore.None, [0, 1, 2], 100);
                });
            return api;
        }

        private static void SetStaticProperty(string name, object value)
        {
            var property = typeof(ProgramMain).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (property == null)
                Assert.Fail($"Could not find static property '{name}' on Program plugin Main.");

            property.SetValue(null, value);
        }

        private static void SetStaticField(string name, object value)
        {
            var field = typeof(ProgramMain).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null)
                Assert.Fail($"Could not find static field '{name}' on Program plugin Main.");

            field.SetValue(null, value);
        }

        private static void ResetProgramCache()
        {
            var method = typeof(ProgramMain).GetMethod("ResetCache", BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
                Assert.Fail("Could not find static method 'ResetCache' on Program plugin Main.");

            method.Invoke(null, null);
        }
    }
}
