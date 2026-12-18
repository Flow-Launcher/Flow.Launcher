using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BitFaster.Caching.Lfu;

namespace Flow.Launcher.Infrastructure.Image
{
    public class ImageCache
    {
        private const int MaxIcons = 150;
        private const int MaxPreviews = 8;

        private readonly record struct BitmapGeometry(int PixelWidth, int PixelHeight, double DpiX, double DpiY);

        private readonly ConcurrentLfu<(string, bool), ImageSource> _icons = new(MaxIcons);
        // Oldest first. A short list keeps exact recency without a second path index.
        private readonly List<KeyValuePair<(string, bool), ImageSource>> _previews = new(MaxPreviews);
        private readonly Lock _previewLock = new();

        // The hash index must neither retain evicted bitmaps nor keep their paths alive.
        private readonly ConcurrentLfu<(string Hash, bool FullImage, BitmapGeometry Geometry), WeakReference<ImageSource>>
            _imagesByHash = new(MaxIcons + MaxPreviews);
        private readonly Lock _deduplicationLock = new();

        public void Initialize(IEnumerable<(string, bool)> usage)
        {
            foreach (var key in usage.Where(key => !key.Item2).Take(MaxIcons))
            {
                _icons.AddOrUpdate(key, null);
            }
        }

        internal List<(string, bool)> GetIconKeys()
        {
            return [.. _icons.Select(entry => entry.Key).Take(MaxIcons)];
        }

        internal ImageSource Deduplicate(string hash, bool isFullImage, ImageSource image, Action onMiss = null)
        {
            // The pixel hash alone doesn't capture the bitmap's shape or its display size in WPF.
            var geometry = image is BitmapSource bitmap
                ? new BitmapGeometry(bitmap.PixelWidth, bitmap.PixelHeight, bitmap.DpiX, bitmap.DpiY)
                : default;
            var key = (hash, isFullImage, geometry);

            // Concurrent loads must agree on one image even when a weak target has expired.
            lock (_deduplicationLock)
            {
                if (_imagesByHash.TryGet(key, out var reference) && reference.TryGetTarget(out var existing))
                {
                    return existing;
                }

                onMiss?.Invoke();
                _imagesByHash.AddOrUpdate(key, new WeakReference<ImageSource>(image));
                return image;
            }
        }

        public ImageSource this[string path, bool isFullImage = false]
        {
            get
            {
                TryGetValue(path, isFullImage, out var image);
                return image;
            }
            set
            {
                if (!isFullImage)
                {
                    _icons.AddOrUpdate((path, false), value);
                    return;
                }

                lock (_previewLock)
                {
                    var index = FindPreview(path);
                    if (index >= 0)
                        _previews.RemoveAt(index);
                    else if (_previews.Count == MaxPreviews)
                        _previews.RemoveAt(0);

                    _previews.Add(new((path, true), value));
                }
            }
        }

        // Caller holds _previewLock.
        private int FindPreview(string path)
        {
            for (var i = _previews.Count - 1; i >= 0; i--)
            {
                if (_previews[i].Key.Item1 == path)
                    return i;
            }
            return -1;
        }

        public async ValueTask<ImageSource> GetOrAddAsync(string key,
            Func<(string, bool), Task<ImageSource>> valueFactory,
            bool isFullImage = false)
        {
            if (!isFullImage)
                return await _icons.GetOrAddAsync((key, false), valueFactory);

            if (TryGetValue(key, true, out var cached))
                return cached;

            var image = await valueFactory((key, true));
            lock (_previewLock)
            {
                // A concurrent load may have completed while the factory ran.
                if (TryGetValue(key, true, out cached))
                    return cached;

                this[key, true] = image;
                return image;
            }
        }

        public bool ContainsKey(string key, bool isFullImage)
        {
            if (!isFullImage)
                return _icons.TryGet((key, false), out _);

            lock (_previewLock)
                return FindPreview(key) >= 0;
        }

        public bool TryGetValue(string key, bool isFullImage, out ImageSource image)
        {
            if (!isFullImage)
                return _icons.TryGet((key, false), out image) && image != null;

            lock (_previewLock)
            {
                var index = FindPreview(key);
                if (index < 0)
                {
                    image = null;
                    return false;
                }

                var entry = _previews[index];
                if (index != _previews.Count - 1)
                {
                    _previews.RemoveAt(index);
                    _previews.Add(entry);
                }
                image = entry.Value;
                return image != null;
            }
        }

        public int CacheSize()
        {
            lock (_previewLock)
                return _icons.Count + _previews.Count;
        }

        /// <summary>
        /// return the number of unique images in the cache (by reference not by checking images content)
        /// </summary>
        public int UniqueImagesInCache()
        {
            return EnumerateEntries().Select(x => x.Value)
                .Distinct()
                .Count();
        }

        public IEnumerable<KeyValuePair<(string, bool), ImageSource>> EnumerateEntries()
        {
            lock (_previewLock)
                return _icons.Concat(_previews.ToArray());
        }
    }
}
