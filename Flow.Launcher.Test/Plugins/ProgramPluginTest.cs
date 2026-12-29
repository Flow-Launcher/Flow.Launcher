using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.SharedModels;
using Moq;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using ProgramMain = Flow.Launcher.Plugin.Program.Main;
using ProgramSettings = Flow.Launcher.Plugin.Program.Settings;
using ProgramWin32 = Flow.Launcher.Plugin.Program.Programs.Win32;
using ProgramSource = Flow.Launcher.Plugin.Program.Views.Models.ProgramSource;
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
        public void EnumerateProgramsInDir_SkipsDirectoryThatCannotBeEnumerated()
        {
            var root = Path.Combine(Path.GetTempPath(), "flow-launcher-program-test-" + Guid.NewGuid().ToString("N"));
            var brokenDirectory = Path.Combine(root, "broken");

            try
            {
                var goodDirectory = Directory.CreateDirectory(Path.Combine(root, "good")).FullName;
                File.WriteAllText(Path.Combine(goodDirectory, "good.exe"), string.Empty);

                if (!TryCreateJunction(brokenDirectory, Path.Combine(root, "missing-target")))
                {
                    Assert.Ignore("Creating a junction is not supported on this machine.");
                }

                // A junction whose target is missing still reports as an existing directory, but
                // enumerating it throws DirectoryNotFoundException. A program source or a PATH entry
                // can be such a junction, so it must only skip that directory instead of failing the
                // whole program index.
                ClassicAssert.IsTrue(Directory.Exists(brokenDirectory));

                var skippedCount = 0;
                ClassicAssert.IsEmpty(EnumerateProgramsInDir(brokenDirectory, ["exe"], true, () => skippedCount++));
                ClassicAssert.IsEmpty(EnumerateProgramsInDir(brokenDirectory, ["exe"], false, () => skippedCount++));
                ClassicAssert.AreEqual(2, skippedCount);

                // Enumerating the parent tree recursively must also survive the broken child junction
                // and still return the healthy sibling program.
                var programs = EnumerateProgramsInDir(root, ["exe"], true, () => skippedCount++);

                ClassicAssert.AreEqual(1, programs.Count);
                ClassicAssert.AreEqual(Path.Combine(goodDirectory, "good.exe"), programs[0]);
                ClassicAssert.AreEqual(3, skippedCount);
            }
            finally
            {
                if (Directory.Exists(brokenDirectory))
                {
                    Directory.Delete(brokenDirectory);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Test]
        public void EnumerateProgramsInDir_DoesNotLoopOnJunctionCycle()
        {
            var root = Path.Combine(Path.GetTempPath(), "flow-launcher-program-cycle-" + Guid.NewGuid().ToString("N"));
            var loopDirectory = Path.Combine(root, "loop");

            try
            {
                var goodDirectory = Directory.CreateDirectory(Path.Combine(root, "good")).FullName;
                File.WriteAllText(Path.Combine(goodDirectory, "good.exe"), string.Empty);

                if (!TryCreateJunction(loopDirectory, root))
                {
                    Assert.Ignore("Creating a junction is not supported on this machine.");
                }

                var programs = EnumerateProgramsInDir(root, ["exe"], true);

                ClassicAssert.AreEqual(1, programs.Count);
                ClassicAssert.AreEqual(Path.Combine(goodDirectory, "good.exe"), programs[0]);
            }
            finally
            {
                if (Directory.Exists(loopDirectory))
                {
                    Directory.Delete(loopDirectory);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Test]
        public async Task IndexWin32ProgramsAsync_ClearsCacheOnCleanEmptyScanAndRetainsOnFailureAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "flow-launcher-program-index-" + Guid.NewGuid().ToString("N"));
            var brokenDirectory = Path.Combine(root, "broken");

            try
            {
                Directory.CreateDirectory(root);
                if (!TryCreateJunction(brokenDirectory, Path.Combine(root, "missing-target")))
                {
                    Assert.Ignore("Creating a junction is not supported on this machine.");
                }

                var api = new Mock<IPublicAPI>();
                api.Setup(x => x.SaveCacheBinaryStorageAsync<List<ProgramWin32>>(It.IsAny<string>(), It.IsAny<string>()))
                    .Returns(Task.CompletedTask);

                SetStaticField("_win32sLock", new SemaphoreSlim(1, 1));
                SetStaticProperty("Context", new PluginInitContext
                {
                    API = api.Object,
                    CurrentPluginMetadata = new PluginMetadata { PluginCacheDirectoryPath = root }
                });

                var existingProgram = new ProgramWin32
                {
                    Name = "Existing App",
                    FullPath = @"C:\Apps\Existing.exe",
                    UniqueIdentifier = @"c:\apps\existing.exe",
                    Valid = true,
                    Enabled = true
                };

                // Clean empty scan (all sources disabled, no enumeration errors): must clear and save.
                var emptySettings = new ProgramSettings
                {
                    EnableStartMenuSource = false,
                    EnableRegistrySource = false,
                    EnablePathSource = false,
                    ProgramSources = []
                };
                SetStaticProperty("_settings", emptySettings);
                SetStaticProperty("_win32s", new List<ProgramWin32> { existingProgram });

                await ProgramMain.IndexWin32ProgramsAsync(resetCache: false);

                var win32sAfterCleanEmpty = (List<ProgramWin32>)GetStaticProperty("_win32s");
                ClassicAssert.AreEqual(0, win32sAfterCleanEmpty.Count);
                api.Verify(x => x.SaveCacheBinaryStorageAsync<List<ProgramWin32>>(It.IsAny<string>(), It.IsAny<string>()),
                    Times.Once);

                // Failing empty scan (only source is an unreadable junction): must retain the existing index.
                var failingSettings = new ProgramSettings
                {
                    EnableStartMenuSource = false,
                    EnableRegistrySource = false,
                    EnablePathSource = false,
                    ProgramSources =
                    [
                        new ProgramSource(brokenDirectory, enabled: true)
                    ]
                };
                SetStaticProperty("_settings", failingSettings);
                SetStaticProperty("_win32s", new List<ProgramWin32> { existingProgram });

                await ProgramMain.IndexWin32ProgramsAsync(resetCache: false);

                var win32sAfterFailure = (List<ProgramWin32>)GetStaticProperty("_win32s");
                ClassicAssert.AreEqual(1, win32sAfterFailure.Count);
                api.Verify(x => x.SaveCacheBinaryStorageAsync<List<ProgramWin32>>(It.IsAny<string>(), It.IsAny<string>()),
                    Times.Once);
            }
            finally
            {
                if (Directory.Exists(brokenDirectory))
                {
                    Directory.Delete(brokenDirectory);
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static List<string> EnumerateProgramsInDir(string directory, string[] suffixes, bool recursive,
            Action onDirectorySkipped = null)
        {
            var method = typeof(ProgramWin32).GetMethod("EnumerateProgramsInDir",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
                Assert.Fail("Could not find static method 'EnumerateProgramsInDir' on the Program plugin Win32 class.");

            return ((IEnumerable<string>)method.Invoke(null, [directory, suffixes, recursive, onDirectorySkipped])).ToList();
        }

        private static bool TryCreateJunction(string junctionPath, string missingTarget)
        {
            // Junctions, unlike symbolic links, do not require administrator rights.
            using var process = Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c mklink /J \"{junctionPath}\" \"{missingTarget}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });

            if (process == null)
                return false;

            process.WaitForExit();
            return process.ExitCode == 0;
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

        private static object GetStaticProperty(string name)
        {
            var property = typeof(ProgramMain).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (property == null)
                Assert.Fail($"Could not find static property '{name}' on Program plugin Main.");

            return property.GetValue(null);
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
