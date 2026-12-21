using System.Threading;
using System.Windows.Controls;
using System.Windows.Markup;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[Apartment(ApartmentState.STA)]
public class ResultListBoxLanguageTest
{
    [Test]
    public void ResultListFollowsSearchTextLanguageChanges()
    {
        var results = new ResultListBox();
        var parent = new Grid();
        parent.Resources["SearchTextLanguage"] = XmlLanguage.GetLanguage("zh-CN");
        parent.Children.Add(results);

        Assert.That(results.Language, Is.EqualTo(XmlLanguage.GetLanguage("zh-CN")));

        parent.Resources["SearchTextLanguage"] = XmlLanguage.GetLanguage("zh-TW");

        Assert.That(results.Language, Is.EqualTo(XmlLanguage.GetLanguage("zh-TW")));
    }
}
