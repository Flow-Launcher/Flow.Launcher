using Flow.Launcher.Helper;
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
}
