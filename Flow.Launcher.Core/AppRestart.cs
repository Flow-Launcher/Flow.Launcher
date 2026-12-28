using System;
using System.Diagnostics;
using System.IO;

namespace Flow.Launcher.Core
{
    /// <summary>
    /// Helpers for restarting Flow Launcher when Squirrel's Update.exe is not
    /// available (for example when running a local dotnet build).
    /// </summary>
    public static class AppRestart
    {
        public const string RestartAfterArgument = "--restart-after";

        /// <summary>
        /// Returns true when the Squirrel Update.exe sits next to the current
        /// application directory, which is the layout used by installed and
        /// portable release builds.
        /// </summary>
        public static bool HasSquirrelUpdater(string baseDirectory)
        {
            if (string.IsNullOrEmpty(baseDirectory))
            {
                return false;
            }

            var directory = new DirectoryInfo(baseDirectory);
            var parent = directory.Parent;
            return parent != null && File.Exists(Path.Combine(parent.FullName, "Update.exe"));
        }

        public static ProcessStartInfo CreateRestartStartInfo(string executablePath, int processId,
            string entryAssemblyPath = null)
        {
            var directory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory;
            var arguments = $"{RestartAfterArgument} {processId}";
            if (string.Equals(Path.GetFileNameWithoutExtension(executablePath), "dotnet",
                    StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(entryAssemblyPath))
            {
                // Launching through "dotnet Flow.Launcher.dll" has dotnet.exe as
                // ProcessPath; pass the managed entry assembly back to dotnet.
                arguments = $"\"{entryAssemblyPath}\" {arguments}";
                directory = Path.GetDirectoryName(entryAssemblyPath) ?? directory;
            }
            return new ProcessStartInfo(executablePath)
            {
                Arguments = arguments,
                WorkingDirectory = directory,
                UseShellExecute = false,
            };
        }

        /// <summary>
        /// Waits for the previous Flow Launcher process to exit before this
        /// instance tries to take the single-instance mutex. Without this the
        /// replacement process would see the old instance still running and
        /// exit without restarting Flow.
        /// </summary>
        public static void WaitForPreviousInstance(string[] args)
        {
            if (args == null)
            {
                return;
            }

            var index = Array.IndexOf(args, RestartAfterArgument);
            if (index < 0 || index + 1 >= args.Length || !int.TryParse(args[index + 1], out var processId))
            {
                return;
            }

            try
            {
                using var process = Process.GetProcessById(processId);
                // Must wait for the old process to release the single-instance
                // mutex; timing out would let this instance exit immediately.
                process.WaitForExit();
            }
            catch (ArgumentException)
            {
                // The previous instance has already exited.
            }
            catch (Exception)
            {
                // Never block startup because a restart handshake failed.
            }
        }
    }
}
