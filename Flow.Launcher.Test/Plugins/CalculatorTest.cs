using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Flow.Launcher.Plugin.Calculator;
using Flow.Launcher.Plugin.Calculator.Storage;
using Mages.Core;
using NUnit.Framework;
using NUnit.Framework.Legacy;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class CalculatorPluginTest
    {
        private readonly Main _plugin;
        private readonly Settings _settings = new()
        {
            DecimalSeparator = DecimalSeparator.UseSystemLocale,
            MaxDecimalPlaces = 10,
            ShowErrorMessage = false, // Make sure we return the empty results when error occurs
            UseThousandsSeparator = true, // Default value
            EnableHistory = true,
        };
        private readonly Engine _engine = new(new Configuration
        {
            Scope = new Dictionary<string, object>
            {
                { "e", Math.E }, // e is not contained in the default mages engine
            }
        });

        public CalculatorPluginTest()
        {
            _plugin = new Main();
            
            var settingField = typeof(Main).GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance);
            if (settingField == null)
                Assert.Fail("Could not find field '_settings' on Flow.Launcher.Plugin.Calculator.Main");
            settingField.SetValue(_plugin, _settings);

            var engineField = typeof(Main).GetField("MagesEngine", BindingFlags.NonPublic | BindingFlags.Static);
            if (engineField == null)
                Assert.Fail("Could not find static field 'MagesEngine' on Flow.Launcher.Plugin.Calculator.Main");
            engineField.SetValue(null, _engine);

            SetHistory(new History());
        }

        [SetUp]
        public void SetUp()
        {
            SetHistory(new History());
        }

        [Test]
        public void ThousandsSeparatorTest_Enabled()
        {
            _settings.UseThousandsSeparator = true;

            _settings.DecimalSeparator = DecimalSeparator.Dot;
            var result = GetCalculationResult("1000+234");
            // When thousands separator is enabled, the result should contain a separator
            // Since decimal separator is dot, thousands separator should be comma
            ClassicAssert.AreEqual("1,234", result);

            _settings.DecimalSeparator = DecimalSeparator.Comma;
            var result2 = GetCalculationResult("1000+234");
            // When thousands separator is enabled, the result should contain a separator
            // Since decimal separator is comma, thousands separator should be dot
            ClassicAssert.AreEqual("1.234", result2);
        }

        [Test]
        public void ThousandsSeparatorTest_Disabled()
        {
            _settings.UseThousandsSeparator = false;
            _settings.DecimalSeparator = DecimalSeparator.UseSystemLocale;

            var result = GetCalculationResult("1000+234");
            ClassicAssert.AreEqual("1234", result);
        }

        [Test]
        public void ThousandsSeparatorTest_LargeNumber()
        {
            _settings.UseThousandsSeparator = false;
            _settings.DecimalSeparator = DecimalSeparator.UseSystemLocale;

            var result = GetCalculationResult("1000000+234567");
            ClassicAssert.AreEqual("1234567", result);
        }

        [Test]
        public void CalculationHistory_IsStoredWhenEnabled()
        {
            _settings.EnableHistory = true;

            _plugin.Query(new Plugin.Query { Search = "1+1" });
            WaitForHistoryDebounce();

            ClassicAssert.AreEqual(1, GetHistory().Items.Count);
            var item = GetHistory().Items[0];
            ClassicAssert.AreEqual("1+1", item.Query);
            ClassicAssert.AreEqual("2", item.CalcResult);
            ClassicAssert.AreNotEqual(default(DateTime), item.CalculatedAt);
        }

        [Test]
        public void CalculationHistory_IsNotReturnedWhenDisabled()
        {
            _settings.EnableHistory = true;
            _plugin.Query(new Plugin.Query { Search = "1+1" });
            WaitForHistoryDebounce();

            _settings.EnableHistory = false;
            var results = _plugin.Query(new Plugin.Query { Search = "2+2" });

            ClassicAssert.AreEqual(1, results.Count);
            ClassicAssert.AreEqual("4", results[0].CopyText);
        }

        [Test]
        public void CalculationHistory_ShowsQueryAndResultWithChangeQueryAction()
        {
            _settings.EnableHistory = true;
            _settings.HistoryCreationMode = HistoryCreationMode.OnQuery;

            _plugin.Query(new Plugin.Query { Search = "1+1" });
            WaitForHistoryDebounce();

            var results = _plugin.Query(new Plugin.Query { Search = "5+5" });

            var historyResult = results.FirstOrDefault(x => x.ShowBadge);
            ClassicAssert.IsNotNull(historyResult);
            ClassicAssert.AreEqual("1+1 = 2", historyResult!.Title);
            ClassicAssert.AreEqual("2", historyResult.CopyText);
            ClassicAssert.IsNotNull(historyResult.Action);
        }

        [Test]
        public void CalculationHistory_IncompleteQueryDoesNotSavePreviousResult()
        {
            _settings.EnableHistory = true;
            _settings.HistoryCreationMode = HistoryCreationMode.OnQuery;

            _plugin.Query(new Plugin.Query { Search = "2" });
            // An incomplete expression invalidates the pending "2" entry.
            _plugin.Query(new Plugin.Query { Search = "2+" });
            WaitForHistoryDebounce();

            ClassicAssert.AreEqual(0, GetHistory().Items.Count);
        }

        [Test]
        public void CalculationHistory_FlushesPendingItemOnSave()
        {
            _settings.EnableHistory = true;
            _settings.HistoryCreationMode = HistoryCreationMode.OnQuery;

            _plugin.Query(new Plugin.Query { Search = "3+3" });
            _plugin.Save();

            ClassicAssert.AreEqual(1, GetHistory().Items.Count);
            ClassicAssert.AreEqual("3+3", GetHistory().Items[0].Query);
        }

        // Basic operations
        [TestCase(@"1+1", "2")]
        [TestCase(@"2-1", "1")]
        [TestCase(@"2*2", "4")]
        [TestCase(@"4/2", "2")]
        [TestCase(@"2^3", "8")]
        // Decimal places
        [TestCase(@"10/3", "3.3333333333")]
        // Parentheses
        [TestCase(@"(1+2)*3", "9")]
        [TestCase(@"2^(1+2)", "8")]
        // Functions
        [TestCase(@"pow(2,3)", "8")]
        [TestCase(@"pow(sqrt(4),3)", "8")]
        [TestCase(@"pow(min(2,3),3)", "8")]
        [TestCase(@"pow(2,sqrt(9))", "8")]
        [TestCase(@"pow(pow(2,2),3)", "64")]
        [TestCase(@"pow(1+sqrt(4),3)", "27")]
        [TestCase(@"pow(2,1+1)", "4")]
        [TestCase(@"pow( 2 , 3 )", "8")]
        [TestCase(@"min(1,-1,-2)", "-2")]
        [TestCase(@"max(1,-1,-2)", "1")]
        [TestCase(@"sqrt(16)", "4")]
        [TestCase(@"sin(pi)", "0.0000000000")]
        [TestCase(@"cos(0)", "1")]
        [TestCase(@"tan(0)", "0")]
        [TestCase(@"log10(100)", "2")]
        [TestCase(@"log(100)", "2")]
        [TestCase(@"log(sqrt(10000))", "2")]
        [TestCase(@"log2(8)", "3")]
        [TestCase(@"ln(e)", "1")]
        [TestCase(@"ln(sqrt(e))", "0.5")]
        [TestCase(@"abs(-5)", "5")]
        // Whitespace before function parentheses
        [TestCase(@"pow (2,3)", "8")]
        [TestCase(@"pow (sqrt (4), 3)", "8")]
        [TestCase(@"pow  ( 2 , 3 )", "8")]
        [TestCase(@"POW (SQRT (4),3)", "8")]
        [TestCase(@"log (100)", "2")]
        [TestCase(@"log (sqrt (10000))", "2")]
        [TestCase(@"ln (e)", "1")]
        [TestCase(@"ln (sqrt (e))", "0.5")]
        [TestCase(@"ln (ln (e))", "0")]
        [TestCase(@"min (2, 3)", "2")]
        [TestCase(@"sqrt (16)", "4")]
        [TestCase(@"sin (0)", "0")]
        [TestCase(@"log10 (100)", "2")]
        [TestCase(@"abs (-5)", "5")]
        // Constants
        [TestCase(@"pi", "3.1415926536")]
        // Complex expressions
        [TestCase(@"(2+3)*sqrt(16)-log(100)/ln(e)", "18")]
        [TestCase(@"sin(pi/2)+cos(0)+tan(0)", "2")]
        // Error handling (should return empty result)
        [TestCase(@"10/0", "")]
        [TestCase(@"sqrt(-1)", "")]
        [TestCase(@"log(0)", "")]
        [TestCase(@"invalid_expression", "")]
        // String literals should not be rewritten as function calls
        [TestCase(@"length(""ln(e)"")", "5")]
        [TestCase(@"length(""log(100)"")", "8")]
        [TestCase(@"length(""ln (e)"")", "6")]
        [TestCase(@"length(""log (100)"")", "9")]
        [TestCase(@"pow(length(""ab""),2)", "4")]
        [TestCase(@"pow(length(""log(100)""),2)", "64")]
        [TestCase("pow(length(\"a,((\"),3)", "64")]
        [TestCase("length(\"a\\\"bc\")", "4")]
        [TestCase("length(@\"a\"\"bc\")", "4")]
        [TestCase("pow(length(\"a\\\"bc\"),2)", "16")]
        [TestCase(@"pow(length(""ab""),length(""cd""))", "4")]
        [TestCase(@"pow(length(""ab""),pow(length(""abc""),2))", "512")]
        [TestCase(@"POW(length(""ab""),2)", "4")]
        [TestCase(@"pow(length(""ab""),2)+log(100)+ln(e)", "7")]
        [TestCase("/*\uE000\uE003\uE003\uE003\uE002*/length(\"abc\")", "3")]
        [TestCase("/* \" */ SQRT(4)", "2")]
        [TestCase("// \"\nSQRT(4)", "2")]
        [TestCase("# \"\nSQRT(4)", "2")]
        // Interpolated string literal text should not be rewritten, but expressions inside it should
        [TestCase(@"length(`log(100)`)", "8")]
        [TestCase(@"length(@`log(100)`)", "8")]
        [TestCase(@"length(`x{pow(2,3)}`)", "2")]
        [TestCase(@"length(`x{pow(2,3)}log(100)`)", "10")]
        [TestCase(@"length(`a{pow(length(""ab""),2)}z`)", "3")]
        [TestCase(@"length(`x{length(""ln(e)"")}z`)", "3")]
        [TestCase("length(`a\\`b`)", "3")]
        [TestCase(@"length(@`a``b`)", "3")]
        [TestCase("length(`x\\{escaped\\}z`)", "11")]
        [TestCase(@"length(@`x{{escaped}}z`)", "11")]
        [TestCase(@"length(`x{/* } */ POW(2,3)}z`)", "3")]
        [TestCase("length(`x{// }\nPOW(2,3)}z`)", "3")]
        public void CalculatorTest(string expression, string result)
        {
            _settings.UseThousandsSeparator = false;
            _settings.DecimalSeparator = DecimalSeparator.Dot;

            ClassicAssert.AreEqual(GetCalculationResult(expression), result);
        }

        [Test]
        public void PreprocessExpression_PreservesQuotedStringLiterals()
        {
            ClassicAssert.AreEqual(@"length(""ln(e)"")", PreprocessExpression(@"length(""ln(e)"")", ".", ","));
            ClassicAssert.AreEqual(@"length(""log(100)"")", PreprocessExpression(@"length(""log(100)"")", ".", ","));
            ClassicAssert.AreEqual(@"length(""LN(E)"")", PreprocessExpression(@"length(""LN(E)"")", ".", ","));
            ClassicAssert.AreEqual(@"length(""1.000"")", PreprocessExpression(@"length(""1.000"")", ",", "."));
            ClassicAssert.AreEqual("length(\"a\\\"bc\")", PreprocessExpression("length(\"a\\\"bc\")", ".", ","));
            ClassicAssert.AreEqual("length(@\"a\"\"bc\")", PreprocessExpression("length(@\"a\"\"bc\")", ".", ","));
            ClassicAssert.AreEqual(@"length(`log(100)`)", PreprocessExpression(@"length(`log(100)`)", ".", ","));
            ClassicAssert.AreEqual(@"length(@`log(100)`)", PreprocessExpression(@"length(@`log(100)`)", ".", ","));
            ClassicAssert.AreEqual(@"length(`1.000`)", PreprocessExpression(@"length(`1.000`)", ",", "."));
        }

        [Test]
        public void PreprocessExpression_PlaceholderLikeInputDoesNotCollideWithMarkers()
        {
            const string exactMarkerExpression = "\uE000\uE003\uE003\uE003\uE002length(\"abc\")";
            ClassicAssert.AreEqual(exactMarkerExpression, PreprocessExpression(exactMarkerExpression, ".", ","));

            const string commentExpression = "/*\uE000\uE003\uE003\uE003\uE002*/length(\"abc\")";
            ClassicAssert.AreEqual(commentExpression, PreprocessExpression(commentExpression, ".", ","));

            const string adjacentExpression = "\uE000\uE003length(\"abc\")";
            ClassicAssert.AreEqual(adjacentExpression, PreprocessExpression(adjacentExpression, ".", ","));

            const string normalizedCommentExpression = "/*\uE000\u00A0\uE003\u00A0\uE003\u00A0\uE003\u00A0\uE002*/length(\"abc\")";
            ClassicAssert.AreEqual(normalizedCommentExpression, PreprocessExpression(normalizedCommentExpression, ",", "\u00A0"));

            const string normalizedCodeExpression = "\uE000\u00A0\uE003\u00A0\uE003\u00A0\uE003\u00A0\uE002length(\"abc\")";
            ClassicAssert.AreEqual(
                "\uE000\uE003\uE003\uE003\uE002length(\"abc\")",
                PreprocessExpression(normalizedCodeExpression, ",", "\u00A0"));
        }

        [Test]
        public void MaskStringLiterals_MarkerSizeDoesNotScaleWithProtectedText()
        {
            var input = "/*" + new string('\uE001', 2000) + "*/"
                + string.Concat(Enumerable.Repeat("/**/", 200))
                + "length(\"abc\")";
            var getPlaceholderMethod = typeof(Main).GetMethod("GetStringLiteralPlaceholder", BindingFlags.NonPublic | BindingFlags.Static);
            var maskMethod = typeof(Main).GetMethod("MaskStringLiterals", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(getPlaceholderMethod, Is.Not.Null,
                "Could not find method 'GetStringLiteralPlaceholder' on Flow.Launcher.Plugin.Calculator.Main");
            Assert.That(maskMethod, Is.Not.Null,
                "Could not find method 'MaskStringLiterals' on Flow.Launcher.Plugin.Calculator.Main");

            var placeholder = (string)getPlaceholderMethod!.Invoke(null, new object[] { input, "\u00A0" })!;
            var stringLiterals = new List<string>();
            var masked = (string)maskMethod!.Invoke(null, new object[] { input, stringLiterals, placeholder })!;

            ClassicAssert.AreEqual(202, stringLiterals.Count);
            ClassicAssert.Less(masked.Length, input.Length);
        }

        [Test]
        public void PreprocessExpression_RewritesFunctionsOutsideQuotedStringLiterals()
        {
            ClassicAssert.AreEqual(
                @"((length(""ab""))^(2))",
                PreprocessExpression(@"pow(length(""ab""),2)", ".", ","));
            ClassicAssert.AreEqual(
                "((length(\"a,((\"))^(3))",
                PreprocessExpression("pow(length(\"a,((\"),3)", ".", ","));
            ClassicAssert.AreEqual(
                @"(log10(100))",
                PreprocessExpression(@"log(100)", ".", ","));
            ClassicAssert.AreEqual(
                @"(log(e))",
                PreprocessExpression(@"ln(e)", ".", ","));
            ClassicAssert.AreEqual(
                @"length(`x{((2)^(3))}`)",
                PreprocessExpression(@"length(`x{pow(2,3)}`)", ".", ","));
            ClassicAssert.AreEqual(
                @"length(`a{((length(""ab""))^(2))}z`)",
                PreprocessExpression(@"length(`a{pow(length(""ab""),2)}z`)", ".", ","));
            ClassicAssert.AreEqual(
                "/* \" */ sqrt(4)",
                PreprocessExpression("/* \" */ SQRT(4)", ".", ","));
            ClassicAssert.AreEqual(
                "// \"\nsqrt(4)",
                PreprocessExpression("// \"\nSQRT(4)", ".", ","));
            ClassicAssert.AreEqual(
                @"length(`x{/* } */ ((2)^(3))}z`)",
                PreprocessExpression(@"length(`x{/* } */ POW(2,3)}z`)", ".", ","));
        }

        private static string PreprocessExpression(string expression, string decimalSeparator, string groupSeparator)
        {
            var method = typeof(Main).GetMethod("PreprocessExpression", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null,
                "Could not find method 'PreprocessExpression' on Flow.Launcher.Plugin.Calculator.Main");

            return (string)method!.Invoke(null, new object[] { expression, decimalSeparator, groupSeparator });
        }

        private string GetCalculationResult(string expression)
        {
            var results = _plugin.Query(new Plugin.Query()
            {
                Search = expression
            });
            return results.Count > 0 ? results[0].CopyText : string.Empty;
        }

        private void WaitForHistoryDebounce()
        {
            GetHistory().FlushPending();
        }

        private History GetHistory()
        {
            var historyProperty = typeof(Main).GetProperty("History", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(historyProperty, Is.Not.Null,
                "Could not find property 'History' on Flow.Launcher.Plugin.Calculator.Main");

            var history = historyProperty!.GetValue(_plugin) as History;
            Assert.That(history, Is.Not.Null,
                "Property 'History' on Flow.Launcher.Plugin.Calculator.Main' was not a calculator History instance");

            return history!;
        }

        private void SetHistory(History history)
        {
            var historyProperty = typeof(Main).GetProperty("History", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(historyProperty, Is.Not.Null,
                "Could not find property 'History' on Flow.Launcher.Plugin.Calculator.Main");

            historyProperty!.SetValue(_plugin, history);
        }
    }
}
