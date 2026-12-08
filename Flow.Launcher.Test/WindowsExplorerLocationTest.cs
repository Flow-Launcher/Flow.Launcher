using Flow.Launcher.Infrastructure.DialogJump.Models;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class WindowsExplorerLocationTest
{
    [TestCase("file:///C:/Program%20Files", @"C:\Program Files")]
    // Explorer reports "ü" as %FC (not UTF-8)
    [TestCase("file:///C:/B%FCcher", "C:\\B\u00FCcher")]
    // A decoded %NAME% must not be expanded as an environment variable
    [TestCase("file:///C:/env%25USERNAME%25", @"C:\env%USERNAME%")]
    [TestCase("file://server/share/folder", @"\\server\share\folder")]
    [TestCase("file:///C:/", @"C:\")]
    // Converts to the drive-relative \E$\a, so it is rejected
    [TestCase("file:///E$/a", null)]
    public void NormalizeLocation_ConvertsFileUrl(string locationUrl, string expected)
    {
        Assert.That(WindowsExplorerWindow.NormalizeLocation(locationUrl), Is.EqualTo(expected));
    }
}
