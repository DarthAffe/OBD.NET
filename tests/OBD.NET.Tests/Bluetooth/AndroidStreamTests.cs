using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// Tests the stream for Android with a simulated socket. The calls to Android itself only work on such a device.
/// </summary>
[TestClass]
public class AndroidStreamTests
{
    #region Constants

    private const int Timeout = 10_000;

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Passes_data_in_both_directions()
    {
        using MemoryStream input = new("123"u8.ToArray());
        using MemoryStream output = new();
        await using AndroidStream stream = new(input, output, () => { });

        stream.Write("a"u8);
        stream.Write([(byte)'x', (byte)'b', (byte)'x'], 1, 1);
        await stream.WriteAsync("c"u8.ToArray());
        Assert.AreEqual("abc", Encoding.ASCII.GetString(output.ToArray()));

        byte[] buffer = new byte[3];
        Assert.AreEqual(1, stream.Read(buffer.AsSpan(0, 1)));
        Assert.AreEqual(1, stream.Read(buffer, 1, 1));
        Assert.AreEqual(1, await stream.ReadAsync(buffer.AsMemory(2, 1)));
        Assert.AreEqual("123", Encoding.ASCII.GetString(buffer));
        Assert.AreEqual(0, stream.Read(buffer));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_flush_the_socket()
    {
        using StuckSocket socket = new();
        await using AndroidStream stream = new(socket, socket, socket.End);

        stream.Flush();
        await stream.FlushAsync();
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task Closing_ends_a_waiting_call(bool isWriting, bool isAsync)
    {
        using StuckSocket socket = new();
        AndroidStream stream = new(socket, socket, socket.End);

        // The asynchronous calls must not block the caller.
        Task call = isWriting ? stream.WriteAsync(new byte[1]).AsTask() : stream.ReadAsync(new byte[1]).AsTask();
        socket.IsWaiting.Wait();
        Assert.IsFalse(call.IsCompleted);

        if (isAsync)
            await stream.DisposeAsync();
        else
            stream.Dispose();

        await Assert.ThrowsAsync<IOException>(() => call);
        Assert.IsFalse(socket.IsDisposed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_start_a_cancelled_call()
    {
        using MemoryStream socket = new();
        await using AndroidStream stream = new(socket, socket, () => { });
        CancellationToken cancelled = new(true);

        await Assert.ThrowsAsync<OperationCanceledException>(() => stream.WriteAsync(new byte[1], cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => stream.ReadAsync(new byte[1], cancelled).AsTask());
        Assert.AreEqual(0, socket.Length);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_until_the_socket_is_closed_if_it_is_already_closing()
    {
        int closeCount = 0;
        using ManualResetEventSlim isClosing = new();
        using ManualResetEventSlim canClose = new();
        AndroidStream stream = new(Stream.Null, Stream.Null, () =>
        {
            closeCount++;
            isClosing.Set();
            canClose.Wait();
        });

        // Does not block the caller.
        Task first = stream.DisposeAsync().AsTask();
        isClosing.Wait();
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Write("1"u8));

        Task second = Task.Factory.StartNew(stream.Dispose, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await Task.Delay(100);
        Assert.IsFalse(second.IsCompleted);

        canClose.Set();
        await Task.WhenAll(first, second);
        Assert.AreEqual(1, closeCount);
    }

    [TestMethod]
    public void Ignores_errors_when_closing()
    {
        AndroidStream stream = new(Stream.Null, Stream.Null, () => throw new IOException("Lost"));
        stream.Dispose();

        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanWrite);
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Read(new byte[1]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Write("1"u8));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Gives_up_if_connecting_takes_too_long()
    {
        using StuckSocket socket = new();
        AndroidStream stream = new(socket, socket, () =>
        {
            socket.End();
            throw new IOException("Closing fails, too");
        });

        // Android has no limit of its own that can be set, so closing has to end the attempt.
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => BluetoothSocket.Run(stream, TimeSpan.FromMilliseconds(50), () =>
        {
            socket.WaitForEnd();
            return stream;
        }));

        Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
        Assert.IsFalse(stream.CanRead);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_the_client()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        SocketConnection connection = new(adapter);

        // Twice, because the adapter has to be reachable again.
        for (int i = 0; i < 2; i++)
        {
            using ObdClient client = await ObdClient.ConnectAsync(connection);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(50, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);
        }
    }

    #endregion

    #region Data

    private sealed class SocketConnection(SimulatedAdapter adapter) : ObdConnection
    {
        public override string Name => "Android";

        protected internal override Stream Open()
        {
            Stream socket = adapter.Open();
            return new AndroidStream(socket, socket, socket.Dispose);
        }
    }

    /// <summary>
    /// Every call waits until the socket is closed, like Android does if the other side doesn't answer.
    /// </summary>
    private sealed class StuckSocket : Stream
    {
        private readonly ManualResetEventSlim _isClosed = new();

        public ManualResetEventSlim IsWaiting { get; } = new();
        public bool IsDisposed { get; private set; }

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public void End() => _isClosed.Set();

        public void WaitForEnd()
        {
            IsWaiting.Set();
            _isClosed.Wait();
            throw new IOException("The socket was closed.");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            WaitForEnd();
            return 0;
        }

        public override void Write(byte[] buffer, int offset, int count) => WaitForEnd();
        public override void Flush() => WaitForEnd();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    #endregion
}