using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests;

[TestClass]
public class MetricsTests
{
    #region Constants

    private const int Timeout = 20_000;

    private const string Operations = "obd.client.operations";
    private const string Duration = "obd.client.operation.duration";
    private const string Recoveries = "obd.client.recoveries";

    #endregion

    #region Methods - Operations

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Counts_every_operation_once(bool isAsync)
    {
        using TestMetrics metrics = new();
        ObdClient client = await Connect(CreateAdapter(), metrics, isAsync);
        Pid[] pids = [Pids.VehicleSpeed, Pids.EngineCoolantTemperature];
        if (isAsync)
        {
            await client.QueryAsync(Pids.VehicleSpeed);
            await client.QueryAsync((ObdCommand)Pids.VehicleSpeed);
            await client.TryQueryAsync(Pids.VehicleSpeed);
            await client.QueryAllAsync(Pids.VehicleSpeed);
            await client.QueryManyAsync(pids);
            await foreach (ObdReadings _ in client.MonitorAsync(pids))
                break;

            await client.GetSupportedPidsAsync();
            await client.GetSupportedPidsAsync();
            await client.DisposeAsync();
        }
        else
        {
            client.Query(Pids.VehicleSpeed);
            client.Query((ObdCommand)Pids.VehicleSpeed);
            client.TryQuery(Pids.VehicleSpeed, out _);
            client.QueryAll(Pids.VehicleSpeed);
            client.QueryMany(pids);
            client.ReadRound(pids, null);
            client.GetSupportedPids();
            client.GetSupportedPids();
            client.Dispose();
        }

        // The car is only asked once for its PIDs, and closing is not an operation.
        string expected = "obd.operation.name=" + string.Join("|obd.operation.name=", "Connect", "Query", "Query", "Query", "QueryAll", "QueryMany", "QueryMany", "GetSupportedPids");
        Assert.AreEqual(expected, metrics.GetTags(Operations));
        Assert.AreEqual(expected, metrics.GetTags(Duration));
        Assert.IsTrue(metrics.GetValues(Operations).All(x => x == 1));
        Assert.AreEqual("", metrics.GetTags(Recoveries));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Measures_seconds_including_the_waiting_time(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using TestMetrics metrics = new();
        using ObdClient client = await Connect(adapter, metrics, isAsync);
        metrics.Clear();
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(200);

        long start = Stopwatch.GetTimestamp();
        await Task.WhenAll(Task.Run(() => Query(client, Pids.VehicleSpeed, isAsync)), Task.Run(() => Query(client, Pids.VehicleSpeed, isAsync)));
        double total = Stopwatch.GetElapsedTime(start).TotalSeconds;

        // Timers can be a bit too early.
        double[] values = metrics.GetValues(Duration);
        Assert.HasCount(2, values);
        Assert.IsInRange(0.18, total, values[0]);
        Assert.IsInRange(0.3, total, values[1]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_why_operations_failed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0111", "7E8 02 41 11");
        adapter.Respond("0104", "7E8 03 7F 01 12");
        adapter.Hold("010C");
        using TestMetrics metrics = new();
        await using ObdClient client = await Connect(adapter, metrics, isAsync, TimeSpan.FromMilliseconds(200));
        metrics.Clear();

        // Not supported, refused, too short, damaged and not answered at all.
        Assert.IsFalse(isAsync ? (await client.TryQueryAsync(Pids.EngineOilTemperature)).HasValue : client.TryQuery(Pids.EngineOilTemperature, out _));
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.CalculatedEngineLoad, isAsync));
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.ThrottlePosition, isAsync));
        adapter.RespondOnce("01050D", "CAN ERROR");
        await Assert.ThrowsExactlyAsync<ObdException>(async () => _ = isAsync ? await client.QueryManyAsync([Pids.VehicleSpeed, Pids.EngineCoolantTemperature])
                                                                              : client.QueryMany([Pids.VehicleSpeed, Pids.EngineCoolantTemperature]));
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineSpeed, isAsync));
        adapter.Disconnect();
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.VehicleSpeed, isAsync));

        string expected = "obd.operation.name=Query error.type=NoData|obd.operation.name=Query error.type=Rejected|obd.operation.name=Query error.type=DataError|"
                        + "obd.operation.name=QueryMany error.type=BusError|obd.operation.name=Query error.type=Timeout|obd.operation.name=Query error.type=ConnectionLost";
        Assert.AreEqual(expected, metrics.GetTags(Operations));
        Assert.AreEqual(expected, metrics.GetTags(Duration));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_why_connecting_failed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "UNABLE TO CONNECT");
        using TestMetrics metrics = new();
        await Assert.ThrowsExactlyAsync<ObdException>(() => Connect(adapter, metrics, isAsync));

        // The port is in use.
        await using Stream stream = adapter.Open();
        await Assert.ThrowsExactlyAsync<IOException>(() => Connect(adapter, metrics, isAsync));

        const string Expected = "obd.operation.name=Connect error.type=UnableToConnect|obd.operation.name=Connect error.type=System.IO.IOException";
        Assert.AreEqual(Expected, metrics.GetTags(Operations));
        Assert.AreEqual(Expected, metrics.GetTags(Duration));
        Assert.AreEqual("", metrics.GetTags(Recoveries));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_what_the_app_has_stopped()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        using TestMetrics metrics = new();
        await AssertCancelled("0100", token => ObdClient.ConnectAsync(adapter, new ObdClientOptions { Metrics = metrics.Metrics }, token));
        Assert.AreEqual("", metrics.GetTags(Operations));

        adapter = CreateAdapter();
        adapter.Hold("010C");
        ObdClient client = await Connect(adapter, metrics, true);
        metrics.Clear();
        await AssertCancelled("010C", token => client.QueryAsync(Pids.EngineSpeed, token));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => client.QueryAsync(null!));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.QueryAsync(new ObdCommand<int>(0x04, [], "Clear", null, _ => 0)));
        await client.DisposeAsync();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.QueryAsync(Pids.VehicleSpeed));

        Assert.AreEqual("", metrics.GetTags(Operations));
        Assert.AreEqual("", metrics.GetTags(Duration));

        async Task AssertCancelled(string command, Func<CancellationToken, Task> start)
        {
            using CancellationTokenSource source = new();
            Task task = start(source.Token);
            while (!adapter.Commands.Contains(command))
                await Task.Delay(1);

            await source.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(() => task);
        }
    }

    #endregion

    #region Methods - Recoveries

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Counts_recoveries(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        using TestMetrics metrics = new();
        await using ObdClient client = await Connect(adapter, metrics, isAsync, TimeSpan.FromMilliseconds(200));
        metrics.Clear();

        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineSpeed, isAsync));
        Assert.AreEqual("", metrics.GetTags(Recoveries));
        await Query(client, Pids.VehicleSpeed, isAsync);
        Assert.AreEqual("obd.recovery.reason=AnswerMissing", metrics.GetTags(Recoveries));

        metrics.Clear();
        adapter.Restart(null);
        await Query(client, Pids.VehicleSpeed, isAsync);
        Assert.AreEqual("obd.recovery.reason=AdapterRestarted", metrics.GetTags(Recoveries));

        metrics.Clear();
        adapter.RespondOnce("010D", "UNABLE TO CONNECT");
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.VehicleSpeed, isAsync));
        await Query(client, Pids.VehicleSpeed, isAsync);
        Assert.AreEqual("obd.recovery.reason=CarLost", metrics.GetTags(Recoveries));
        Assert.AreEqual(1, metrics.GetValues(Recoveries).Single());
    }

    #endregion

    #region Methods - Listeners

    [TestMethod]
    public void Can_be_found_by_name()
    {
        Dictionary<string, string?> units = [];
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, _) =>
        {
            // Other tests have their own meters, which are the same.
            if (instrument.Meter.Name == "OBD.NET")
                lock (units)
                    units[instrument.Name] = instrument.Unit;
        };

        Assert.AreSame(ObdMetrics.Default, new ObdClientOptions().Metrics);
        listener.Start();

        lock (units)
        {
            Assert.HasCount(3, units);
            Assert.AreEqual("{operation}", units[Operations]);
            Assert.AreEqual("s", units[Duration]);
            Assert.AreEqual("{recovery}", units[Recoveries]);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Survives_a_broken_listener(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using TestMetrics metrics = new() { Error = new NotSupportedException() };
        await using ObdClient client = await Connect(adapter, metrics, isAsync);

        adapter.Restart(null);
        Assert.AreEqual(50, (await Query(client, Pids.VehicleSpeed, isAsync)).Value.KilometersPerHour);
        Assert.AreEqual(ObdError.NoData, (await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineOilTemperature, isAsync))).Error);
        Assert.AreEqual("obd.recovery.reason=AdapterRestarted", metrics.GetTags(Recoveries));
    }

    [TestMethod]
    public void Allocates_nothing_if_nobody_listens()
    {
        using TestMetrics metrics = new(false);
        ObdException exception = new(ObdError.NoData, "Test");

        MeasureEverything();
        long before = GC.GetAllocatedBytesForCurrentThread();
        MeasureEverything();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsFalse(metrics.Metrics.IsEnabled);

        void MeasureEverything()
        {
            metrics.Metrics.AddOperation("Query", 0);
            metrics.Metrics.AddOperation("Query", 0, exception);
            metrics.Metrics.AddRecovery(RecoveryReason.CarLost);
        }
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 18 18 80 00");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        adapter.Respond("0105", "7E8 03 41 05 7B");
        adapter.Respond("01050D", "7E8 05 41 05 7B 0D 32");
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, TestMetrics metrics, bool isAsync, TimeSpan? timeout = null)
    {
        ObdClientOptions options = new() { Metrics = metrics.Metrics, RequestTimeout = timeout ?? TimeSpan.FromSeconds(10) };
        return isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);
    }

    private static async Task<Reading<T>> Query<T>(ObdClient client, Pid<T> pid, bool isAsync) => isAsync ? await client.QueryAsync(pid) : client.Query(pid);

    #endregion
}