using System;
using System.Collections.Generic;
using System.IO;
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
using ProgramIProgram = Flow.Launcher.Plugin.Program.Programs.IProgram;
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
        public async Task QueryAsync_UsesLockedUwpSnapshotForDuplicateDirectoryFilterAsync()
        {
            var windowsAppPath = typeof(ProgramMain).GetField("WindowsAppPath", BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null) as string;
            var duplicateDirectory = Path.Combine(windowsAppPath, "Contoso");
            var divergingUwps = new SnapshotThenLiveList([CreateUwpApp(duplicateDirectory, enabled: true)]);
            var probe = new ProbeWin32
            {
                Name = "Contoso Probe",
                ParentDirectory = duplicateDirectory,
                Enabled = true,
                Valid = true
            };

            SetStaticField("_win32sLock", new SemaphoreSlim(1, 1));
            SetStaticField("_uwpsLock", new SemaphoreSlim(1, 1));
            SetStaticProperty("_settings", new ProgramSettings { HideDuplicatedWindowsApp = true });
            SetStaticProperty("_win32s", new List<ProgramWin32> { probe });
            SetStaticProperty("_uwps", divergingUwps);
            SetStaticProperty("Context", CreateNoMatchContext());
            ResetProgramCache();
            ProbeWin32.ResultCalls = 0;

            var query = new Query
            {
                Search = "contoso",
                SearchTerms = ["contoso"],
                TrimmedQuery = "contoso",
                ActionKeyword = string.Empty
            };

            var results = await new ProgramMain().QueryAsync(query, CancellationToken.None);

            ClassicAssert.AreEqual(1, divergingUwps.CopyToCalls);
            ClassicAssert.AreEqual(0, divergingUwps.Count);
            ClassicAssert.AreEqual(0, ProbeWin32.ResultCalls);
            ClassicAssert.AreEqual(0, results.Count);
        }

        [Test]
        public async Task QueryAsync_DoesNotUseDisabledUwpForDuplicateDirectoryFilterAsync()
        {
            var windowsAppPath = typeof(ProgramMain).GetField("WindowsAppPath", BindingFlags.NonPublic | BindingFlags.Static)
                ?.GetValue(null) as string;
            var duplicateDirectory = Path.Combine(windowsAppPath, "Contoso");
            var probe = new ProbeWin32
            {
                Name = "Contoso Probe",
                ParentDirectory = duplicateDirectory,
                Enabled = true,
                Valid = true
            };

            SetStaticField("_win32sLock", new SemaphoreSlim(1, 1));
            SetStaticField("_uwpsLock", new SemaphoreSlim(1, 1));
            SetStaticProperty("_settings", new ProgramSettings { HideDuplicatedWindowsApp = true });
            SetStaticProperty("_win32s", new List<ProgramWin32> { probe });
            SetStaticProperty("_uwps", new List<UwpApp> { CreateUwpApp(duplicateDirectory, enabled: false) });
            SetStaticProperty("Context", CreateNoMatchContext());
            ResetProgramCache();
            ProbeWin32.ResultCalls = 0;

            var query = new Query
            {
                Search = "contoso",
                SearchTerms = ["contoso"],
                TrimmedQuery = "contoso",
                ActionKeyword = string.Empty
            };

            var results = await new ProgramMain().QueryAsync(query, CancellationToken.None);

            ClassicAssert.AreEqual(1, ProbeWin32.ResultCalls);
            ClassicAssert.AreEqual(0, results.Count);
        }

        private static UwpApp CreateUwpApp(string location, bool enabled)
        {
            var constructor = typeof(UwpApp).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance,
                binder: null, Type.EmptyTypes, modifiers: null);
            if (constructor == null)
                Assert.Fail("Could not find UWPApp constructor.");

            var app = (UwpApp)constructor.Invoke(null);
            app.Location = location;
            app.Enabled = enabled;
            app.DisplayName = "Snapshot UWP";
            app.UniqueIdentifier = "snapshot-uwp";
            return app;
        }

        private sealed class SnapshotThenLiveList : List<UwpApp>, ICollection<UwpApp>
        {
            private bool diverged;

            public SnapshotThenLiveList(IEnumerable<UwpApp> snapshotState)
            {
                AddRange(snapshotState);
            }

            public int CopyToCalls { get; private set; }

            // Mutating immediately after the copy produces deterministic snapshot/live states without timing.
            public new void CopyTo(UwpApp[] array, int arrayIndex)
            {
                CopyToCalls++;
                base.CopyTo(array, arrayIndex);
                if (diverged) return;

                diverged = true;
                Clear();
            }
        }

        private sealed class ProbeWin32 : ProgramWin32, ProgramIProgram
        {
            public static int ResultCalls;

            public new Result Result(string query, IPublicAPI api)
            {
                Interlocked.Increment(ref ResultCalls);
                return null;
            }
        }

        private static PluginInitContext CreateNoMatchContext()
        {
            var api = new Mock<IPublicAPI>();
            api.Setup(x => x.FuzzySearch(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new MatchResult(false, SearchPrecisionScore.Regular));
            return new PluginInitContext { API = api.Object };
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
