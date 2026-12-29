using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Flow.Launcher.Test
{
    [TestFixture]
    public class ClipboardTests
    {
        private const int ClipboardCannotOpen = unchecked((int)0x800401D0);

        [TestCase(0, true, 1)]
        [TestCase(2, true, 3)]
        [TestCase(5, true, 6)]
        [TestCase(6, false, 6)]
        public async Task Copy_WhenClipboardIsBusy_RetriesWithoutThrowingAsync(
            int busyAttempts, bool expectedSuccess, int expectedAttempts)
        {
            var attempts = 0;

            var copied = await PublicAPIInstance.TryCopyToClipboardAsync(() =>
            {
                if (++attempts <= busyAttempts)
                    throw new COMException("OpenClipboard failed", ClipboardCannotOpen);
            }, () => false, retryDelay: 0);

            Assert.That(copied, Is.EqualTo(expectedSuccess));
            Assert.That(attempts, Is.EqualTo(expectedAttempts));
        }

        [TestCase(1)]
        [TestCase(6)]
        public async Task Copy_WhenFlushFailsAfterPublishing_DoesNotWriteAgainAsync(int publishedOnAttempt)
        {
            var attempts = 0;
            var copied = await PublicAPIInstance.TryCopyToClipboardAsync(() =>
            {
                attempts++;
                throw new COMException("Flush failed", ClipboardCannotOpen);
            }, () => attempts == publishedOnAttempt, retryDelay: 0);

            Assert.That(copied, Is.True);
            Assert.That(attempts, Is.EqualTo(publishedOnAttempt));
        }

        [Test]
        public async Task Copy_WhenClipboardCannotBeRead_RetriesUntilWriteSucceedsAsync()
        {
            var attempts = 0;
            var copied = await PublicAPIInstance.TryCopyToClipboardAsync(() =>
            {
                if (++attempts == 1)
                    throw new COMException("Write failed", ClipboardCannotOpen);
            }, () => throw new COMException("Read failed", ClipboardCannotOpen), retryDelay: 0);

            Assert.That(copied, Is.True);
            Assert.That(attempts, Is.EqualTo(2));
        }
    }
}
