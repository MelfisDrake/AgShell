namespace AgShell.App
{
    internal static class UserWindowClose
    {
        internal static bool Allow(bool answered, bool shuttingDown, bool terminating, int sessions, Action cancel, Action<int> ask)
        {
            if (!answered && !shuttingDown && !terminating && sessions > 0)
            {
                cancel();
                ask(sessions);
                return false;
            }
            return true;
        }
    }
}
