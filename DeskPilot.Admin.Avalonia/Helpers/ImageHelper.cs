using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.Helpers
{
    /// <summary>
    /// Attached property hỗ trợ nạp hình ảnh bất đồng bộ từ URL (ImageKit/CDN) cho Avalonia Image control.
    /// Có sẵn bộ nhớ đệm (In-Memory Cache) để tải cực nhanh và không tải lại lần 2.
    /// </summary>
    public static class ImageHelper
    {
        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(20) };
        private static readonly ConcurrentDictionary<string, Bitmap> _cache = new();

        public static readonly AttachedProperty<string?> SourceUrlProperty =
            AvaloniaProperty.RegisterAttached<Image, string?>("SourceUrl", typeof(ImageHelper));

        public static string? GetSourceUrl(Image element) => element.GetValue(SourceUrlProperty);
        public static void SetSourceUrl(Image element, string? value) => element.SetValue(SourceUrlProperty, value);

        static ImageHelper()
        {
            SourceUrlProperty.Changed.AddClassHandler<Image>((image, args) =>
            {
                var url = args.NewValue as string;
                if (string.IsNullOrWhiteSpace(url))
                {
                    image.Source = null;
                    return;
                }

                if (_cache.TryGetValue(url, out var cachedBitmap))
                {
                    image.Source = cachedBitmap;
                    return;
                }

                image.Source = null;

                _ = Task.Run(async () =>
                {
                    try
                    {
                        var bytes = await _httpClient.GetByteArrayAsync(url);
                        using var ms = new MemoryStream(bytes);
                        var bitmap = new Bitmap(ms);
                        _cache[url] = bitmap;

                        Dispatcher.UIThread.Post(() =>
                        {
                            if (GetSourceUrl(image) == url)
                            {
                                image.Source = bitmap;
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ImageHelper] Lỗi nạp ảnh từ {url}: {ex.Message}");
                    }
                });
            });
        }
    }
}
