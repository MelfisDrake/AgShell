namespace AgShell.Core
{
    public sealed class WindowBackdropRendering
    {
        private bool requestedRendering;

        public static uint NativeTopPixel(byte red, byte green, byte blue, double opacity)
        {
            double effective = Math.Clamp(double.IsFinite(opacity) ? opacity : 1, 0, 1);
            uint alpha = (uint)Math.Round(effective * 255, MidpointRounding.AwayFromZero);
            uint r = (red * alpha + 127) / 255;
            uint g = (green * alpha + 127) / 255;
            uint b = (blue * alpha + 127) / 255;
            return (alpha << 24) | (r << 16) | (g << 8) | b;
        }

        public static int? CaptionPaintingPolicy(bool blur, bool nativeTop, bool translucent)
        {
            if (nativeTop) return translucent ? 0 : null;
            return blur ? 1 : null;
        }

        public bool Update(bool blur, bool nativeTop, Func<bool> resetSurface, Func<int, bool> applyPolicy)
        {
            if (!resetSurface()) return false;
            if (!blur && !nativeTop && !requestedRendering) return true;
            if (!applyPolicy(0)) return false;
            if ((blur || nativeTop) && !applyPolicy(2)) return false;
            requestedRendering = blur || nativeTop;
            return true;
        }
    }
}
