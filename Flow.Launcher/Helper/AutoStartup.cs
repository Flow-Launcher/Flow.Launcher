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

    private static bool UseSquirrelLauncher => File.Exists(SquirrelUpdatePath);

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
                Enable(true);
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
                Enable(false);
            }
            // Disable logon task
            if (logonTaskEnabled)
            {
                Disable(true);
            }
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
                // to unschedule and reschedule the task.
                var needsRecreation = task.Definition.Actions.FirstOrDefault() is not ExecAction execAction
                    || !(execAction.Path ?? string.Empty).Trim().Trim('"')
                        .Equals(StartupExecutablePath, StringComparison.OrdinalIgnoreCase)
                    || !(execAction.Arguments ?? string.Empty).Trim()
                        .Equals(StartupArguments, StringComparison.OrdinalIgnoreCase)
                    || task.Definition.Settings.Priority != ProcessPriorityClass.Normal;
                if (needsRecreation)
                {
                    UnscheduleLogonTask();
                    ScheduleLogonTask();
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
            var action = key?.GetValue(Constant.FlowLauncher) as string;
            if (string.IsNullOrEmpty(action))
            {
                return false;
            }

            // Check if the entry still matches the expected startup command.
            // If not (e.g. it points at an old app-<version> folder), we need
            // to unschedule and reschedule it. Note the stored value is quoted
            // and may carry arguments, so compare against the full command.
            if (!action.Trim().Equals(StartupRegistryCommand, StringComparison.OrdinalIgnoreCase))
            {
                UnscheduleRegistry();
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
        Disable(false);
        Enable(true);
    }

    public static void ChangeToViaRegistry()
    {
        Disable(true);
        Enable(false);
    }

    private static void Disable(bool logonTask)
    {
        try
        {
            if (logonTask)
            {
                UnscheduleLogonTask();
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
                ScheduleLogonTask();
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
        using var key = Registry.CurrentUser.OpenSubKey(StartupPath, true);
        key?.SetValue(Constant.FlowLauncher, StartupRegistryCommand);
        return true;
    }
}
