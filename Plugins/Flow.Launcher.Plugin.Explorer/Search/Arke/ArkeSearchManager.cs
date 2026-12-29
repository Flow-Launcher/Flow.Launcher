using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin.Explorer.Exceptions;
using Flow.Launcher.Plugin.Explorer.Search.IProvider;
using Windows.Win32;
using Windows.Win32.System.Threading;

namespace Flow.Launcher.Plugin.Explorer.Search.Arke;

/// <summary>
/// Searches file and folder names with the index of the running Arke file manager.
/// </summary>
public class ArkeSearchManager : IIndexProvider
{
    private const string EngineName = nameof(Settings.IndexSearchEngineOption.Arke);
    private const string ProcessName = "arke";
    private const string ExecutableName = "arke.exe";
    private const string DownloadUrl = "https://github.com/Koimsurai/Arke/releases/latest";

    // Arke itself gives a search 3 seconds; this only guards against a client that hangs.
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private Settings Settings { get; }
    private string _executablePath;

    public ArkeSearchManager(Settings settings)
    {
        Settings = settings;
    }

    public async IAsyncEnumerable<SearchResult> SearchAsync(string search, [EnumeratorCancellation] CancellationToken token)
    {
        var executable = FindExecutable() ?? throw NotInstalled();
        // Arke ranks only as many matches as it was asked for, so asking for just the
        // results to show can miss the best ones. Ask for all it gives and keep the top.
        var request = ArkeProtocol.CreateSearchRequest(search, ArkeProtocol.MaxLimit);
        var reply = await SendAsync(executable, request, token).ConfigureAwait(false);

        List<SearchResult> results;
        try
        {
            results = ArkeProtocol.ParseSearchReply(reply);
        }
        catch (ArkeReplyException e)
        {
            throw Unavailable(e, executable);
        }
        catch (JsonException e)
        {
            throw UnreadableReply(e);
        }

        foreach (var result in results.Take(Settings.MaxResult))
        {
            if (token.IsCancellationRequested)
                yield break;

            yield return result;
        }
    }

    private async Task<string> SendAsync(string executable, string request, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(ReplyTimeout);

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("--api");
        startInfo.ArgumentList.Add(request);

        Process started;
        try
        {
            started = Process.Start(startInfo);
        }
        catch (Win32Exception e)
        {
            // Damaged or blocked. Look again next time, another copy may be running by then.
            _executablePath = null;
            throw CouldNotRun(e);
        }

        using var process = started;
        try
        {
            var reply = await process.StandardOutput.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return reply;
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
                // the process has already exited
            }

            // The user typed something else
            token.ThrowIfCancellationRequested();

            throw new EngineNotAvailableException(EngineName,
                Localize.plugin_explorer_arke_try_again(),
                Localize.plugin_explorer_arke_no_answer(),
                Constants.GeneralSearchErrorImagePath);
        }
    }

    /// <summary>
    /// The running Arke (which also covers portable copies), otherwise an installed one.
    /// </summary>
    private string FindExecutable()
    {
        if (File.Exists(_executablePath))
            return _executablePath;

        return _executablePath = FindRunningExecutable() ?? FindInstalledExecutable();
    }

    private static string FindRunningExecutable()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        try
        {
            return processes
                .Select(process => GetExecutablePath(process.Id))
                .FirstOrDefault(path => path != null);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    // Not Process.MainModule: it needs more access than Flow has to an Arke run as administrator
    private static string GetExecutablePath(int processId)
    {
        using var process = PInvoke.OpenProcess_SafeHandle(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (process.IsInvalid)
            return null;

        // MAX_PATH, on purpose: Process.Start cannot run a longer path. The call fails for one,
        // so the search goes on to an installed Arke, which reaches the running one just as well.
        Span<char> path = new char[260];
        var length = (uint)path.Length;

        return PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, path, ref length)
            ? path[..(int)length].ToString()
            : null;
    }

    private static string FindInstalledExecutable()
    {
        // All users and current user installs
        return new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arke", ExecutableName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Arke", ExecutableName)
            }
            .FirstOrDefault(File.Exists);
    }

    private static EngineNotAvailableException NotInstalled() => new(EngineName,
        Localize.plugin_explorer_arke_click_to_download(),
        Localize.plugin_explorer_arke_not_installed(),
        Constants.GeneralSearchErrorImagePath,
        OpenDownloadPage);

    private static EngineNotAvailableException CouldNotRun(Win32Exception error)
    {
        Main.Context.API.LogException(nameof(ArkeSearchManager), "Failed to run Arke", error);

        return new EngineNotAvailableException(EngineName,
            Localize.plugin_explorer_arke_click_to_download(),
            Localize.plugin_explorer_arke_could_not_run(),
            Constants.GeneralSearchErrorImagePath,
            OpenDownloadPage);
    }

    private static EngineNotAvailableException UnreadableReply(JsonException error)
    {
        Main.Context.API.LogException(nameof(ArkeSearchManager), "Failed to read Arke's reply", error);

        return new EngineNotAvailableException(EngineName,
            Localize.plugin_explorer_arke_try_again(),
            Localize.plugin_explorer_arke_bad_reply(),
            Constants.GeneralSearchErrorImagePath);
    }

    private static ValueTask<bool> OpenDownloadPage(ActionContext context)
    {
        Main.Context.API.OpenUrl(DownloadUrl);
        return ValueTask.FromResult(true);
    }

    private static EngineNotAvailableException Unavailable(ArkeReplyException reply, string executable)
    {
        var problem = ArkeProtocol.Classify(reply.Message);

        if (problem == ArkeProblem.NotRunning)
        {
            return new EngineNotAvailableException(EngineName,
                Localize.plugin_explorer_arke_click_to_start(),
                Localize.plugin_explorer_arke_not_running(),
                Constants.GeneralSearchErrorImagePath,
                _ => Start(executable, "--background"));
        }

        if (problem == ArkeProblem.IndexOff)
        {
            return new EngineNotAvailableException(EngineName,
                Localize.plugin_explorer_arke_enable_index(),
                Localize.plugin_explorer_arke_index_off(),
                Constants.GeneralSearchErrorImagePath,
                _ => Start(executable));
        }

        return new EngineNotAvailableException(EngineName,
            Localize.plugin_explorer_arke_try_again(),
            $"{EngineName}: {reply.Message}",
            Constants.GeneralSearchErrorImagePath);
    }

    private static ValueTask<bool> Start(string executable, params string[] arguments)
    {
        try
        {
            Process.Start(executable, arguments)?.Dispose();
        }
        catch (Exception e)
        {
            Main.Context.API.LogException(nameof(ArkeSearchManager), "Failed to start Arke", e);
            Main.Context.API.ShowMsgError(e.Message);
            return ValueTask.FromResult(false);
        }

        return ValueTask.FromResult(true);
    }
}
