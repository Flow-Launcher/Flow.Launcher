using Flow.Launcher.SettingPages.ViewModels;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class SettingsPaneAboutViewModelTest
{
    [SetCulture("en-US")]
    [TestCase(0, "0 B")]
    [TestCase(1, "1 B")]
    [TestCase(1023, "1023 B")]
    [TestCase(1024, "1 KB")]
    [TestCase(1536, "1.5 KB")]
    [TestCase(1048575, "1 MB")]
    [TestCase(1048576, "1 MB")]
    [TestCase(1073741824, "1 GB")]
    public void BytesToReadableString_WhenFormattingBytes_ThenShouldBeExpectedResult(long bytes, string expectedResult)
    {
        Assert.That(SettingsPaneAboutViewModel.BytesToReadableString(bytes), Is.EqualTo(expectedResult));
    }
}
