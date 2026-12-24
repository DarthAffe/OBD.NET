using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Units;

namespace OBD.NET.Tests;

[TestClass]
public class MonitoringTests
{
    #region Constants

    private const int Timeout = 20_000;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly Pid[] Monitored = [Pids.EngineSpeed, Pids.VehicleSpeed];
    private static readonly EcuAddress Gearbox = new(0x7E1);

    #endregion

    #region Methods - Both kinds

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_again_and_again(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        int count = adapter.Commands.Count;

        await using IAsyncEnumerator<ObdReadings> readings = Monitor(client, isAsync, Monitored).GetAsyncEnumerator();
        for (byte speed = 1; speed <= 5; speed++)
        {
            adapter.Ecus[0].Values[0x0D] = [speed];
            do
                Assert.IsTrue(await readings.MoveNextAsync());
            while (readings.Current.Get(Pids.VehicleSpeed).Value.KilometersPerHour < speed);

            Assert.IsNull(readings.Current.Exception);
            Assert.AreEqual(speed, readings.Current.Get(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(1518, readings.Current.Get(Pids.EngineSpeed).Value.RevolutionsPerMinute);
            CollectionAssert.AreEqual(Monitored, readings.Current.Pids.ToArray());
        }

        Assert.IsTrue(adapter.Commands.Skip(count).All(x => x.StartsWith("010C0D", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_interval(bool isAsync, bool hasTarget)
    {
        await using ObdClient client = await ObdClient.ConnectAsync(CreateAdapter());

        long start = Stopwatch.GetTimestamp();
        Assert.HasCount(4, await Take(4, Monitor(client, isAsync, Monitored, TimeSpan.FromMilliseconds(150), hasTarget ? new EcuAddress(0x7E0) : null)));

        // Timers can be a bit too early.
        Assert.IsGreaterThan(400, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_temporary_problems(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        adapter.RespondOnce("010C0D", "CAN ERROR");

        List<ObdReadings> readings = await Take(2, Monitor(client, isAsync, Monitored));

        ObdReadings failed = readings[0];
        Assert.AreEqual(ObdError.BusError, failed.Exception!.Error);
        Assert.IsFalse(failed.TryGet(Pids.VehicleSpeed, out _));
        Assert.IsFalse(failed.TryGet(failed.Pids[0], out _));
        ObdException error = Assert.ThrowsExactly<ObdException>(() => failed.Get(Pids.VehicleSpeed));
        Assert.AreEqual(ObdError.BusError, error.Error);
        Assert.AreEqual(failed.Exception.Response, error.Response);
        Assert.AreSame(failed.Exception, error.InnerException);
        Assert.ThrowsExactly<ArgumentException>(() => failed.Get(Pids.EngineOilTemperature));

        Assert.IsNull(readings[1].Exception);
        Assert.AreEqual(50, readings[1].Get(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Has_breaks_if_there_is_nothing_to_read(bool isAsync)
    {
        await using ObdClient client = await ObdClient.ConnectAsync(CreateAdapter());

        long start = Stopwatch.GetTimestamp();
        List<ObdReadings> readings = await Take(2, Monitor(client, isAsync, [Pids.EngineOilTemperature]));

        Assert.IsGreaterThan(900, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        Assert.IsNull(readings[0].Exception);
        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => readings[0].Get(Pids.EngineOilTemperature)).Error);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_a_single_ecu(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        SimulatedEcu gearbox = new(0x7E9);
        gearbox.Values[0x0C] = [0x0F, 0xA0];
        gearbox.Values[0x0D] = [0x33];
        adapter.Ecus.Add(gearbox);
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        int count = adapter.Commands.Count;

        ObdCommand<byte> own = new(0x22, [0x19, 0x40], "Own", 1, d => d[0], Gearbox);
        await using IAsyncEnumerator<ObdReadings> readings = Monitor(client, isAsync, Monitored, target: Gearbox).GetAsyncEnumerator();
        for (int i = 0; i < 5; i++)
        {
            Assert.IsTrue(await readings.MoveNextAsync());
            Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(0x33), 0x7E9), readings.Current.Get(Pids.VehicleSpeed));
            Assert.AreEqual(0x5A, (await client.QueryAsync(own)).Value);
        }

        // Nothing has to be changed between the requests.
        Assert.AreEqual("ATSH7E1", string.Join(' ', adapter.Commands.Skip(count).Where(x => x.StartsWith("AT", StringComparison.Ordinal))));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_if_the_protocol_has_no_such_ecu(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        int count = adapter.Commands.Count;

        long start = Stopwatch.GetTimestamp();
        List<ObdReadings> readings = await Take(2, Monitor(client, isAsync, Monitored, target: new EcuAddress(0x18DA10F1)));

        Assert.IsGreaterThan(900, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        Assert.IsTrue(readings.All(x => x.Exception?.Error == ObdError.NoData));
        Assert.AreEqual(count, adapter.Commands.Count);
    }

    // The combinations always stay the same, so the client can learn how many lines to expect.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_have_several_intervals_at_the_same_time(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(1);
        int count = adapter.Commands.Count;

        using CancellationTokenSource stop = new();
        int fastCount = 0;
        Task fast = Task.Run(async () =>
        {
            await foreach (ObdReadings readings in Monitor(client, isAsync, Monitored).WithCancellation(stop.Token))
            {
                Assert.IsTrue(readings.TryGet(Pids.VehicleSpeed, out _));
                Interlocked.Increment(ref fastCount);
            }
        });

        long start = Stopwatch.GetTimestamp();
        List<ObdReadings> slow = await Take(4, Monitor(client, isAsync, [Pids.EngineCoolantTemperature], TimeSpan.FromMilliseconds(200)));
        Assert.IsGreaterThan(500, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        Assert.IsTrue(slow.All(x => x.TryGet(Pids.EngineCoolantTemperature, out _)));

        await stop.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => fast);
        Assert.IsGreaterThan(slow.Count, fastCount);
        Assert.AreEqual("0105 010C0D", string.Join(' ', adapter.Commands.Skip(count).Select(x => x.Length % 2 == 0 ? x : x[..^1]).Distinct().Order()));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lets_other_queries_have_their_turn(bool isAsync, bool isQueryAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        await client.GetSupportedPidsAsync();
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(30);

        using CancellationTokenSource stop = new();
        Task monitoring = Task.Run(async () =>
        {
            await foreach (ObdReadings _ in Monitor(client, isAsync, Monitored).WithCancellation(stop.Token))
            { }
        });

        // Blocking queries have their own thread, like the UI thread of an app.
        int overtaken = 0;
        await Task.Factory.StartNew(async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                // The adapter is busy with a round now, so the query has to wait. It should be the next one.
                int count = adapter.Commands.Count;
                while (adapter.Commands.Count == count)
                    Thread.Sleep(1);

                int next = adapter.Commands.Count;
                _ = isQueryAsync ? await client.QueryAsync(Pids.EngineCoolantTemperature) : client.Query(Pids.EngineCoolantTemperature);
                if (!adapter.Commands[next].StartsWith("0105", StringComparison.Ordinal))
                    overtaken++;
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

        await stop.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => monitoring);

        // On a busy computer the query can start too late from time to time.
        Assert.IsLessThanOrEqualTo(5, overtaken);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Checks_the_arguments()
    {
        using ObdClient client = ObdClient.Connect(CreateAdapter());

        Assert.ThrowsExactly<ArgumentNullException>(() => client.MonitorAsync(null!));
        Assert.ThrowsExactly<ArgumentException>(() => client.MonitorAsync([]));
        Assert.ThrowsExactly<ArgumentException>(() => client.MonitorAsync([null!]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => client.MonitorAsync(Monitored, TimeSpan.FromMilliseconds(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => client.MonitorAsync(Monitored, TimeSpan.MaxValue));

        Assert.ThrowsExactly<ArgumentException>(() => client.MonitorAsync([], Gearbox));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => client.MonitorAsync(Monitored, Gearbox, TimeSpan.MaxValue));

        Assert.ThrowsExactly<ArgumentNullException>(() => new ObdMonitor(null!, Monitored));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObdMonitor(client, null!));
        Assert.ThrowsExactly<ArgumentException>(() => new ObdMonitor(client, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObdMonitor(client, Monitored, TimeSpan.FromMilliseconds(-1)));
    }

    #endregion

    #region Methods - MonitorAsync

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled_at_any_time(bool hasTarget)
    {
        // While waiting for the next round.
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await ObdClient.ConnectAsync(adapter);
        using (CancellationTokenSource source = new())
        {
            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await foreach (ObdReadings _ in hasTarget ? client.MonitorAsync(Monitored, new EcuAddress(0x7E0), TimeSpan.FromHours(1), source.Token) : client.MonitorAsync(Monitored, TimeSpan.FromHours(1), source.Token))
                    source.CancelAfter(50);
            });
        }

        // During a request.
        adapter.Hold("010C0D");
        using (CancellationTokenSource source = new(50))
        {
            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await foreach (ObdReadings _ in client.MonitorAsync(Monitored).WithCancellation(source.Token))
                    Assert.Fail("There is no answer.");
            });
        }

        await client.DisposeAsync();
        Assert.AreEqual("ATPC", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_with_the_connection()
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await ObdClient.ConnectAsync(adapter);
        ObdException error = await Assert.ThrowsExactlyAsync<ObdException>(async () =>
        {
            await foreach (ObdReadings _ in client.MonitorAsync(Monitored))
                adapter.Disconnect();
        });

        Assert.AreEqual(ObdError.ConnectionLost, error.Error);
        await client.DisposeAsync();

        client = await ObdClient.ConnectAsync(CreateAdapter());
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () =>
        {
            await foreach (ObdReadings _ in client.MonitorAsync(Monitored))
                await client.DisposeAsync();
        });
    }

    #endregion

    #region Methods - ObdMonitor

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Raises_a_last_event_if_the_connection_is_lost()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<(bool IsRunning, ObdError? Error)> events = [];
        monitor.Updated += (sender, readings) =>
        {
            Assert.AreSame(monitor, sender);
            events.Add((monitor.IsRunning, readings.Exception?.Error));
            adapter.Disconnect();
        };

        Assert.IsFalse(monitor.IsRunning);
        monitor.Start();

        Assert.AreEqual((true, null), Next(events));
        Assert.AreEqual((false, ObdError.ConnectionLost), Next(events));
        Assert.IsFalse(events.TryTake(out _, 100));
        Assert.IsFalse(monitor.IsRunning);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Ends_without_an_event_if_the_client_is_disposed()
    {
        ObdClient client = ObdClient.Connect(CreateAdapter());
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<ObdReadings> events = [];
        monitor.Updated += (_, readings) => events.Add(readings);
        monitor.Start();
        Next(events);

        client.Dispose();
        Assert.IsTrue(SpinWait.SpinUntil(() => !monitor.IsRunning, Patience));
        Assert.IsTrue(events.All(x => x.Exception == null));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Can_be_stopped_and_started_again()
    {
        using ObdClient client = ObdClient.Connect(CreateAdapter());
        ObdMonitor monitor = new(client, Monitored, TimeSpan.FromHours(1));
        using BlockingCollection<ObdReadings> events = [];
        monitor.Updated += (_, readings) => events.Add(readings);

        // Would take hours if stopping didn't end the break.
        for (int i = 0; i < 3; i++)
        {
            monitor.Start();
            monitor.Start();
            Next(events);
            Assert.IsTrue(monitor.IsRunning);

            // Changes nothing, because it is already running.
            monitor.Start();
            Assert.IsFalse(events.TryTake(out _, 50));

            monitor.Stop();
            monitor.Stop();
            Assert.IsFalse(monitor.IsRunning);
        }

        monitor.Start();
        Next(events);
        monitor.Dispose();
        monitor.Dispose();
        Assert.IsFalse(monitor.IsRunning);
        Assert.ThrowsExactly<ObjectDisposedException>(monitor.Start);

        // The client doesn't belong to the monitor.
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Raises_one_event_at_a_time_even_if_it_is_restarted()
    {
        using ObdClient client = ObdClient.Connect(CreateAdapter());
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<int> events = [];
        using ManualResetEventSlim next = new();
        int active = 0;
        monitor.Updated += (_, _) =>
        {
            events.Add(Interlocked.Increment(ref active));
            next.Wait(Patience);
            Interlocked.Decrement(ref active);
        };

        monitor.Start();
        Assert.AreEqual(1, Next(events));

        // The handler is still busy, which must not block this thread.
        monitor.Stop();
        monitor.Start();
        Assert.IsFalse(events.TryTake(out _, 100));

        next.Set();
        for (int i = 0; i < 3; i++)
            Assert.AreEqual(1, Next(events));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Can_be_stopped_by_the_event()
    {
        using ObdClient client = ObdClient.Connect(CreateAdapter());
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<ObdReadings> events = [];
        monitor.Updated += (_, readings) =>
        {
            monitor.Stop();
            events.Add(readings);
        };

        monitor.Start();
        Next(events);
        Assert.IsFalse(events.TryTake(out _, 100));

        monitor.Start();
        Next(events);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Ignores_the_result_if_it_was_stopped_during_a_request()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        client.GetSupportedPids();
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(100);
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<ObdReadings> events = [];
        monitor.Updated += (_, readings) => events.Add(readings);

        monitor.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => adapter.Commands[^1] == "010C0D", Patience));
        monitor.Stop();

        Assert.IsFalse(events.TryTake(out _, 300));
        Assert.AreEqual("010C0D", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Survives_handlers_that_throw()
    {
        TestLogger logger = new();
        using ObdClient client = ObdClient.Connect(CreateAdapter(), new ObdClientOptions { Logger = logger });
        using ObdMonitor monitor = new(client, Monitored);
        using BlockingCollection<ObdReadings> events = [];
        InvalidOperationException error = new("Broken");
        monitor.Updated += (_, _) => throw error;
        monitor.Updated += (_, readings) => events.Add(readings);

        monitor.Start();
        for (int i = 0; i < 3; i++)
            Assert.IsNull(Next(events).Exception);

        Assert.IsGreaterThanOrEqualTo(3, logger.Errors.Count);
        Assert.IsTrue(logger.Errors.All(x => x == error));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedEcu ecu = new(0x7E8);
        ecu.Values[0x05] = [0x50];
        ecu.Values[0x0C] = [0x17, 0xB8];
        ecu.Values[0x0D] = [0x32];

        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(ecu);
        return adapter;
    }

    private static IAsyncEnumerable<ObdReadings> Monitor(ObdClient client, bool isAsync, Pid[] pids, TimeSpan interval = default, EcuAddress? target = null)
        => !isAsync ? MonitorWithEvents(client, pids, interval, target) : target == null ? client.MonitorAsync(pids, interval) : client.MonitorAsync(pids, target, interval);

    // The handler waits until the values are used, so both kinds can be tested in the same way.
    private static async IAsyncEnumerable<ObdReadings> MonitorWithEvents(ObdClient client, Pid[] pids, TimeSpan interval, EcuAddress? target,
                                                                          [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using SemaphoreSlim available = new(0);
        ConcurrentQueue<ObdReadings> events = new();
        using ObdMonitor monitor = target == null ? new ObdMonitor(client, pids, interval) : new ObdMonitor(client, pids, target, interval);
        monitor.Updated += (_, readings) =>
        {
            events.Enqueue(readings);
            available.Release();
        };

        monitor.Start();
        while (true)
        {
            await available.WaitAsync(cancellationToken);
            Assert.IsTrue(events.TryDequeue(out ObdReadings? readings));
            yield return readings;
        }
    }

    private static async Task<List<ObdReadings>> Take(int count, IAsyncEnumerable<ObdReadings> source)
    {
        List<ObdReadings> result = [];
        await foreach (ObdReadings readings in source)
        {
            result.Add(readings);
            if (result.Count == count)
                break;
        }

        return result;
    }

    private static T Next<T>(BlockingCollection<T> events)
    {
        Assert.IsTrue(events.TryTake(out T? result, Patience));
        return result!;
    }

    #endregion

    #region Classes

    private sealed class TestLogger : ILogger
    {
        public ConcurrentQueue<Exception?> Errors { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name == "HandlerFailed")
                Errors.Enqueue(exception);
        }
    }

    #endregion
}