using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Protocol;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests;

/// <summary>
/// Listening to the CAN bus.
/// </summary>
[TestClass]
public class CanMonitoringTests
{
    #region Constants

    private const int Timeout = 20_000;

    private const string Reset = "ATD ATE0 ATL0 ATS0 ATD0 ATM0 ATH1 ATCSM1";
    private const string Restore = "ATCAF1 ATCRA ATTP6";

    #endregion

    #region Methods - Messages

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Receives_messages_without_sending_anything_to_the_car(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        adapter.Monitor("1A0 00 3C FF", "7E8 06 41 00 98 18 00 00 00", "2B0", "18FEF500 01 02");
        Assert.AreEqual("1A0 00 3C FF|7E8 06 41 00 98 18 00 00 00|2B0|18FEF500 01 02", await Listen(client, null, 4, isAsync));
        Assert.AreEqual($"{Reset} ATTP6 ATCAF0 ATCM000 ATCF000 ATMA {Restore}", GetCommands(adapter, count));

        // Everything is as before.
        count = adapter.Commands.Count;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("010D", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Receives_messages_as_they_arrive()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.MaximumReadLength = 3;
        using ObdClient client = ObdClient.Connect(adapter);

        await using IAsyncEnumerator<CanFrame> frames = client.MonitorCanAsync().GetAsyncEnumerator();
        for (int i = 0; i < 20; i++)
        {
            ValueTask<bool> next = frames.MoveNextAsync();
            if (i == 0)
                await WaitForCommand(adapter, "ATMA", 1);

            Assert.IsFalse(next.IsCompleted);
            adapter.Send($"1A0{i:X2}\r");
            Assert.IsTrue(await next);
            Assert.AreEqual($"1A0 {i:X2}", frames.Current.ToString());
        }
    }

    [TestMethod]
    [DataRow("7", "ATTP7", "18FEF500 01", "ATCM00000000 ATCF00000000")]
    [DataRow("A8", "ATTP8", "1A0 01", "ATCM000 ATCF000")]
    [DataRow("A9", "ATTP9", "18FEF500 01", "ATCM00000000 ATCF00000000")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_protocol_of_the_car(string protocol, string command, string message, string filter)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.ProtocolNumber = protocol;
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        adapter.Monitor(message);
        Assert.AreEqual(message, await Listen(client, null, 1));
        Assert.AreEqual($"{Reset} {command} ATCAF0 {filter} ATMA ATCAF1 ATCRA {command}", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_adapters_that_ignore_optional_settings()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.AlwaysEchoes = true;
        foreach (string command in new[] { "ATE0", "ATL0", "ATS0", "ATD0", "ATM0", "ATCSM1" })
            adapter.Respond(command, "?");

        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        adapter.Monitor("1A0 00 3C FF", "1A1 00");
        Assert.AreEqual("1A0 00 3C FF|1A1 00", await Listen(client, null, 2));
        Assert.AreEqual(1, GetCommands(adapter, count).Split(' ').Count(x => x == "ATMA"));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow("1A2RTR", false, DisplayName = "Remote frame")]
    [DataRow("18FEF500 RTR", false, DisplayName = "Remote frame with a long ID")]
    [DataRow("ACT ALERT", false)]
    [DataRow("LP ALERT", false)]
    [DataRow("1A2010", true)]
    [DataRow("1A20<RX ERROR", true)]
    [DataRow("1A201 <DATA ERROR", true)]
    [DataRow("#+-", true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_if_messages_are_missing(string line, bool isGap)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01");
        await using IAsyncEnumerator<CanFrame> frames = client.MonitorCanAsync([new CanFilter(0x1A0)]).GetAsyncEnumerator();
        Assert.IsTrue(await frames.MoveNextAsync());
        Assert.IsFalse(frames.Current.FollowsGap);

        // A message that is filtered out must not hide the gap.
        adapter.Send($"{line}\r1A103\r1A004\r1A005\r");
        Assert.IsTrue(await frames.MoveNextAsync());
        Assert.AreEqual("1A0 04", frames.Current.ToString());
        Assert.AreEqual(isGap, frames.Current.FollowsGap);
        Assert.IsTrue(await frames.MoveNextAsync());
        Assert.IsFalse(frames.Current.FollowsGap);
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATMA"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Tells_if_the_loop_is_too_slow()
    {
        using ManualResetEventSlim isReceived = new();
        TestLogger logger = new(LogLevel.Trace);
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Logger = logger });

        adapter.Monitor("1A0");
        using IEnumerator<CanFrame> frames = client.MonitorCan().GetEnumerator();
        Assert.IsTrue(frames.MoveNext());

        // The last part is only read after everything else was processed.
        logger.Logged = _ =>
        {
            if (logger.Entries[^1].Message == @"Received: \n")
                isReceived.Set();
        };
        adapter.Send(string.Concat(Enumerable.Repeat("1A1\r", LineQueue.MaximumCount + 10)));
        adapter.Send("\n");
        isReceived.Wait();
        logger.Logged = null;

        for (int i = 0; i < LineQueue.MaximumCount; i++)
        {
            Assert.IsTrue(frames.MoveNext());
            Assert.IsFalse(frames.Current.FollowsGap);
        }

        adapter.Send("1A2\r");
        Assert.IsTrue(frames.MoveNext());
        Assert.AreEqual(0x1A2U, frames.Current.Id);
        Assert.IsTrue(frames.Current.FollowsGap);
    }

    #endregion

    #region Methods - Filters

    [TestMethod]
    [DataRow("6", "1A0", "ATCM7FF ATCF1A0")]
    [DataRow("6", "1A0 1A8", "ATCM7F7 ATCF1A0")]
    [DataRow("6", "1A8 1A0 1A1", "ATCM7F6 ATCF1A0")]
    [DataRow("6", "7E8/7F8", "ATCM7F8 ATCF7E8")]
    [DataRow("6", "7EF/7F8", "ATCM7F8 ATCF7E8")]
    [DataRow("6", "7E8/7F8 7E1", "ATCM7F0 ATCF7E0")]
    [DataRow("6", "7E1 7E8/7F8", "ATCM7F0 ATCF7E0")]
    [DataRow("6", "000 7FF", "ATCM000 ATCF000")]
    [DataRow("6", "18FEF500", "ATCM1FFFFFFF ATCF18FEF500")]
    [DataRow("6", "18FEF500 1A0", "ATCM35F ATCF100")]
    [DataRow("7", "1A0", "ATCM1FFFFFFF ATCF000001A0")]
    [DataRow("7", "18DAF110 18DAF118", "ATCM1FFFFFF7 ATCF18DAF110")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_the_adapter_what_is_needed(string protocol, string filters, string expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.ProtocolNumber = protocol;
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        CanFilter[] wanted = [.. filters.Split(' ').Select(x => x.Split('/')).Select(x => x.Length == 1 ? new CanFilter(Convert.ToUInt32(x[0], 16)) : new CanFilter(Convert.ToUInt32(x[0], 16), Convert.ToUInt32(x[1], 16)))];
        string message = wanted[^1].Id > 0x7FF ? $"{wanted[^1].Id:X8} 01" : $"{wanted[^1].Id:X3} 01";
        adapter.Monitor(message);

        Assert.AreEqual(message, await Listen(client, wanted, 1));
        StringAssert.Contains(GetCommands(adapter, count), $"ATCAF0 {expected} ATMA");
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_only_what_is_needed()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        // The adapter has only one filter, which can't be exact here.
        adapter.Monitor([.. Enumerable.Range(0, 0x800).Select(x => $"{x:X3} 01"), "000001A0 01", "100001A0 01"]);
        Assert.AreEqual("1A0 01|1AF 01|7E8 01|7E9 01|000001A0 01", await Listen(client, [new CanFilter(0x1AF), new CanFilter(0x1A0), new CanFilter(0x7E8, 0x7FE)], 5));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Checks_the_arguments_right_away()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.ThrowsExactly<ArgumentException>(() => client.MonitorCan([]));
        Assert.ThrowsExactly<ArgumentException>(() => client.MonitorCanAsync([]));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Needs_a_car_with_can()
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = "5" };
        adapter.Respond("0100", MessageChecksum.Add("86 F1 10 41 00 00 18 00 00", false));
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => client.MonitorCan()).Error);
        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => client.MonitorCanAsync()).Error);
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_if_the_bus_is_too_fast(bool isAsync)
    {
        TestLogger logger = new(LogLevel.Information);
        using TestMetrics metrics = new();
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Logger = logger, Metrics = metrics.Metrics });
        int count = adapter.Commands.Count;

        // The last message can be incomplete.
        adapter.Monitor("1A0 01", "1A0 02", "1A003BUFFER FULL");
        adapter.Monitor("1A0 04", "BUFFER FULL");
        adapter.Monitor("1A0 05", "1A0 06");
        Assert.AreEqual("1A0 01|1A0 02|1A0 04 after a gap|1A0 05 after a gap|1A0 06", await Listen(client, null, 5, isAsync));

        Assert.AreEqual($"{Reset} ATTP6 ATCAF0 ATCM000 ATCF000 ATMA ATMA ATMA {Restore}", GetCommands(adapter, count));
        Assert.AreEqual("obd.recovery.reason=MessagesLost|obd.recovery.reason=MessagesLost", metrics.GetTags("obd.client.recoveries"));
        Assert.AreEqual("MessagesLost MessagesLost", logger.GetEvents(LogLevel.Warning));
    }

    [TestMethod]
    [DataRow("LV RESET", false)]
    [DataRow("ELM327 v2.2", true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_a_restart(string banner, bool isAsync)
    {
        using TestMetrics metrics = new();
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Metrics = metrics.Metrics });
        int count = adapter.Commands.Count;

        adapter.Monitor("1A0 01");
        adapter.Monitor("1A0 02");
        Task<string> frames = Task.Factory.StartNew(() => Listen(client, [new CanFilter(0x1A0)], 2, isAsync), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        await WaitForCommand(adapter, "ATMA", 1);
        adapter.Restart(banner);

        Assert.AreEqual("1A0 01|1A0 02 after a gap", await frames);
        Assert.AreEqual($"{Reset} ATTP6 ATCAF0 ATCM7FF ATCF1A0 ATMA ATI {Reset} ATTP6 ATCAF0 ATCM7FF ATCF1A0 ATMA {Restore}", GetCommands(adapter, count));
        Assert.AreEqual("obd.recovery.reason=AdapterRestarted", metrics.GetTags("obd.client.recoveries"));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_a_restart_by_the_echo()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        await using IAsyncEnumerator<CanFrame> frames = client.MonitorCanAsync().GetAsyncEnumerator();
        ValueTask<bool> next = frames.MoveNextAsync();
        await WaitForCommand(adapter, "ATMA", 1);

        // Without the settings the messages have no ID.
        adapter.Monitor("1A0 02");
        adapter.Send("ATMA\r00 01 02\r");
        Assert.IsTrue(await next);
        Assert.AreEqual("1A0 02", frames.Current.ToString());
        Assert.IsTrue(frames.Current.FollowsGap);
        Assert.AreEqual($"{Reset} ATTP6 ATCAF0 ATCM000 ATCF000 ATMA ATI {Reset} ATTP6 ATCAF0 ATCM000 ATCF000 ATMA", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow("ATD", false)]
    [DataRow("ATCAF0", true)]
    [DataRow("ATCF000", true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Handles_a_restart_while_preparing(string command, bool canContinue)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        adapter.Monitor("1A0 01");

        adapter.RespondOnce(command, "", "", "LV RESET");
        if (canContinue)
            Assert.AreEqual("1A0 01", await Listen(client, null, 1));
        else
            Assert.AreEqual(ObdError.UnknownCommand, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 1))).Error);

        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);

        // It gives up at some point.
        adapter.Respond("ATCF000", "LV RESET");
        Assert.AreEqual(ObdError.AdapterReset, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 1))).Error);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tries_several_times_before_giving_up()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        // Any message shows that it works in general, even if the app doesn't want it.
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("1A1 01", "CAN ERROR");
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("STOPPED");
        adapter.Monitor("1A0 01");
        Assert.AreEqual("1A0 01 after a gap", await Listen(client, [new CanFilter(0x1A0), new CanFilter(0x1A3)], 1));

        int count = adapter.Commands.Count(x => x == "ATMA");
        adapter.Monitor("1A0 01", "CAN ERROR");
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("CAN ERROR");
        Assert.AreEqual(ObdError.BusError, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 2))).Error);
        Assert.AreEqual(count + 4, adapter.Commands.Count(x => x == "ATMA"));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reports_only_the_last_problem()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        // The last time there is only a prompt.
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("CAN ERROR");
        adapter.Monitor("");
        Assert.AreEqual(ObdError.UnexpectedResponse, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 1))).Error);
    }

    [TestMethod]
    [DataRow("ATMA", 1)]
    [DataRow("ATCAF0", 0)]
    [DataRow("ATCM000", 0)]
    [DataRow("ATCF000", 0)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_adapter_does_not_support_it(string command, int monitorCount)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond(command, "?");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(ObdError.UnknownCommand, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 1))).Error);
        Assert.AreEqual(monitorCount, adapter.Commands.Count(x => x == "ATMA"));

        // If only a part of the settings has reached the adapter, it is set up again.
        int count = adapter.Commands.Count;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(monitorCount == 0, GetCommands(adapter, count).Contains("0100", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_if_the_connection_is_lost(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01");
        Task<string> frames = Task.Factory.StartNew(() => Listen(client, null, 2, isAsync), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        await WaitForCommand(adapter, "ATMA", 1);
        adapter.Disconnect(new IOException());

        Assert.AreEqual(ObdError.ConnectionLost, (await Assert.ThrowsExactlyAsync<ObdException>(() => frames)).Error);
    }

    #endregion

    #region Methods - Stopping

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled(bool isAsync)
    {
        using TestMetrics metrics = new();
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Metrics = metrics.Metrics });

        // Nothing is sent if it is cancelled from the beginning.
        int count = adapter.Commands.Count;
        await Assert.ThrowsAsync<OperationCanceledException>(() => Listen(client, null, 1, isAsync, cancellationToken: new CancellationToken(true)));
        Assert.AreEqual("", GetCommands(adapter, count));

        using CancellationTokenSource source = new();
        Task<string> frames = Task.Factory.StartNew(() => Listen(client, null, 1, isAsync, cancellationToken: source.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        await WaitForCommand(adapter, "ATMA", 1);
        source.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => frames);

        // The adapter can be used right away, and stopping it is nothing to worry about.
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        StringAssert.EndsWith(GetCommands(adapter, count), $"ATMA {Restore} 010D");
        Assert.AreEqual("", metrics.GetTags("obd.client.recoveries"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_disposed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01");
        Task<string> frames = Task.Factory.StartNew(() => Listen(client, null, 2, isAsync), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        await WaitForCommand(adapter, "ATMA", 1);

        long start = Stopwatch.GetTimestamp();
        client.Dispose();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => frames);
        Assert.IsLessThan(900, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        StringAssert.EndsWith(GetCommands(adapter, 0), "ATMA ATPC");
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_return_old_messages_after_disposing()
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01", "1A0 02", "1A0 03");
        using IEnumerator<CanFrame> frames = client.MonitorCan().GetEnumerator();
        Assert.IsTrue(frames.MoveNext());
        client.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => frames.MoveNext());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_wait_long_for_an_adapter_that_does_not_stop(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        long start = 0;
        adapter.Monitor("1A0 01");
        if (isAsync)
        {
            await foreach (CanFrame _ in client.MonitorCanAsync())
            {
                adapter.IsSilent = true;
                start = Stopwatch.GetTimestamp();
                break;
            }
        }
        else
        {
            foreach (CanFrame _ in client.MonitorCan())
            {
                adapter.IsSilent = true;
                start = Stopwatch.GetTimestamp();
                break;
            }
        }

        Assert.IsLessThan(2000, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        // The next request sets up everything again.
        adapter.IsSilent = false;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow("ATCAF1", "?")]
    [DataRow("ATCRA", "?")]
    [DataRow("ATTP6", "LV RESET")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sets_up_everything_again_if_the_settings_can_not_be_restored(string command, string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01");
        await foreach (CanFrame _ in client.MonitorCanAsync())
        {
            adapter.RespondOnce(command, answer);
            break;
        }

        int count = adapter.Commands.Count;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATI ATD ATE0 ATL0 ATS0 ATD0 ATM0 ATH1 ATTP0 0100 ATDPN 010D", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_a_restart_while_restoring_the_settings()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01");
        await foreach (CanFrame _ in client.MonitorCanAsync())
        {
            adapter.Restart(null);
            break;
        }

        int count = adapter.Commands.Count;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATI ATD ATE0 ATL0 ATS0 ATD0 ATM0 ATH1 ATTP0 0100 ATDPN 010D", GetCommands(adapter, count));
    }

    #endregion

    #region Methods - Other requests

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_other_requests_in_the_meantime(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Monitor("1A0 01", "1A0 02");
        int count = 0;
        await foreach (CanFrame frame in client.MonitorCanAsync())
        {
            Assert.IsFalse(frame.FollowsGap);
            int commands = adapter.Commands.Count;

            Assert.AreEqual(ObdError.AdapterBusy, (await Assert.ThrowsExactlyAsync<ObdException>(async () => _ = isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed))).Error);
            Assert.AreEqual(ObdError.AdapterBusy, (await Assert.ThrowsExactlyAsync<ObdException>(async () => _ = isAsync ? await client.ReadBatteryVoltageAsync() : client.ReadBatteryVoltage())).Error);
            Assert.AreEqual(ObdError.AdapterBusy, (await Assert.ThrowsExactlyAsync<ObdException>(async () => _ = isAsync ? await client.QueryManyAsync([Pids.VehicleSpeed]) : client.QueryMany([Pids.VehicleSpeed]))).Error);
            Assert.AreEqual(ObdError.AdapterBusy, (await Assert.ThrowsExactlyAsync<ObdException>(() => Listen(client, null, 1, isAsync))).Error);

            Assert.AreEqual(commands, adapter.Commands.Count);
            if (++count == 2)
                break;
        }

        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        adapter.Monitor("1A0 03");
        Assert.AreEqual("1A0 03", await Listen(client, null, 1, isAsync));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Pauses_the_monitoring_of_values()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        await using IAsyncEnumerator<ObdReadings> readings = client.MonitorAsync([Pids.VehicleSpeed]).GetAsyncEnumerator();
        Assert.IsTrue(await readings.MoveNextAsync());
        Assert.IsNull(readings.Current.Exception);

        adapter.Monitor("1A0 01");
        await foreach (CanFrame _ in client.MonitorCanAsync())
        {
            Assert.IsTrue(await readings.MoveNextAsync());
            Assert.AreEqual(ObdError.AdapterBusy, readings.Current.Exception?.Error);
            break;
        }

        Assert.IsTrue(await readings.MoveNextAsync());
        Assert.IsNull(readings.Current.Exception);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_for_a_running_request()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        adapter.Hold("010D");
        adapter.Monitor("1A0 01");

        Task<Reading<OBD.NET.Units.Speed>> query = client.QueryAsync(Pids.VehicleSpeed);
        await WaitForCommand(adapter, "010D", 1);
        Task<string> frames = Listen(client, null, 1);
        await Task.Delay(50);
        Assert.IsFalse(adapter.Commands.Contains("ATMA"));

        adapter.Send("7E803410D32\r\r>");
        Assert.AreEqual(50, (await query).Value.KilometersPerHour);
        Assert.AreEqual("1A0 01", await frames);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_after_asking_a_single_ecu()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59 55 55");
        ObdCommand<byte> command = new(0x22, [0xF1, 0x89], "Test", null, d => d[0], new EcuAddress(0x710, 0x77A));
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual(0x58, client.Query(command).Value);
            adapter.Monitor("1A0 01");
            Assert.AreEqual("1A0 01", await Listen(client, null, 1));
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Works_on_a_blocked_ui_thread(bool isAsync)
    {
        BlockedSynchronizationContext context = new();
        string? result = null;
        Thread thread = new(() =>
        {
            SynchronizationContext.SetSynchronizationContext(context);
            SimulatedAdapter adapter = CreateAdapter();
            using ObdClient client = ObdClient.Connect(adapter);
            adapter.Monitor("1A0 01");
            if (isAsync)
            {
                IAsyncEnumerator<CanFrame> frames = client.MonitorCanAsync().GetAsyncEnumerator();
                if (frames.MoveNextAsync().AsTask().Result)
                    result = frames.Current.ToString();

                // This one has to wait.
                Task<bool> next = frames.MoveNextAsync().AsTask();
                adapter.Send("1A002\r");
                Assert.IsTrue(next.Result);

                frames.DisposeAsync().AsTask().Wait();
            }
            else
            {
                // Would take too long if it was not really synchronous.
                adapter.WriteDelay = TimeSpan.FromMinutes(1);
                result = client.MonitorCan().First().ToString();
            }
        });
        thread.Start();
        thread.Join();

        Assert.AreEqual("1A0 01", result);
        Assert.AreEqual(0, context.PostCount);
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 00 18 00 00");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    private static string GetCommands(SimulatedAdapter adapter, int start) => string.Join(' ', adapter.Commands.Skip(start));

    // Returns the messages after the given number of them was received.
    private static async Task<string> Listen(ObdClient client, CanFilter[]? filters, int count, bool isAsync = true, int skip = 0, CancellationToken cancellationToken = default)
    {
        List<CanFrame> frames = [];
        if (isAsync)
        {
            await foreach (CanFrame frame in client.MonitorCanAsync(filters, cancellationToken))
            {
                frames.Add(frame);
                if (frames.Count == count)
                    break;
            }
        }
        else
        {
            foreach (CanFrame frame in client.MonitorCan(filters, cancellationToken))
            {
                frames.Add(frame);
                if (frames.Count == count)
                    break;
            }
        }

        return string.Join('|', frames.Skip(skip).Select(x => $"{x}{(x.FollowsGap ? " after a gap" : "")}"));
    }

    private static async Task WaitForCommand(SimulatedAdapter adapter, string command, int count)
    {
        while (adapter.Commands.Count(x => x == command) < count)
            await Task.Delay(5);
    }

    #endregion
}