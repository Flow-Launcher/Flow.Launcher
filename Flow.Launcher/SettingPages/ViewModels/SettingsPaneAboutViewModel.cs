using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Flow.Launcher.Core;
using Flow.Launcher.Core.Plugin;
using Flow.Launcher.Infrastructure;
using Flow.Launcher.Infrastructure.Logger;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.Plugin;

namespace Flow.Launcher.SettingPages.ViewModels;

public partial class SettingsPaneAboutViewModel : BaseModel
{
    private static readonly string ClassName = nameof(SettingsPaneAboutViewModel);

    private readonly Settings _settings;
    private readonly Updater _updater;

    public string LogFolderSize
    {
        get
        {
            var size = GetLogFiles().Sum(file => file.Length);
            return $"{Localize.clearlogfolder()} ({BytesToReadableString(size)})";
        }
    }

    public string CacheFolderSize
    {
        get
        {
            var size = GetCacheFiles().Sum(file => file.Length);
            return $"{Localize.clearcachefolder()} ({BytesToReadableString(size)})";
        }
    }

    public string Website => Constant.Website;
    public string SponsorPage => Constant.SponsorPage;
    public string ReleaseNotes => _updater.GitHubRepository + "/releases/latest";
    public string Documentation => Constant.Documentation;
    public string Docs => Constant.Docs;
    public string Github => Constant.GitHub;
    public string Crowdin => Constant.CrowdinProjectUrl;

    public string Version => Constant.Version switch
    {
        "1.0.0" => Constant.Dev,
        _ => Constant.Version
    };

    public string ActivatedTimes => Localize.about_activate_times(_settings.ActivateTimes);

    public class LogLevelData : DropdownDataGeneric<LOGLEVEL> { }

    public List<LogLevelData> LogLevels { get; } =
        DropdownDataGeneric<LOGLEVEL>.GetValues<LogLevelData>("LogLevel");

    public LOGLEVEL LogLevel
    {
        get => _settings.LogLevel;
        set
        {
            if (_settings.LogLevel != value)
            {
                _settings.LogLevel = value;

                Log.SetLogLevel(value);
            }
        }
    }

    public SettingsPaneAboutViewModel(Settings settings, Updater updater)
    {
        _settings = settings;
        _updater = updater;
        UpdateEnumDropdownLocalizations();
    }

    private void UpdateEnumDropdownLocalizations()
    {
        DropdownDataGeneric<LOGLEVEL>.UpdateLabels(LogLevels);
    }

    [RelayCommand]
    private void OpenWelcomeWindow()
    {
        var window = new WelcomeWindow();
        window.ShowDialog();
    }

    [RelayCommand]
    private void OpenTestReportWindow()
    {
        var reportWindow = new ReportWindow(
            new Exception("Dev Tools test exception")
        );
        reportWindow.Show();
    }

