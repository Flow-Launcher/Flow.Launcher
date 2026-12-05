using Flow.Launcher.Plugin.SharedHelpers;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class ActionKeywordHelperTest
    {
        [Test]
        public void SplitActionKeyword_ReturnsDistinctKeywords()
        {
            var result = ActionKeywordHelper.SplitActionKeyword("  ff   search ff  ");

            Assert.That(result, Is.EqualTo(new[] { "ff", "search" }));
        }

        [Test]
        public void SplitActionKeyword_ReturnsEmptyForNull()
        {
            Assert.That(ActionKeywordHelper.SplitActionKeyword(null), Is.Empty);
        }

        [Test]
        public void SplitActionKeyword_ReturnsEmptyForWhitespace()
        {
            Assert.That(ActionKeywordHelper.SplitActionKeyword("   "), Is.Empty);
        }

        [TestCase("ff search", "ff", true)]
        [TestCase("ff search", "search", true)]
        [TestCase("ff search", "f", false)]
        [TestCase("doc *", "*", true)]
        [TestCase("", "ff", false)]
        public void ContainsActionKeyword_ReturnsExpected(string keywordStr, string keyword, bool expected)
        {
            Assert.That(ActionKeywordHelper.ContainsActionKeyword(keywordStr, keyword), Is.EqualTo(expected));
        }

        [TestCase("foo ff", new[] { "ff" }, true)]
        [TestCase("foo bar", new[] { "ff" }, false)]
        [TestCase("foo bar", new[] { "bar", "baz" }, true)]
        public void ContainsAnyActionKeyword_ReturnsExpected(string keywordStr, string[] existingKeywords, bool expected)
        {
            Assert.That(ActionKeywordHelper.ContainsAnyActionKeyword(keywordStr, existingKeywords), Is.EqualTo(expected));
        }
    }
}
