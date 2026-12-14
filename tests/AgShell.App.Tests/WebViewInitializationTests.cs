using System.IO;
using System.Runtime.InteropServices;

namespace AgShell.App.Tests
{
    public sealed class WebViewInitializationTests
    {
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task CloseDuringEitherAwaitOwnsOnlyItsBrowser(bool ensuring, bool fault)
        {
            Fixture old = new Fixture();
            Task loading = old.Start();
            if (ensuring)
            {
                old.Created.SetResult(7);
                await old.EnsureStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }

            old.Current = false;
            old.Initialization.Dispose();
            Fixture reopened = new Fixture();
            await reopened.Succeed();
            old.Complete(ensuring, fault);
            await loading.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, old.Disposals);
            Assert.Equal(ensuring ? 1 : 0, old.Ensures);
            Assert.Equal(0, old.Configurations);
            Assert.Equal(0, old.Errors);
            Assert.Equal(0, old.Subscriptions);
            Assert.Equal(1, reopened.Subscriptions);
            Assert.Equal(0, reopened.Disposals);
            reopened.Initialization.Dispose();
            Assert.Equal(0, reopened.Subscriptions);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ReplacementWithoutCloseReleasesStaleOwner(bool ensuring)
        {
            Fixture fixture = new Fixture();
            Task loading = fixture.Start();
            if (ensuring)
            {
                fixture.Created.SetResult(7);
                await fixture.EnsureStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }

            fixture.Current = false;
            fixture.Complete(ensuring, false);
            await loading.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, fixture.Disposals);
            Assert.Equal(0, fixture.Configurations);
            Assert.Equal(0, fixture.Errors);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CurrentFailureReleasesBrowserAndRetryCanSubscribeOnce(bool ensuring)
        {
            Fixture failed = new Fixture();
            Task loading = failed.Start();
            if (ensuring)
            {
                failed.Created.SetResult(7);
                await failed.EnsureStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }

            failed.Complete(ensuring, true);
            await loading.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, failed.Errors);
            Assert.Equal(1, failed.Disposals);
            Assert.Equal(0, failed.Subscriptions);
            Assert.Equal(0, failed.Configurations);
            Assert.Same(loading, failed.Start());
            failed.Initialization.Dispose();
            Assert.Equal(1, failed.Disposals);
            Fixture retry = new Fixture();
            await retry.Succeed();
            Assert.Equal(1, retry.Configurations);
            Assert.Equal(1, retry.Subscriptions);
            retry.Initialization.Dispose();
            Assert.Equal(0, retry.Subscriptions);
            Assert.Equal(1, retry.Disposals);
        }

        [Fact]
        public async Task RepeatedLoadsShareOneOperationAndOneSubscription()
        {
            Fixture fixture = new Fixture();
            Task first = fixture.Start();
            Assert.Same(first, fixture.Start());
            fixture.Created.SetResult(7);
            await fixture.EnsureStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Same(first, fixture.Start());
            fixture.Ensured.SetResult();
            await first.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Same(first, fixture.Start());
            Assert.Equal(1, fixture.Creates);
            Assert.Equal(1, fixture.Ensures);
            Assert.Equal(1, fixture.Configurations);
            Assert.Equal(1, fixture.Subscriptions);
            fixture.Initialization.Dispose();
            fixture.Initialization.Dispose();
            Assert.Equal(1, fixture.Disposals);
            Assert.Equal(0, fixture.Subscriptions);
        }

        [Fact]
        public async Task NavigationFailureUnsubscribesAndReleases()
        {
            Fixture fixture = new Fixture { ConfigureFailure = new COMException() };
            await fixture.Succeed();
            Assert.Equal(1, fixture.Errors);
            Assert.Equal(1, fixture.Disposals);
            Assert.Equal(0, fixture.Subscriptions);
        }

        [Fact]
        public async Task ProgrammingFailureIsNotHiddenAndStillReleases()
        {
            Fixture fixture = new Fixture { ConfigureFailure = new NullReferenceException() };
            await Assert.ThrowsAsync<NullReferenceException>(fixture.Succeed);
            Assert.Equal(0, fixture.Errors);
            Assert.Equal(1, fixture.Disposals);
            Assert.Equal(0, fixture.Subscriptions);
        }

        [Fact]
        public async Task DisposalBeforeLoadDoesNotStartBrowser()
        {
            Fixture fixture = new Fixture();
            fixture.Initialization.Dispose();
            await fixture.Start();
            Assert.Equal(0, fixture.Creates);
            Assert.Equal(1, fixture.Disposals);
        }

