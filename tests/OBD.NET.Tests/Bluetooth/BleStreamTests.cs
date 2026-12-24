using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// Tests the part of Bluetooth Low Energy that is the same on all systems with a simulated device.
/// </summary>
[TestClass]
public class BleStreamTests
{
    #region Constants

    private const int Timeout = 10_000;
    private static readonly TimeSpan LongTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ShortTime = TimeSpan.FromMilliseconds(50);

    private static readonly BleSerialProfile FirstProfile = BleSerialProfile.Known[0];
    private static readonly BleSerialProfile OwnProfile = new(0xABC0, 0xABC1, 0xABC2);

    #endregion

    #region Methods - Opening

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task Works_with_the_client(int profile)
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        BleTestConnection connection = new(() => new SimulatedBleDevice(adapter.Open()).Offer(BleSerialProfile.Known[profile]));

        // Twice, because the adapter has to be reachable again.
        for (int i = 0; i < 2; i++)
        {
            using ObdClient client = (i == 0) ? ObdClient.Connect(connection) : await ObdClient.ConnectAsync(connection);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(50, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);
        }

        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reports_a_lost_connection_to_the_client()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        using ObdClient client = await ObdClient.ConnectAsync(new BleTestConnection(() => new SimulatedBleDevice(adapter.Open()).Offer(FirstProfile)));

