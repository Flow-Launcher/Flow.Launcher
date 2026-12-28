using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Flow.Launcher.Infrastructure;
using Microsoft.Win32;
using Microsoft.Win32.TaskScheduler;

#nullable enable

namespace Flow.Launcher.Helper;

public class AutoStartup
{
    private static readonly string ClassName = nameof(AutoStartup);

    private const string StartupPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string LogonTaskName = $"{Constant.FlowLauncher} Startup";
    private const string LogonTaskDesc = $"{Constant.FlowLauncher} Auto Startup";

    // Squirrel installs each version in its own app-<version> folder and keeps
    // Update.exe in the install root. Pointing auto-startup directly at
    // Constant.ExecutablePath pins it to the version that created the entry,
    // so after an update the old version keeps launching at logon (and keeps
    // prompting to update) until the new version is started manually.
    // Launching through Update.exe --processStart resolves the latest
    // installed version instead, the same way Squirrel's own shortcuts do.
    // Fall back to the executable itself when there is no Squirrel layout
    // (e.g. a dev build), where the versioned-folder problem does not exist.
    private static string SquirrelUpdatePath => Path.Combine(Constant.ApplicationDirectory, "Update.exe");

    // Update.exe sitting next to us is not by itself proof of a Squirrel
    // install: post_build.ps1 also copies it beside the release output
    // (Output\Update.exe next to Output\Release), where --processStart
    // would find no app-<version> folder to launch from. Only use the
    // launcher when we are actually running from a versioned
    // app-<version> folder under the install root.
    private static bool IsInSquirrelVersionFolder
    {
        get
        {
            var folderName = Path.GetFileName(
                Constant.ProgramDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return folderName.StartsWith("app-", StringComparison.OrdinalIgnoreCase)
                && folderName.Length > "app-".Length;
        }
    }

    private static bool UseSquirrelLauncher => IsInSquirrelVersionFolder && File.Exists(SquirrelUpdatePath);

    private static string StartupExecutablePath => UseSquirrelLauncher ? SquirrelUpdatePath : Constant.ExecutablePath;

    private static string StartupArguments => UseSquirrelLauncher ? $"--processStart {Constant.ApplicationFileName}" : string.Empty;

    private static string StartupRegistryCommand => string.IsNullOrEmpty(StartupArguments)
        ? $"\"{StartupExecutablePath}\""
        : $"\"{StartupExecutablePath}\" {StartupArguments}";

    public static void CheckIsEnabled(bool useLogonTaskForStartup)
    {
        // We need to check both because if both of them are enabled,
        // Hide Flow Launcher on startup will not work since the later one will trigger main window show event
        var logonTaskEnabled = CheckLogonTask();
        var registryEnabled = CheckRegistry();
        if (useLogonTaskForStartup)
        {
            // Enable logon task
            if (!logonTaskEnabled)
            {
                try
                {
                    Enable(true);
                }
                catch
                {
                    // App.AutoStartup marks auto-startup as disabled when
                    // this throws, so remove the fallback registry entry
                    // instead of leaving it active behind a disabled setting.
                    RemoveFallbackEntry(registryEnabled, false);
                    throw;
                }
            }
            // Disable registry
            if (registryEnabled)
            {
                Disable(false);
            }
        }
        else
        {
            // Enable registry
            if (!registryEnabled)
            {
                try
                {
                    Enable(false);
                }
                catch
                {
                    RemoveFallbackEntry(logonTaskEnabled, true);
                    throw;
                }
            }
            // Disable logon task
            if (logonTaskEnabled)
            {
                Disable(true);
            }
        }
    }

    private static void RemoveFallbackEntry(bool fallbackEnabled, bool fallbackIsLogonTask)
    {
        if (!fallbackEnabled)
        {
            return;
        }

        try
        {
            Disable(fallbackIsLogonTask);
        }
        catch (Exception e)
        {
            // Keep the original registration failure as the reported error.
            App.API.LogError(ClassName, $"Failed to remove fallback auto-startup entry: {e}");
        }
    }

    private static bool CheckLogonTask()
    {
        using var taskService = new TaskService();
        var task = taskService.RootFolder.AllTasks.FirstOrDefault(t => t.Name == LogonTaskName);
        if (task != null)
        {
            try
            {
                // Check if the action still matches the expected startup command.
                // If not (e.g. it points at an old app-<version> folder), we need
                // to recreate the task.
                var needsRecreation = task.Definition.Actions.FirstOrDefault() is not ExecAction execAction
                    || !(execAction.Path ?? string.Empty).Trim().Trim('"')
                        .Equals(StartupExecutablePath, StringComparison.OrdinalIgnoreCase)
                    || !(execAction.Arguments ?? string.Empty).Trim()
                        .Equals(StartupArguments, StringComparison.OrdinalIgnoreCase)
                    || task.Definition.Settings.Priority != ProcessPriorityClass.Normal;
                if (needsRecreation && !ScheduleLogonTask())
                {
                    // RegisterTaskDefinition creates or updates the task, so
                    // there is no need to delete the old one first: if
                    // registering the new definition fails, the old task is
                    // still in place. Surface the failure instead of
                    // silently leaving auto-startup pointing at the old
                    // version (or, with delete-then-create, gone entirely).
                    throw new InvalidOperationException(
                        "Failed to update the auto-startup logon task to the current startup command.");
                }

                return true;
            }
            catch (Exception e)
            {
                App.API.LogError(ClassName, $"Failed to check logon task: {e}");
                throw; // Throw exception so that App.AutoStartup can show error message
            }
        }

        return false;
    }

    private static bool CheckRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupPath, true);
            var rawAction = key?.GetValue(Constant.FlowLauncher);
            if (rawAction == null)
            {
                return false;
            }

