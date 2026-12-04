namespace AgShell.Core
{
    public readonly record struct WindowChromeAppearance(double Opacity, bool Blur)
    {
        public static WindowChromeAppearance Resolve(double savedOpacity, bool savedBlur, bool supported,
            bool transparency, bool fullscreen, bool highContrast, bool settingsPage = false)
        {
            double opacity = supported && transparency && !fullscreen && !highContrast && !settingsPage
                ? Math.Clamp(double.IsFinite(savedOpacity) ? savedOpacity : 1, 0, 1) : 1;
            return new WindowChromeAppearance(opacity, opacity < 1 && savedBlur);
        }
    }
}
