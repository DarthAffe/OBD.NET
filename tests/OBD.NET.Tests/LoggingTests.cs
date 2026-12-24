using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests;

[TestClass]
public class LoggingTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods - Connection

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_the_connection(bool isAsync)
    {
        TestLogger logger = new(LogLevel.Information);
        ObdClient client = await Connect(CreateAdapter(), logger, isAsync);
        await Query(client, Pids.VehicleSpeed, isAsync);
        await Dispose(client, isAsync);

        Assert.AreEqual("Connecting to Simulator.|The adapter is connected to the car. The protocol is Can11Bit500K.|Disconnected from Simulator.", string.Join('|', logger.Entries.Select(x => x.Message)));
        Assert.IsTrue(logger.Entries.All(x => x.Level == LogLevel.Information));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_why_connecting_failed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "UNABLE TO CONNECT");
        TestLogger logger = new(LogLevel.Information);
        ObdException error = await Assert.ThrowsExactlyAsync<ObdException>(() => Connect(adapter, logger, isAsync));

        Assert.AreEqual("Connecting ConnectingFailed Disconnected", logger.GetEvents(LogLevel.Trace));
        Assert.AreSame(error, logger.Entries[1].Exception);
        Assert.AreEqual(LogLevel.Warning, logger.Entries[1].Level);

        // The port is in use.
        await using Stream stream = adapter.Open();
        logger = new TestLogger(LogLevel.Information);
        await Assert.ThrowsExactlyAsync<IOException>(() => Connect(adapter, logger, isAsync));
        Assert.AreEqual("Connecting ConnectingFailed", logger.GetEvents(LogLevel.Trace));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Cancelling_is_not_a_failure()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        TestLogger logger = new(LogLevel.Information);
        using CancellationTokenSource source = new();
        Task<ObdClient> connecting = ObdClient.ConnectAsync(adapter, new ObdClientOptions { Logger = logger }, source.Token);
        while (!adapter.Commands.Contains("0100"))
            await Task.Delay(1);

        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => connecting);
        Assert.AreEqual("Connecting Disconnected", logger.GetEvents(LogLevel.Trace));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_a_lost_connection_once(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        TestLogger logger = new(LogLevel.Warning);
        ObdClient client = await Connect(adapter, logger, isAsync);

        Task request = Task.Run(() => Query(client, Pids.EngineSpeed, isAsync));
        while (!adapter.Commands.Contains("010C"))
            await Task.Delay(1);

        IOException error = new("Unplugged");
        adapter.Disconnect(error);

        // It has to be in the log before the app notices it, because the app could end right away.
        await Assert.ThrowsExactlyAsync<ObdException>(() => request);
        Assert.AreEqual("ConnectionLost", logger.GetEvents(LogLevel.Trace));
        Assert.AreEqual(LogLevel.Error, logger.Entries[0].Level);
        Assert.AreSame(error, logger.Entries[0].Exception);

        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineSpeed, isAsync));
        await Dispose(client, isAsync);
        Assert.HasCount(1, logger.Entries);
    }

    #endregion

    #region Methods - Recovery

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_a_timeout_and_the_recovery(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        TestLogger logger = new(LogLevel.Debug);
        ObdClientOptions options = new() { Logger = logger, RequestTimeout = TimeSpan.FromMilliseconds(300) };
        using ObdClient client = isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);

        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineSpeed, isAsync));
        Assert.MatchesRegex(@"^The adapter has not answered the command '010C' within \d{3,} ms\.$", logger.Entries.Single(x => x.Level == LogLevel.Warning).Message);

        // Interrupting is not a warning, because it also happens after cancelling.
        await Query(client, Pids.VehicleSpeed, isAsync);
        Assert.AreEqual("CommandTimedOut", logger.GetEvents(LogLevel.Warning));
        Assert.AreEqual(LogLevel.Debug, logger.Entries.Single(x => x.Event == "Interrupting").Level);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Logs_restarts_and_a_lost_car()
    {
        SimulatedAdapter adapter = CreateAdapter();
        TestLogger logger = new(LogLevel.Information);
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Logger = logger });

        adapter.Restart(null);
        client.Query(Pids.VehicleSpeed);
        Assert.AreEqual("Connecting CarConnected AdapterRestarted CarConnected", logger.GetEvents(LogLevel.Trace));
        Assert.AreEqual("AdapterRestarted", logger.GetEvents(LogLevel.Warning));

        adapter.RespondOnce("010D", "UNABLE TO CONNECT");
        Assert.ThrowsExactly<ObdException>(() => client.Query(Pids.VehicleSpeed));
        client.Query(Pids.VehicleSpeed);
        Assert.AreEqual("Connecting CarConnected AdapterRestarted CarConnected CarLost CarConnected", logger.GetEvents(LogLevel.Trace));
        Assert.AreEqual("AdapterRestarted CarLost", logger.GetEvents(LogLevel.Warning));
    }

    #endregion

    #region Methods - Commands and raw traffic

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_commands_without_data_from_the_car(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0111", "7E8 02 41 11");
        TestLogger logger = new(LogLevel.Debug);
        ObdClient client = await Connect(adapter, logger, isAsync);
        await Query(client, Pids.VehicleSpeed, isAsync);
        Assert.MatchesRegex(@"^The adapter has answered the command '010D' after \d+ ms\.$", logger.Entries[^1].Message);
        Assert.AreEqual(LogLevel.Debug, logger.Entries[^1].Level);

        // Not supported by the car, and too short.
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.EngineSpeed, isAsync));
        Assert.AreEqual($"There is no usable answer to '{Pids.EngineSpeed.Name}': NoData.", logger.Entries[^1].Message);
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.ThrottlePosition, isAsync));
        Assert.AreEqual($"There is no usable answer to '{Pids.ThrottlePosition.Name}': DataError.", logger.Entries[^1].Message);
        await Dispose(client, isAsync);

        Assert.AreEqual(1, logger.Entries.Count(x => x.Event == "Synchronizing"));
        Assert.AreEqual(adapter.Commands.Count - 1, logger.Entries.Count(x => x.Event == "CommandAnswered"));
        Assert.IsFalse(logger.Entries.Any(x => $"{x.Message} {x.Exception}".Contains("7E8", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Logs_the_raw_traffic(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.MaximumReadLength = 3;
        TestLogger logger = new(LogLevel.Trace);
        using ObdClient client = await Connect(adapter, logger, isAsync);

        int count = logger.Entries.Count;
        await Query(client, Pids.VehicleSpeed, isAsync);
        TestLogger.LogEntry[] entries = [.. logger.Entries.Skip(count)];

        Assert.AreEqual(@"Sent: 010D\r", entries[0].Message);
        Assert.AreEqual(@"7E8 03 41 0D 32\r\r>", string.Concat(entries[1..^1].Select(x => x.Message["Received: ".Length..])));
        Assert.IsTrue(entries[..^1].All(x => x.Level == LogLevel.Trace));
        Assert.AreEqual("CommandAnswered", entries[^1].Event);

        // Also what nobody has asked for.
        count = logger.Entries.Count;
        adapter.Send("?");
        while (logger.Entries.Count == count)
            await Task.Delay(1);

        Assert.AreEqual("Received: ?", logger.Entries[^1].Message);
    }

    [TestMethod]
    public void Shows_every_byte_in_one_line()
        => Assert.AreEqual(@"A ~\r\n\\\x00\x7F\xFF>", ObdLog.Escape([(byte)'A', (byte)' ', (byte)'~', 13, 10, (byte)'\\', 0, 127, 255, (byte)'>']));

    #endregion

    #region Methods - Logger

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Survives_a_broken_logger(bool isAsync, bool isCheckBroken)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, new BrokenLogger(isCheckBroken), isAsync);
        Assert.AreEqual(50, (await Query(client, Pids.VehicleSpeed, isAsync)).Value.KilometersPerHour);

        // This is logged by the thread that reads. An exception there would end the test run.
        adapter.Disconnect();
        await Assert.ThrowsExactlyAsync<ObdException>(() => Query(client, Pids.VehicleSpeed, isAsync));
        await Dispose(client, isAsync);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Allocates_nothing_if_nobody_listens(bool hasLogger)
    {
        TestLogger inner = new(LogLevel.None);
        ProtectedLogger logger = new(hasLogger ? inner : null);
        byte[] data = [.. "010D\r"u8];
        Exception exception = new IOException();

        LogEverything();
        long before = GC.GetAllocatedBytesForCurrentThread();
        LogEverything();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsEmpty(inner.Entries);

        void LogEverything()
        {
            ObdLog.Connecting(logger, "Name");
            ObdLog.CarConnected(logger, ObdProtocol.Can11Bit500K);
            ObdLog.Disconnected(logger, "Name");
            ObdLog.ConnectingFailed(logger, "Name", exception);
            ObdLog.ConnectionLost(logger, exception);
            ObdLog.CommandTimedOut(logger, data, 1000);
            ObdLog.Interrupting(logger);
            ObdLog.AdapterRestarted(logger);
            ObdLog.CarLost(logger);
            ObdLog.CommandAnswered(logger, data, 1000);
            ObdLog.RequestFailed(logger, "Name", ObdError.NoData);
            ObdLog.Synchronizing(logger);
            ObdLog.Sent(logger, data);
            ObdLog.Received(logger, data);
        }
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, ILogger logger, bool isAsync)
    {
        ObdClientOptions options = new() { Logger = logger };
        return isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);
    }

    private static async Task<Reading<T>> Query<T>(ObdClient client, Pid<T> pid, bool isAsync) => isAsync ? await client.QueryAsync(pid) : client.Query(pid);

    private static async Task Dispose(ObdClient client, bool isAsync)
    {
        if (isAsync)
            await client.DisposeAsync();
        else
            client.Dispose();
    }

    #endregion

    #region Classes

    private sealed class BrokenLogger(bool isCheckBroken) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => throw new NotSupportedException();

        public bool IsEnabled(LogLevel logLevel) => !isCheckBroken ? true : throw new NotSupportedException();

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => throw new NotSupportedException();
    }

    #endregion
}