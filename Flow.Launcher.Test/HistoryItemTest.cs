#pragma warning disable CS0618
using System;
using NUnit.Framework;
using Flow.Launcher.Storage;

namespace Flow.Launcher.Test
{
    [TestFixture]
    public class HistoryItemTest
    {
        [TestCase(30, "about 30 days ago")]
        [TestCase(45, "about 2 months ago")]
        [TestCase(60, "about 2 months ago")]
        [TestCase(90, "about 3 months ago")]
        public void GetTimeAgo_UsesThirtyDayMonthRounding(int daysAgo, string expected)
        {
            var item = new HistoryItem
            {
                Query = "test",
                ExecutedDateTime = DateTime.Now.AddDays(-daysAgo),
            };

            Assert.That(item.GetTimeAgo(), Is.EqualTo(expected));
        }
    }
}
