namespace AgShell.App
{
    internal readonly record struct CaptionBounds(double Left, double Top, double Right, double Bottom)
    {
        internal bool Valid => double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Right) && double.IsFinite(Bottom) && Right > Left && Bottom > Top;
        internal CaptionBounds Intersect(CaptionBounds other) => !Valid || !other.Valid ? default :
            new CaptionBounds(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
        internal CaptionBounds ExcludeResize(double left, double top, double right, double bottom, double scaleX, double scaleY) =>
            new CaptionBounds(Left + left * scaleX, Top + top * scaleY, Right - right * scaleX, Bottom - bottom * scaleY);
        internal bool Contains(double x, double y) => Valid && x >= Left && x < Right && y >= Top && y < Bottom;
    }

    internal sealed class CaptionInputPolicy
    {
        internal CaptionBounds Bounds { get; private set; }
        internal bool OwnsPress { get; private set; }

        internal bool SetBounds(CaptionBounds bounds)
        {
            if (Bounds == bounds) return false;
            Bounds = bounds;
            Cancel();
            return true;
        }

        internal bool Press(double x, double y, bool active)
        {
            if (OwnsPress || !active || !Bounds.Contains(x, y)) return false;
            OwnsPress = true;
            return true;
        }

        internal bool Release(double x, double y, bool active, bool captured)
        {
            bool invoke = OwnsPress && active && captured && Bounds.Contains(x, y);
            Cancel();
            return invoke;
        }

        internal void Cancel() => OwnsPress = false;
    }

    internal enum CaptionAction { Minimize, MaximizeRestore, Close }

    internal sealed class CaptionActions(Func<CaptionAction, bool> available, Func<bool> ncPress, Action minimize, Action zoom, Action userClose)
    {
        private bool invoking;

        internal bool Invoke(CaptionAction action)
        {
            if (invoking || !available(action) || ncPress()) return false;
            invoking = true;
            try
            {
                switch (action)
                {
                    case CaptionAction.Minimize: minimize(); break;
                    case CaptionAction.MaximizeRestore: zoom(); break;
                    case CaptionAction.Close: userClose(); break;
                    default: return false;
                }
                return true;
            }
            finally { invoking = false; }
        }
    }
}
