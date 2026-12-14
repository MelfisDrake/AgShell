using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace AgShell.App
{
    internal sealed class WebViewInitialization(Func<bool> current, Action release) : IDisposable
    {
        private Task? loading;
        private bool disposed;

        public Task StartAsync<T>(Func<Task<T>> create, Func<T, Task> ensure, Action configure, Action failed)
        {
            return loading ??= LoadAsync(create, ensure, configure, failed);
        }

        private bool IsCurrent => !disposed && current();

        private async Task LoadAsync<T>(Func<Task<T>> create, Func<T, Task> ensure, Action configure, Action failed)
        {
            try
            {
                if (!IsCurrent)
                {
                    Dispose();
                    return;
                }

                T environment = await create();
                if (!IsCurrent)
                {
                    Dispose();
                    return;
                }

                await ensure(environment);
                if (!IsCurrent)
                {
                    Dispose();
                    return;
                }

                configure();
            }
            catch (Exception exception) when (ExpectedFailure(exception))
            {
                bool showFailure = IsCurrent;
                Dispose();
                if (showFailure && current())
                {
                    failed();
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static bool ExpectedFailure(Exception exception)
        {
            return exception is InvalidOperationException or ArgumentException or COMException or IOException
                or UnauthorizedAccessException or System.ComponentModel.Win32Exception or WebView2RuntimeNotFoundException
                or OperationCanceledException;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            try
            {
                release();
            }
            catch (Exception exception) when (ExpectedFailure(exception))
            {
            }
        }
    }
}
