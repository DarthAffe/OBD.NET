using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Connections;

namespace OBD.NET.Tests.Connections;

[TestClass]
public class ObdConnectionTests
{
    #region Constants

    private const int Timeout = 10_000;

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Opens_without_blocking_the_caller()
    {
        using ManualResetEventSlim isReachable = new();
        using TestStream stream = new();
        TestConnection connection = new(() =>
        {
            isReachable.Wait();
            return stream;
        });

        Task<Stream> opening = connection.OpenAsync(CancellationToken.None).AsTask();
        Assert.IsFalse(opening.IsCompleted);

        isReachable.Set();
        Assert.AreSame(stream, await opening);
        Assert.IsFalse(stream.Disposed.IsCompleted);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Passes_errors_to_the_caller()
    {
        TestConnection connection = new(() => throw new IOException("No such port"));

        IOException exception = await Assert.ThrowsExactlyAsync<IOException>(() => connection.OpenAsync(CancellationToken.None).AsTask());
        Assert.AreEqual("No such port", exception.Message);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_open_when_already_cancelled()
    {
        bool wasOpened = false;
        TestConnection connection = new(() =>
        {
            wasOpened = true;
            return new TestStream();
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => connection.OpenAsync(new CancellationToken(true)).AsTask());
        Assert.IsFalse(wasOpened);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closes_a_connection_that_is_established_after_cancelling()
    {
        using CancellationTokenSource cancellation = new();
        using ManualResetEventSlim isOpening = new();
        using ManualResetEventSlim isReachable = new();
        using TestStream stream = new();
        TestConnection connection = new(() =>
        {
            isOpening.Set();
            isReachable.Wait();
            return stream;
        });

        Task<Stream> opening = connection.OpenAsync(cancellation.Token).AsTask();
        isOpening.Wait();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => opening);
        Assert.IsFalse(stream.Disposed.IsCompleted);

        isReachable.Set();
        await stream.Disposed;
    }

    #endregion

    #region Classes

    private sealed class TestConnection(Func<Stream> open) : ObdConnection
    {
        public override string Name => "Test";

        protected internal override Stream Open() => open();
    }

    private sealed class TestStream : MemoryStream
    {
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Disposed => _disposed.Task;

        protected override void Dispose(bool disposing)
        {
            _disposed.TrySetResult();
            base.Dispose(disposing);
        }
    }

    #endregion
}