    [RelayCommand]
    private async Task OpenTestProgressWindowAsync()
    {
        using var cancellationTokenSource = new CancellationTokenSource();

        await ProgressBoxEx.ShowAsync(
            Localize.devtoolsProgressWindow(),
            async reportProgress =>
            {
                if (reportProgress == null)
                    return;

                var duration = TimeSpan.FromMinutes(1);
                var updateInterval = TimeSpan.FromSeconds(0.5);
                var totalSteps = (int)(duration.Ticks / updateInterval.Ticks);

                try
                {
                    for (var currentStep = 1; currentStep <= totalSteps; currentStep++)
                    {
                        await Task.Delay(updateInterval, cancellationTokenSource.Token).ConfigureAwait(false);
                        reportProgress((double)currentStep / totalSteps * 100);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Progress window cancel action triggers this path.
                }
            },
            cancellationTokenSource.Cancel);
    }

    [RelayCommand]
    private void OpenTestPluginUpdateWindow()
    {
        var window = new PluginUpdateWindow(new List<PluginUpdateInfo>());
        window.ShowDialog();
    }

    [RelayCommand]
    private void OpenTestMessageBox(string buttonType)
    {
        MessageBoxButton button;
        string caption;
        MessageBoxImage icon;

        switch (buttonType)
        {
            case "OK":
                button = MessageBoxButton.OK;
                caption = Localize.devtoolsMessageBoxOkLabel();
                icon = MessageBoxImage.Information;
                break;
            case "OKCancel":
                button = MessageBoxButton.OKCancel;
                caption = Localize.devtoolsMessageBoxOkCancelLabel();
                icon = MessageBoxImage.Question;
                break;
            case "YesNo":
                button = MessageBoxButton.YesNo;
                caption = Localize.devtoolsMessageBoxYesNoLabel();
                icon = MessageBoxImage.Question;
                break;
            case "YesNoCancel":
                button = MessageBoxButton.YesNoCancel;
                caption = Localize.devtoolsMessageBoxYesNoCancelLabel();
                icon = MessageBoxImage.Question;
                break;
            default:
                var ex = new ArgumentException($"Invalid button type: {buttonType}", nameof(buttonType));
                App.API.LogException(ClassName, "Invalid button type passed for Test MessageBox", ex);
                App.API.ShowMsg(Localize.devtoolsMessageBoxInvalidButtonType(buttonType));
                return;
        }

        var result = MessageBoxEx.Show(Localize.devtoolsMessageBoxTestMessage(), caption, button, icon);
        var resultText = GetMessageBoxResultText(result);
        App.API.ShowMsg(Localize.devtoolsMessageBoxResult(caption, resultText));
    }

    private static string GetMessageBoxResultText(MessageBoxResult result)
    {
        return result switch
        {
            MessageBoxResult.OK => Localize.commonOK(),
            MessageBoxResult.Cancel => Localize.commonCancel(),
            MessageBoxResult.Yes => Localize.commonYes(),
            MessageBoxResult.No => Localize.commonNo(),
            MessageBoxResult.None => Localize.none(),
            _ => result.ToString()
        };
    }

    [RelayCommand]
    private void AskClearLogFolderConfirmation()
    {
        var confirmResult = App.API.ShowMsgBox(
            Localize.clearlogfolderMessage(),
            Localize.clearlogfolder(),
            MessageBoxButton.YesNo
        );

        if (confirmResult == MessageBoxResult.Yes)
        {
            if (!ClearLogFolder())
            {
                App.API.ShowMsgBox(Localize.clearfolderfailMessage());
            }
        }
    }

    [RelayCommand]
    private void AskClearCacheFolderConfirmation()
    {
        var confirmResult = App.API.ShowMsgBox(
            Localize.clearcachefolderMessage(),
            Localize.clearcachefolder(),
            MessageBoxButton.YesNo
        );

        if (confirmResult == MessageBoxResult.Yes)
        {
            if (!ClearCacheFolder())
            {
                App.API.ShowMsgBox(Localize.clearfolderfailMessage());
            }
        }
    }

    [RelayCommand]
    private void OpenSettingsFolder()
    {
        App.API.OpenDirectory(DataLocation.SettingsDirectory);
    }

    [RelayCommand]
    private void OpenParentOfSettingsFolder(object parameter)
    {
        string settingsFolderPath = Path.Combine(DataLocation.SettingsDirectory);
        string parentFolderPath = Path.GetDirectoryName(settingsFolderPath);
        App.API.OpenDirectory(parentFolderPath);
    }

    [RelayCommand]
    private void OpenCacheFolder()
    {
        App.API.OpenDirectory(DataLocation.CacheDirectory);
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        App.API.OpenDirectory(GetLogDir(Constant.Version).FullName);
    }

    [RelayCommand]
    private Task UpdateAppAsync() => _updater.UpdateAppAsync(false);

    private bool ClearLogFolder()
    {
        var success = true;
        var logDirectory = GetLogDir();
        var logFiles = GetLogFiles();

        logFiles.ForEach(f =>
        {
            try
            {
                f.Delete();
            }
            catch (Exception e)
            {
                App.API.LogException(ClassName, $"Failed to delete log file: {f.Name}", e);
                success = false;
            }
        });

        logDirectory.EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
            // Do not clean log files of current version
            .Where(dir => !Constant.Version.Equals(dir.Name))
            .ToList()
            .ForEach(dir =>
            {
                try
                {
                    // Log folders are the last level of folders
                    dir.Delete(recursive: false);
                }
                catch (Exception e)
                {
                    App.API.LogException(ClassName, $"Failed to delete log directory: {dir.Name}", e);
                    success = false;
                }
            });

        OnPropertyChanged(nameof(LogFolderSize));

        return success;
    }

    private static DirectoryInfo GetLogDir(string version = "")
    {
        return new DirectoryInfo(Path.Combine(DataLocation.LogDirectory, version));
    }

    private static List<FileInfo> GetLogFiles(string version = "")
    {
        return GetLogDir(version).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
    }

    private bool ClearCacheFolder()
    {
        var success = true;
        var cacheDirectory = GetCacheDir();
        var pluginCacheDirectory = GetPluginCacheDir();
        var cacheFiles = GetCacheFiles();

        cacheFiles.ForEach(f =>
        {
            try
            {
                f.Delete();
            }
            catch (Exception e)
            {
                App.API.LogException(ClassName, $"Failed to delete cache file: {f.Name}", e);
                success = false;
            }
        });

        // Check if plugin cache directory exists before attempting to delete
        // Or it will throw DirectoryNotFoundException in `pluginCacheDirectory.EnumerateDirectories`
        if (pluginCacheDirectory.Exists)
        {
            // Firstly, delete plugin cache directories
            pluginCacheDirectory.EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
                .ToList()
                .ForEach(dir =>
                {
                    try
                    {
                        // Plugin may create directories in its cache directory
                        dir.Delete(recursive: true);
                    }
                    catch (Exception e)
                    {
                        App.API.LogException(ClassName, $"Failed to delete cache directory: {dir.Name}", e);
                        success = false;
                    }
                });

            // Then, delete plugin directory
            var dir = pluginCacheDirectory;
            try
            {
                dir.Delete(recursive: false);
            }
            catch (Exception e)
            {
                App.API.LogException(ClassName, $"Failed to delete cache directory: {dir.Name}", e);
                success = false;
            }
        }

        // Raise regardless to cover scenario where size needs to be recalculated if the folder is manually removed on disk.
        OnPropertyChanged(nameof(CacheFolderSize));

        return success;
    }

    private static DirectoryInfo GetCacheDir()
    {
        return new DirectoryInfo(DataLocation.CacheDirectory);
    }

    private static DirectoryInfo GetPluginCacheDir()
    {
        return new DirectoryInfo(DataLocation.PluginCacheDirectory);
    }

    private static List<FileInfo> GetCacheFiles()
    {
        return GetCacheDir().EnumerateFiles("*", SearchOption.AllDirectories).ToList();
    }

    internal static string BytesToReadableString(long bytes)
    {
        const int scale = 1024;
        string[] orders = { "B", "KB", "MB", "GB" };
        var orderIndex = 0;
        long max = 1;

        if (bytes <= 0) return "0 B";

        while (orderIndex < orders.Length - 1 &&
               decimal.Round(decimal.Divide(bytes, max), 2) >= scale)
        {
            max *= scale;
            orderIndex++;
        }

        return $"{decimal.Divide(bytes, max):##.##} {orders[orderIndex]}";
    }
    
    public string SettingWindowFont
    {
        get => _settings.SettingWindowFont;
        set
        {
            if (_settings.SettingWindowFont != value)
            {
                _settings.SettingWindowFont = value;
                OnPropertyChanged();
            }
        }
    }

    [RelayCommand]
    private void ResetSettingWindowFont()
    {
        SettingWindowFont = Win32Helper.GetSystemDefaultFont(false);
    }

    [RelayCommand]
    private void OpenReleaseNotes()
    {
        var releaseNotesWindow = new ReleaseNotesWindow();
        releaseNotesWindow.Show();
    }

    [RelayCommand]
    private void OpenSponsorPage()
    {
        App.API.OpenUrl(SponsorPage);
    }
}
