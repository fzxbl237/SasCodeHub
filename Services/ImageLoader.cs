using Avalonia.Media.Imaging;
using SkiaSharp;

namespace SasCodeHub.Services;

/// <summary>Small UI helpers shared by the view models.</summary>
public static class ImageLoader
{
    public static Bitmap? TryDecode(byte[]? data, int? maxDecodeWidth = null)
    {
        if (data is null || data.Length == 0)
        {
            return null;
        }
        try
        {
            if (maxDecodeWidth is > 0)
            {
                using var probeStream = new MemoryStream(data, writable: false);
                using var codec = SKCodec.Create(probeStream);
                if (codec is not null && codec.Info.Width > maxDecodeWidth.Value)
                {
                    using var decodeStream = new MemoryStream(data, writable: false);
                    return Bitmap.DecodeToWidth(decodeStream, maxDecodeWidth.Value, BitmapInterpolationMode.MediumQuality);
                }
            }

            using var stream = new MemoryStream(data, writable: false);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    public static string RelativeTime(DateTime value, DateTime? now = null)
    {
        var current = now ?? DateTime.Now;
        var span = current - value;
        if (span.TotalSeconds < 0)
        {
            return value.ToString("yyyy-MM-dd");
        }
        if (span.TotalMinutes < 1)
        {
            return "刚刚";
        }
        if (span.TotalHours < 1)
        {
            return $"{(int)span.TotalMinutes} 分钟前";
        }
        if (span.TotalDays < 1)
        {
            return $"{(int)span.TotalHours} 小时前";
        }
        if (span.TotalDays < 7)
        {
            return $"{(int)span.TotalDays} 天前";
        }
        return value.ToString("yyyy-MM-dd");
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / 1024.0 / 1024.0:0.00} MB";
    }
}
