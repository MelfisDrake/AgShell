using System;

namespace CustomCaptionProbe
{
    internal readonly record struct PixelBounds(double Left, double Top, double Right, double Bottom)
    {
        public double Width => Right - Left;
        public double Height => Bottom - Top;
        public bool Valid => double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Right) && double.IsFinite(Bottom) && Width > 0 && Height > 0;
        internal PixelBounds Intersect(PixelBounds other) => new PixelBounds(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
        internal bool Contains(PixelBounds other) => Valid && other.Valid && other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;
    }

    internal readonly record struct ContentInsets(double Left, double Top, double Right, double Bottom);

    internal static class ContentGeometry
    {
        internal static ContentInsets Calculate(PixelBounds client, PixelBounds work, PixelBounds? simpleRegion, double dpi, bool maximized)
        {
            if (!client.Valid || !work.Valid || !double.IsFinite(dpi) || dpi <= 0 || (simpleRegion.HasValue && !simpleRegion.Value.Valid)) throw new ArgumentException("Invalid content geometry");
            if (!maximized) return new ContentInsets();
            PixelBounds clip = client.Intersect(work);
            if (simpleRegion.HasValue) clip = clip.Intersect(simpleRegion.Value);
            if (!clip.Valid) throw new ArgumentException("Empty usable client");
            double scale = 96 / dpi;
            return new ContentInsets((clip.Left - client.Left) * scale, (clip.Top - client.Top) * scale,
                (client.Right - clip.Right) * scale, (client.Bottom - clip.Bottom) * scale);
        }
    }
}
