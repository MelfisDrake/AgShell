namespace AgShell.Core
{
    public static class LiveLaunchCleanup
    {
        public static bool Run(bool restoreModeKnown, Action consumeReset, Action reap)
        {
            if (!restoreModeKnown)
            {
                return false;
            }

            consumeReset();
            reap();
            return true;
        }
    }
}
