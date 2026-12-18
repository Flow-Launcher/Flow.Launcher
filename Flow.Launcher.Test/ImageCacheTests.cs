using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Infrastructure.Image;
using NUnit.Framework;

namespace Flow.Launcher.Test
{
    [TestFixture]
    public class ImageCacheTests
    {
        [Test]
        public void PreviewScan_KeepsLastEightPreviewsAndAllSmallIcons()
        {
            var cache = new ImageCache();
            var icon = new DrawingImage();
            var preview = new DrawingImage();

            for (var i = 0; i < 150; i++)
                cache[i.ToString(), false] = icon;

            for (var i = 0; i < 40; i++)
                cache[i.ToString(), true] = preview;

            Assert.That(cache.CacheSize(), Is.EqualTo(158));
            Assert.That(cache.UniqueImagesInCache(), Is.EqualTo(2));
            Assert.That(cache.GetIconKeys(), Is.EquivalentTo(Enumerable.Range(0, 150).Select(i => (i.ToString(), false))));
            Assert.That(cache.EnumerateEntries().Where(x => x.Key.Item2).Select(x => x.Key.Item1),
                Is.EquivalentTo(Enumerable.Range(32, 8).Select(i => i.ToString())));
            for (var i = 0; i < 150; i++)
                Assert.That(cache[i.ToString(), false], Is.SameAs(icon));
        }

        [Test]
        public async Task GetOrAddAsync_EvictsLeastRecentlyUsedPreviewAfterRead()
        {
            var cache = new ImageCache();
            var preview = new DrawingImage();
            for (var i = 0; i < 8; i++)
                cache[i.ToString(), true] = preview;

            Assert.That(cache.TryGetValue("0", true, out var image), Is.True);
            Assert.That(image, Is.SameAs(preview));
            var next = new DrawingImage();
            await cache.GetOrAddAsync("8", _ => Task.FromResult<ImageSource>(next), isFullImage: true);

            Assert.That(cache.ContainsKey("1", true), Is.False);
            Assert.That(cache["0", true], Is.SameAs(preview));
            Assert.That(cache["8", true], Is.SameAs(next));
        }

        [Test]
        public void Initialize_IgnoresLegacyPreviewEntries()
        {
            var cache = new ImageCache();
            cache.Initialize([("icon", false), ("preview", true)]);

            Assert.That(cache.ContainsKey("icon", false), Is.True);
            Assert.That(cache.ContainsKey("preview", true), Is.False);
            Assert.That(cache.GetIconKeys(), Is.EqualTo(new[] { ("icon", false) }));
        }

        [Test]
        public void Deduplicate_ConcurrentLoadsReturnTheSamePreview()
        {
            var cache = new ImageCache();
            var first = new DrawingImage();
            var second = new DrawingImage();
            first.Freeze();
            second.Freeze();

            var timeout = TimeSpan.FromSeconds(5);
            ImageSource secondResult = null;
            Exception failure = null;
            var worker = new Thread(() =>
            {
                try
                {
                    secondResult = cache.Deduplicate("pixels", true, second);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            }) { IsBackground = true };

            var blocked = false;
            var firstResult = cache.Deduplicate("pixels", true, first, onMiss: () =>
            {
                // Keep the first miss open until the second lookup blocks or completes.
                worker.Start();
                SpinWait.SpinUntil(() => !worker.IsAlive || worker.ThreadState.HasFlag(ThreadState.WaitSleepJoin), timeout);
                blocked = worker.ThreadState.HasFlag(ThreadState.WaitSleepJoin);
            });

            Assert.That(worker.Join(timeout), Is.True);
            Assert.That(failure, Is.Null);
            Assert.That(blocked, Is.True, "The second lookup must wait for the first image to be published.");
            Assert.That(firstResult, Is.SameAs(first));
            Assert.That(secondResult, Is.SameAs(first));
        }

        [TestCase(3, 2, 96, 96)]
        [TestCase(2, 3, 144, 96)]
        [TestCase(2, 3, 96, 144)]
        public void Deduplicate_ReusesMatchingPixelsOnlyWhenGeometryMatches(int width, int height, double dpiX, double dpiY)
        {
            var cache = new ImageCache();
            var generator = new ImageHashGenerator();
            var pixels = new byte[2 * 3 * 4];

            ImageSource Load(int w, int h, double xDpi, double yDpi)
            {
                var bitmap = BitmapSource.Create(w, h, xDpi, yDpi, PixelFormats.Pbgra32, null, pixels, w * 4);
                bitmap.Freeze();
                var hash = generator.GetHashFromImage(bitmap);
                Assert.That(hash, Is.Not.Null);
                return cache.Deduplicate(hash, true, bitmap);
            }

            var original = Load(2, 3, 96, 96);
            var other = Load(width, height, dpiX, dpiY);

            Assert.That(other, Is.Not.SameAs(original));
            Assert.That(Load(2, 3, 96, 96), Is.SameAs(original));
            Assert.That(Load(width, height, dpiX, dpiY), Is.SameAs(other));
        }

        [Test]
        public void Deduplicate_DoesNotKeepEvictedImagesAlive()
        {
            var cache = new ImageCache();
            var first = CacheFirstPreview(cache);
            for (var i = 1; i <= 8; i++)
                cache[i.ToString(), true] = new DrawingImage();

            GC.Collect();

            Assert.That(first.IsAlive, Is.False);
            GC.KeepAlive(cache);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference CacheFirstPreview(ImageCache cache)
        {
            var image = cache.Deduplicate("pixels", true, new DrawingImage());
            cache["0", true] = image;
            return new WeakReference(image);
        }

        [Test]
        public void Deduplicate_ReusesOnlyImagesOfTheSameKind()
        {
            var cache = new ImageCache();
            var icon = new DrawingImage();
            var preview = new DrawingImage();
            cache.Deduplicate("same-pixels", false, icon);

            Assert.That(cache.Deduplicate("same-pixels", true, preview), Is.SameAs(preview));
            Assert.That(cache.Deduplicate("same-pixels", false, new DrawingImage()), Is.SameAs(icon));
            Assert.That(cache.Deduplicate("same-pixels", true, new DrawingImage()), Is.SameAs(preview));
        }
    }
}
