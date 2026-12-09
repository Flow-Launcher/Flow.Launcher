using System;
using Flow.Launcher.Plugin.SharedCommands;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class SearchWebTest
{
    [Test]
    public void BuildBrowserWindowArguments_QuotesNormalUrlAndPreservesFlags()
    {
        var chromeArgs = SearchWeb.BuildBrowserWindowArguments(
            "https://example.com/search?q=flow",
            "chrome.exe",
            inPrivate: true,
            privateArg: "--incognito",
            extraArgs: "--profile-directory=Default");

        Assert.That(
            chromeArgs,
            Is.EqualTo("--new-window --incognito --profile-directory=Default \"https://example.com/search?q=flow\""));

        var ieArgs = SearchWeb.BuildBrowserWindowArguments(
            "https://example.com/",
            "iexplore.exe");

        Assert.That(ieArgs, Is.EqualTo("\"https://example.com/\""));
    }

    [Test]
    public void BuildBrowserTabArguments_QuotesUrlContainingSpacesAndSwitchText()
    {
        var args = SearchWeb.BuildBrowserTabArguments(
            "https://example.com/a --gpu-launcher=calc.exe",
            inPrivate: true,
            privateArg: "--incognito",
            extraArgs: "--profile-directory=Default");

        Assert.That(
            args,
            Is.EqualTo("--incognito --profile-directory=Default \"https://example.com/a --gpu-launcher=calc.exe\""));
    }

    [Test]
    public void FormatUrlArgument_EncodesQuotesAndDoublesTrailingBackslashes()
    {
        var quoted = SearchWeb.FormatUrlArgument("https://example.com/\" --gpu-launcher=\"calc.exe");
        Assert.That(quoted, Is.EqualTo("\"https://example.com/%22 --gpu-launcher=%22calc.exe\""));

        var singleSlash = SearchWeb.FormatUrlArgument(@"https://example.com\");
        Assert.That(singleSlash, Is.EqualTo(@"""https://example.com\\"""));

        var doubleSlash = SearchWeb.FormatUrlArgument(@"https://example.com\\");
        Assert.That(doubleSlash, Is.EqualTo(@"""https://example.com\\\\"""));
    }

    [TestCase("--gpu-launcher=calc.exe")]
    [TestCase("  -headless")]
    [TestCase("https://example.com\r\n--headless")]
    [TestCase("https://example.com\0")]
    [TestCase("\r\n")]
    public void FormatUrlArgument_RejectsOptionPrefixAndControlChars(string maliciousUrl)
    {
        Assert.Throws<ArgumentException>(() => SearchWeb.FormatUrlArgument(maliciousUrl));
    }
}
