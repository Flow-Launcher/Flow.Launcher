using Flow.Launcher.Plugin.SharedHelpers;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class ActionKeywordHelperTest
    {
        [TestCase("  ff   search ff  ", new[] { "ff", "search" })]
        [TestCase("ff\tsearch\r\nthird", new[] { "ff", "search", "third" })]
        public void SplitActionKeyword_ReturnsDistinctKeywords(string input, string[] expected)
        {
            var result = ActionKeywordHelper.SplitActionKeyword(input);

            Assert.That(result, Is.EqualTo(expected));
        }

        [Test]
        public void SplitActionKeyword_ReturnsEmptyForNull()
        {
            Assert.That(ActionKeywordHelper.SplitActionKeyword(null), Is.Empty);
        }

        [TestCase("   ")]
        [TestCase("\t\r\n")]
        public void SplitActionKeyword_ReturnsEmptyForWhitespace(string input)
        {
            Assert.That(ActionKeywordHelper.SplitActionKeyword(input), Is.Empty);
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
