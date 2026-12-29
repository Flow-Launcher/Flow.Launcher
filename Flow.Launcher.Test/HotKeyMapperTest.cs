using Flow.Launcher.Helper;
using Flow.Launcher.Infrastructure.UserSettings;
using NHotkey;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class HotKeyMapperTest
{
    [Test]
    public void GivenMainViewModelNotInitialized_WhenToggleHotkeyIsPressed_ThenNothingThrows()
    {
        // HotKeyMapper.Initialize() was never called, so its view model is null.
        Assert.DoesNotThrow(() => HotKeyMapper.OnToggleHotkey(null, new HotkeyEventArgs("test")));
        Assert.DoesNotThrow(() => HotKeyMapper.OnToggleHotkeyWithChefKeys());
    }

    [Test]
    public void GivenMainViewModelNotInitialized_WhenCustomQueryHotkeyIsPressed_ThenNothingThrows()
    {
        var hotkey = new CustomPluginHotkey("Alt + F1", "test");

        Assert.DoesNotThrow(() => HotKeyMapper.OnCustomQueryHotkey(hotkey));
    }
}