        adapter.Disconnect();

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.QueryAsync(Pids.VehicleSpeed));
        Assert.AreEqual(ObdError.ConnectionLost, exception.Error);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_given_profile_instead_of_a_known_one()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile).Offer(OwnProfile, BleFeatures.Indicate);
        await using BleStream stream = await Open(device, OwnProfile);
        await stream.WriteAsync(new byte[1]);

        Assert.AreEqual(OwnProfile.Notify, device.Input!.Id);
        Assert.AreEqual(OwnProfile.Write, device.Output!.Id);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tries_the_next_profile_if_the_characteristics_do_not_fit()
    {
        // The first one can't send, the second one can't be written, the third one lacks both.
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(BleSerialProfile.Known[0], BleFeatures.Write)
                                                            .Offer(BleSerialProfile.Known[1], BleFeatures.Notify, BleFeatures.Notify)
                                                            .Offer(BleSerialProfile.Known[3]);
        device.Services[BleSerialProfile.Known[2].Service] = [];
        await using BleStream stream = await Open(device);

        Assert.AreEqual(BleSerialProfile.Known[3].Notify, device.Input!.Id);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_the_services_if_there_is_no_serial_port()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(OwnProfile);

        SocketException exception = await Assert.ThrowsExactlyAsync<SocketException>(() => Open(device));

        Assert.AreEqual(SocketError.ConnectionRefused, exception.SocketErrorCode);
        Assert.Contains("0000abc0-0000-1000-8000-00805f9b34fb", exception.Message);
        Assert.AreEqual(1, device.DisposeCount);

        // The other way round, a given profile has to be used.
        await Assert.ThrowsExactlyAsync<SocketException>(() => Open(new SimulatedBleDevice().Offer(FirstProfile), OwnProfile));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Disconnects_if_opening_takes_too_long(bool isCancelled)
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Subscribing = new TaskCompletionSource().Task;

        await AssertGivesUp(_ => Task.FromResult<BleDevice>(device), isCancelled);

        Assert.AreEqual(1, device.DisposeCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Disconnects_a_device_that_connects_too_late(bool isCancelled)
    {
        // Ignores the token, like some systems do.
        TaskCompletionSource<BleDevice> connecting = new();
        await AssertGivesUp(_ => connecting.Task, isCancelled);

        SimulatedBleDevice device = new();
        connecting.SetResult(device);
        await device.Disposed.Task;
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public Task Tells_the_system_to_stop_connecting(bool isCancelled)
        => AssertGivesUp(async x =>
        {
            await Task.Delay(System.Threading.Timeout.Infinite, x);
            return new SimulatedBleDevice();
        }, isCancelled);

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_connect_if_it_is_already_cancelled()
    {
        bool isCalled = false;
        await Assert.ThrowsAsync<OperationCanceledException>(() => BleStream.OpenAsync(_ =>
        {
            isCalled = true;
            return Task.FromResult<BleDevice>(new SimulatedBleDevice());
        }, null, LongTime, new CancellationToken(true)));

        Assert.IsFalse(isCalled);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Passes_on_the_error_of_the_system()
    {
        SocketException error = new((int)SocketError.NetworkDown);
        SocketException exception = await Assert.ThrowsExactlyAsync<SocketException>(() => BleStream.OpenAsync(_ => Task.FromException<BleDevice>(error), null, LongTime, CancellationToken.None));
        Assert.AreSame(error, exception);

        // Disconnecting must not hide it.
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Subscribing = Task.FromException(error);
        device.Disposing = () => throw new IOException("Lost");
        exception = await Assert.ThrowsExactlyAsync<SocketException>(() => Open(device));
        Assert.AreSame(error, exception);
    }

    #endregion

    #region Methods - Reading and writing

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_everything_in_the_right_order()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        await using BleStream stream = await Open(device);
        byte[] buffer = new byte[10];

        device.Send(1, 2, 3);
        device.Send();
        device.Send(4);
        Assert.AreEqual(2, stream.Read(buffer.AsSpan(0, 2)));
        Assert.AreEqual(1, stream.Read(buffer, 2, 5));
        Assert.AreEqual(1, await stream.ReadAsync(buffer.AsMemory(3)));

        // Waits for more, without blocking the caller.
        Task<int> reading = stream.ReadAsync(buffer, 4, 6, CancellationToken.None);
        await Task.Delay(ShortTime);
        Assert.IsFalse(reading.IsCompleted);
        device.Send(5, 6);
        Assert.AreEqual(2, await reading);

        Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6, 0, 0, 0, 0 }, buffer);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(20, new[] { 20, 20, 5 })]
    [DataRow(44, new[] { 44, 1 })]
    [DataRow(45, new[] { 45 })]
    [DataRow(0, new[] { 20, 20, 5 })]
    public async Task Splits_long_data(int writeLength, int[] expected)
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.WriteLength = writeLength;
        await using BleStream stream = await Open(device);
        byte[] data = [.. Enumerable.Range(1, 45).Select(x => (byte)x)];

        stream.Write(data);
        await stream.WriteAsync(data);

        Assert.AreSequenceEqual(expected.Concat(expected), device.Written.Select(x => x.Length));
        Assert.AreSequenceEqual(data.Concat(data), device.Written.SelectMany(x => x));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_until_a_part_is_accepted_before_it_sends_the_next()
    {
        TaskCompletionSource accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Writing = accepted.Task;
        await using BleStream stream = await Open(device);

        Task writing = stream.WriteAsync(new byte[21]).AsTask();
        await Task.Delay(ShortTime);
        Assert.HasCount(1, device.Written);
        Assert.IsFalse(writing.IsCompleted);

        accepted.SetResult();
        await writing;
        Assert.HasCount(2, device.Written);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    public async Task Asks_for_a_confirmation_if_possible(int features, bool isConfirmed)
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile, write: (BleFeatures)features);
        await using BleStream stream = await Open(device);

        await stream.WriteAsync(new byte[1]);

        Assert.AreEqual(isConfirmed, device.IsConfirmed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_start_a_cancelled_call()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        await using BleStream stream = await Open(device);
        CancellationToken cancelled = new(true);

        await Assert.ThrowsAsync<OperationCanceledException>(() => stream.WriteAsync(new byte[1], cancelled).AsTask());
        await Assert.ThrowsAsync<OperationCanceledException>(() => stream.ReadAsync(new byte[1], cancelled).AsTask());
        Assert.IsEmpty(device.Written);
    }

    #endregion

    #region Methods - Closing

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Still_reads_what_arrived_before_the_connection_was_lost()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        await using BleStream stream = await Open(device);
        byte[] buffer = new byte[10];

        device.Send(1);
        device.Lose();

        Assert.AreEqual(1, stream.Read(buffer));
        Assert.AreEqual(0, stream.Read(buffer));
        Assert.ThrowsExactly<IOException>(() => stream.Write(new byte[1]));
        Assert.IsEmpty(device.Written);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Losing_the_connection_ends_waiting_calls(bool isAsync)
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Writing = new TaskCompletionSource().Task;
        await using BleStream stream = await Open(device);

        Task<int> reading = stream.ReadAsync(new byte[1]).AsTask();
        Task writing = isAsync ? stream.WriteAsync(new byte[1]).AsTask() : RunOnThread(() => stream.Write(new byte[1]));
        await device.WriteStarted.WaitAsync();
        device.Lose();

        Assert.AreEqual(0, await reading);
        await Assert.ThrowsExactlyAsync<IOException>(() => writing);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Closing_ends_waiting_calls(bool isAsync)
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Writing = new TaskCompletionSource().Task;
        BleStream stream = await Open(device);

        Task<int> reading = stream.ReadAsync(new byte[1]).AsTask();
        Task writing = isAsync ? stream.WriteAsync(new byte[1]).AsTask() : RunOnThread(() => stream.Write(new byte[1]));
        await device.WriteStarted.WaitAsync();

        if (isAsync)
            await stream.DisposeAsync();
        else
            stream.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => reading);
        await Assert.ThrowsExactlyAsync<IOException>(() => writing);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_until_the_device_is_disconnected_if_it_is_already_closing()
    {
        using ManualResetEventSlim isClosing = new();
        using ManualResetEventSlim canClose = new();
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Disposing = () =>
        {
            isClosing.Set();
            canClose.Wait();
        };
        BleStream stream = await Open(device);

        // Does not block the caller.
        Task first = stream.DisposeAsync().AsTask();
        isClosing.Wait();
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Write(new byte[1]));

        Task second = RunOnThread(stream.Dispose);
        await Task.Delay(ShortTime);
        Assert.IsFalse(second.IsCompleted);

        canClose.Set();
        await Task.WhenAll(first, second);
        Assert.AreEqual(1, device.DisposeCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_errors_when_closing()
    {
        SimulatedBleDevice device = new SimulatedBleDevice().Offer(FirstProfile);
        device.Disposing = () => throw new IOException("Lost");
        BleStream stream = await Open(device);

        stream.Dispose();

        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanWrite);
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Read(new byte[1]));
    }

    #endregion

    #region Methods - Helpers

    private static Task<BleStream> Open(SimulatedBleDevice device, BleSerialProfile? profile = null)
        => BleStream.OpenAsync(_ => Task.FromResult<BleDevice>(device), profile, LongTime, CancellationToken.None);

    private static async Task AssertGivesUp(Func<CancellationToken, Task<BleDevice>> connect, bool isCancelled)
    {
        using CancellationTokenSource cancellation = new();
        if (isCancelled)
        {
            cancellation.CancelAfter(ShortTime);
            OperationCanceledException exception = await Assert.ThrowsAsync<OperationCanceledException>(() => BleStream.OpenAsync(connect, null, LongTime, cancellation.Token));
            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        }
        else
        {
            SocketException exception = await Assert.ThrowsExactlyAsync<SocketException>(() => BleStream.OpenAsync(connect, null, ShortTime, cancellation.Token));
            Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
        }
    }

    private static Task RunOnThread(Action action) => Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    #endregion

    #region Data

    private sealed class BleTestConnection(Func<BleDevice> connect) : ObdConnection
    {
        public override string Name => "BLE";

        protected internal override Stream Open() => Task.Run(() => OpenAsync(CancellationToken.None).AsTask()).GetAwaiter().GetResult();

        protected internal override async ValueTask<Stream> OpenAsync(CancellationToken cancellationToken)
            => await BleStream.OpenAsync(_ => Task.FromResult(connect()), null, LongTime, cancellationToken);
    }

    #endregion
}