        [Fact]
        public async Task SynchronousCreateFailureIsLocal()
        {
            int errors = 0;
            int releases = 0;
            WebViewInitialization initialization = new WebViewInitialization(() => true, () => releases++);
            await initialization.StartAsync<int>(() => throw new IOException(), _ => Task.CompletedTask,
                () => Assert.Fail("Configured a failed browser"), () => errors++);
            Assert.Equal(1, errors);
            Assert.Equal(1, releases);
        }

        [Theory]
        [InlineData("invalid-operation")]
        [InlineData("argument")]
        [InlineData("com")]
        [InlineData("io")]
        [InlineData("access")]
        [InlineData("win32")]
        [InlineData("runtime")]
        [InlineData("cancelled")]
        public async Task ExpectedBrowserFailuresHaveALocalBoundary(string kind)
        {
            Exception failure = kind switch
            {
                "invalid-operation" => new InvalidOperationException(),
                "argument" => new ArgumentException(),
                "com" => new COMException(),
                "io" => new IOException(),
                "access" => new UnauthorizedAccessException(),
                "win32" => new System.ComponentModel.Win32Exception(),
                "cancelled" => new OperationCanceledException(),
                _ => new Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException(),
            };
            foreach (bool ensuring in new[] { false, true })
            {
                int errors = 0;
                int releases = 0;
                WebViewInitialization initialization = new WebViewInitialization(() => true, () => releases++);
                await initialization.StartAsync(
                    () => ensuring ? Task.FromResult(1) : Task.FromException<int>(failure),
                    _ => Task.FromException(failure), () => Assert.Fail("Configured a failed browser"), () => errors++);
                Assert.Equal(1, errors);
                Assert.Equal(1, releases);
            }
        }

        [Fact]
        public async Task ExpectedReleaseFailureStillReportsCurrentInitializationFailureOnce()
        {
            int releases = 0;
            int errors = 0;
            WebViewInitialization initialization = new WebViewInitialization(() => true, () =>
            {
                releases++;
                throw new COMException();
            });
            await initialization.StartAsync(() => Task.FromException<int>(new IOException()),
                _ => Task.CompletedTask, () => Assert.Fail("Configured a failed browser"), () => errors++);
            initialization.Dispose();
            Assert.Equal(1, releases);
            Assert.Equal(1, errors);
        }

        [Fact]
        public async Task ReleaseCannotReportFailureOnAReplacement()
        {
            bool current = true;
            int errors = 0;
            WebViewInitialization initialization = new WebViewInitialization(() => current, () => current = false);
            await initialization.StartAsync(() => Task.FromException<int>(new IOException()),
                _ => Task.CompletedTask, () => Assert.Fail("Configured a failed browser"), () => errors++);
            Assert.Equal(0, errors);
        }

        private sealed class Fixture
        {
            public bool Current = true;
            public int Creates;
            public int Ensures;
            public int Configurations;
            public int Subscriptions;
            public int Disposals;
            public int Errors;
            public Exception? ConfigureFailure;
            public TaskCompletionSource<int> Created { get; } = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource EnsureStarted { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Ensured { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public WebViewInitialization Initialization { get; }

            public Fixture()
            {
                Initialization = new WebViewInitialization(() => Current, () =>
                {
                    Disposals++;
                    Subscriptions = 0;
                });
            }

            public Task Start()
            {
                return Initialization.StartAsync(() =>
                {
                    Creates++;
                    return Created.Task;
                }, environment =>
                {
                    Assert.Equal(7, environment);
                    Ensures++;
                    EnsureStarted.SetResult();
                    return Ensured.Task;
                }, () =>
                {
                    Configurations++;
                    Subscriptions++;
                    if (ConfigureFailure is not null)
                    {
                        throw ConfigureFailure;
                    }
                }, () =>
                {
                    Assert.Equal(1, Disposals);
                    Errors++;
                });
            }

            public void Complete(bool ensuring, bool fault)
            {
                if (ensuring)
                {
                    if (fault) Ensured.SetException(new COMException());
                    else Ensured.SetResult();
                }
                else
                {
                    if (fault) Created.SetException(new IOException());
                    else Created.SetResult(7);
                }
            }

            public async Task Succeed()
            {
                Task loading = Start();
                Created.SetResult(7);
                await EnsureStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Ensured.SetResult();
                await loading.WaitAsync(TimeSpan.FromSeconds(3));
            }
        }
    }
}
