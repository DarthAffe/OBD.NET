using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Serial;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Serial;

/// <summary>
/// Tests the stream with a simulated port, because a real one needs hardware.
/// </summary>
[TestClass]
public class SerialPortStreamTests
{
    #region Constants

    private const int Timeout = 10_000;

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Passes_data_in_both_directions()
    {
        using MemoryStream port = new();
        await using SerialPortStream stream = new(port, () => { });

        stream.Write("1"u8);
        stream.Write([(byte)'x', (byte)'2'], 1, 1);
        await stream.WriteAsync("3"u8.ToArray());
        Assert.AreEqual("123", Encoding.ASCII.GetString(port.ToArray()));

        port.Position = 0;
        byte[] buffer = new byte[3];
        Assert.AreEqual(1, stream.Read(buffer.AsSpan(0, 1)));
        Assert.AreEqual(1, stream.Read(buffer, 1, 1));
        Assert.AreEqual(1, await stream.ReadAsync(buffer.AsMemory(2, 1)));
        Assert.AreEqual("123", Encoding.ASCII.GetString(buffer));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_wait_for_a_stuck_adapter_when_flushing()
    {
        using StuckPort port = new();
        await using SerialPortStream stream = new(port, port.DiscardOutput);

        stream.Flush();
        await stream.FlushAsync();
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Closes_and_ends_a_hanging_write(bool isAsync)
    {
        using StuckPort port = new();
        SerialPortStream stream = new(port, port.DiscardOutput);
        Task write = Task.Factory.StartNew(() => stream.Write("ATI\r"u8), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        port.IsWriting.Wait();

        if (isAsync)
            await stream.DisposeAsync();
        else
            stream.Dispose();

        await Assert.ThrowsAsync<IOException>(() => write);
        Assert.AreEqual(1, port.CloseCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Closes_the_port_after_the_adapter_was_unplugged()
    {
        using StuckPort port = new();
        port.DiscardOutput();
        SerialPortStream stream = new(port, () => throw new UnauthorizedAccessException("Unplugged"));

        stream.Dispose();
        Assert.AreEqual(1, port.CloseCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_until_the_port_is_free_if_it_is_already_closing()
    {
        using ManualResetEventSlim isClosing = new();
        using ManualResetEventSlim canClose = new();
        using StuckPort port = new();
        SerialPortStream stream = new(port, () =>
        {
            isClosing.Set();
            canClose.Wait();
            port.DiscardOutput();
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
        Assert.AreEqual(1, port.CloseCount);
    }

    [TestMethod]
    public void Can_not_be_used_after_closing()
    {
        using MemoryStream port = new();
        SerialPortStream stream = new(port, () => { });
        stream.Dispose();
        stream.Dispose();

        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanWrite);
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Read(new byte[1]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Write("1"u8));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_the_client()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        PortConnection connection = new(adapter);

        // Twice, because the port has to be free again.
        for (int i = 0; i < 2; i++)
        {
            using ObdClient client = ObdClient.Connect(connection);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(50, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);
        }
    }

    #endregion

    #region Classes

    private sealed class PortConnection(SimulatedAdapter adapter) : ObdConnection
    {
        public override string Name => "Test";

        protected internal override Stream Open() => new SerialPortStream(adapter.Open(), () => { });
    }

    // Behaves like a port on Windows whose adapter doesn't accept any data: Writing, flushing and closing wait until the data is discarded.
    private sealed class StuckPort : MemoryStream
    {
        private readonly ManualResetEventSlim _isDiscarded = new();

        public ManualResetEventSlim IsWriting { get; } = new();
        public int CloseCount { get; private set; }

        public void DiscardOutput() => _isDiscarded.Set();

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            IsWriting.Set();
            _isDiscarded.Wait();
            throw new IOException("Aborted");
        }

        public override void Flush() => _isDiscarded.Wait();

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.Run(Flush, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Flush();
                CloseCount++;
            }

            base.Dispose(disposing);
        }
    }

    #endregion
}