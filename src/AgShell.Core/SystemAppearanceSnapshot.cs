namespace AgShell.Core
{
    public sealed record SystemPalette(string Window, string WindowText, string Highlight, string HighlightText, string GrayText);

    public sealed record SystemAppearanceSnapshot(bool Dark, bool Transparency, SystemPalette? Palette)
    {
        public bool HighContrast => Palette is not null;

        public TerminalTheme ProjectTheme(TerminalTheme theme) => Palette is SystemPalette colors ? theme with
        {
            Background = colors.Window,
            Foreground = colors.WindowText,
            Cursor = colors.WindowText,
            CursorText = colors.Window,
            SelectionBackground = colors.Highlight,
            SelectionForeground = colors.HighlightText,
        } : theme;
    }
}
