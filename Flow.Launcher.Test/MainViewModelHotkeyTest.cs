using System.Reflection;
using System.Runtime.CompilerServices;
using Flow.Launcher.Infrastructure.UserSettings;
using Flow.Launcher.ViewModel;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class MainViewModelHotkeyTest
{
    [TestCase("Ctrl+Foo")]
    [TestCase("Foo")]
    [TestCase("Ctrl+999")]
    public void GivenUnparsableHotkeyInSettings_WhenHotkeyIsRead_ThenDefaultHotkeyIsReturned(string hotkey)
    {
        var viewModel = CreateViewModel(new Settings { PreviewHotkey = hotkey });

        Assert.That(viewModel.PreviewHotkey, Is.EqualTo("F1"));
    }

    [TestCase("Ctrl+Shift+P")]
    [TestCase("")]
    public void GivenParsableHotkeyInSettings_WhenHotkeyIsRead_ThenConfiguredHotkeyIsReturned(string hotkey)
    {
        var viewModel = CreateViewModel(new Settings { PreviewHotkey = hotkey });

        Assert.That(viewModel.PreviewHotkey, Is.EqualTo(hotkey));
    }

    private static MainViewModel CreateViewModel(Settings settings)
    {
        var viewModel = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel)
            .GetField("<Settings>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(viewModel, settings);
        return viewModel;
    }
}