            // A value exists, so the entry counts as enabled even when it
            // is empty or not a string at all: reporting it as disabled
            // would leave the residual value behind in logon-task mode,
            // where CheckIsEnabled only removes the registry entry when
            // this returns true. Such a value is stale and is repaired
            // below like any other mismatch.
            var action = rawAction as string;

            // Check if the entry still matches the expected startup command.
            // If not (e.g. it points at an old app-<version> folder), rewrite
            // it; SetValue overwrites in place, so there is no need to delete
            // the old value first. Note the stored value is quoted and may
            // carry arguments, so compare against the full command.
            if (action == null
                || string.IsNullOrWhiteSpace(action)
                || !action.Trim().Equals(StartupRegistryCommand, StringComparison.OrdinalIgnoreCase))
            {
                ScheduleRegistry();
            }

            return true;
        }
        catch (Exception e)
        {
            App.API.LogError(ClassName, $"Failed to check registry: {e}");
            throw; // Throw exception so that App.AutoStartup can show error message
        }
    }

    public static void DisableViaLogonTaskAndRegistry()
    {
        Disable(true);
        Disable(false);
    }

    public static void ChangeToViaLogonTask()
    {
        // Register the replacement first: if it fails, the existing
        // registry entry is still in place and auto-startup keeps
        // working instead of being lost in the migration.
        Enable(true);
        Disable(false);
    }

    public static void ChangeToViaRegistry()
    {
        // Same as above: only remove the logon task once the registry
        // entry has been registered successfully.
        Enable(false);
        Disable(true);
    }

    private static void Disable(bool logonTask)
    {
        try
        {
            if (logonTask)
            {
                if (!UnscheduleLogonTask())
                {
                    throw new InvalidOperationException(
                        "Failed to remove the auto-startup logon task.");
                }
            }
            else
            {
                UnscheduleRegistry();
            }
        }
        catch (Exception e)
        {
            App.API.LogError(ClassName, $"Failed to disable auto-startup: {e}");
            throw;
        }
    }

    private static void Enable(bool logonTask)
    {
        try
        {
            if (logonTask)
            {
                // ScheduleLogonTask reports failure by returning false
                // instead of throwing; surface it so callers do not
                // remove the other startup entry (or report success)
                // when nothing was actually registered.
                if (!ScheduleLogonTask())
                {
                    throw new InvalidOperationException(
                        "Failed to register the auto-startup logon task.");
                }
            }
            else
            {
                ScheduleRegistry();
            }
        }
        catch (Exception e)
        {
            App.API.LogError(ClassName, $"Failed to enable auto-startup: {e}");
            throw;
        }
    }

    private static bool ScheduleLogonTask()
    {
        using var td = TaskService.Instance.NewTask();
        td.RegistrationInfo.Description = LogonTaskDesc;
        td.Triggers.Add(new LogonTrigger { UserId = WindowsIdentity.GetCurrent().Name, Delay = TimeSpan.FromSeconds(2) });
        td.Actions.Add(StartupExecutablePath, StartupArguments);

        if (IsCurrentUserIsAdmin())
        {
            td.Principal.RunLevel = TaskRunLevel.Highest;
        }

        td.Settings.StopIfGoingOnBatteries = false;
        td.Settings.DisallowStartIfOnBatteries = false;
        td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
        td.Settings.Priority = ProcessPriorityClass.Normal;

        try
        {
            TaskService.Instance.RootFolder.RegisterTaskDefinition(LogonTaskName, td);
            return true;
        }
        catch (Exception e)
        {
            App.API.LogError(ClassName, $"Failed to schedule logon task: {e}");
            return false;
        }
    }

    private static bool UnscheduleLogonTask()
    {
        using var taskService = new TaskService();
        try
        {
            // Deleting an already-absent task is successful cleanup, not a
            // failure: registry-mode users have no logon task, and treating
            // that as an error would abort removal of the registry entry.
            if (taskService.RootFolder.AllTasks.All(t => t.Name != LogonTaskName))
            {
                return true;
            }

            taskService.RootFolder.DeleteTask(LogonTaskName);
            return true;
        }
        catch (Exception e)
        {
            App.API.LogError(ClassName, $"Failed to unschedule logon task: {e}");
            return false;
        }
    }

    private static bool IsCurrentUserIsAdmin()
    {
        var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool UnscheduleRegistry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(StartupPath, true);
        key?.DeleteValue(Constant.FlowLauncher, false);
        return true;
    }

    private static bool ScheduleRegistry()
    {
        // CreateSubKey creates the Run key when it does not exist yet;
        // OpenSubKey would return null in that case and the write below
        // would be silently skipped while still reporting success, so
        // auto-startup would never actually be registered.
        using var key = Registry.CurrentUser.CreateSubKey(StartupPath, true)
            ?? throw new InvalidOperationException(
                $"Failed to open or create the auto-startup registry key: {StartupPath}");
        key.SetValue(Constant.FlowLauncher, StartupRegistryCommand);
        return true;
    }
}
