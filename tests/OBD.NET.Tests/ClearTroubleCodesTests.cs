using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Values;

namespace OBD.NET.Tests;

[TestClass]
public class ClearTroubleCodesTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Clears_the_codes_once(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("04", "7E8 01 44", "7E9 01 44 00 00 00 00 00 00");
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        await Clear(client, isAsync);

        Assert.AreEqual("0100 04", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow("1", "48 6B 10", true)]
    [DataRow("2", "48 6B 10", true)]
    [DataRow("3", "48 6B 10", false)]
    [DataRow("5", "81 F1 10", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Supports_older_protocols(string protocol, string header, bool isJ1850)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", MessageChecksum.Add($"{header.Replace("81", "86", StringComparison.Ordinal)} 41 00 BE 3E B8 10", isJ1850));
        adapter.Respond("04", MessageChecksum.Add($"{header} 44", isJ1850));
        await using ObdClient client = await Connect(adapter, true);

        await Clear(client, true);

        Assert.AreEqual(1, CountRequests(adapter));
    }

    // Only asynchronous writes are delayed by the simulator, and there are two of them.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_asynchronous_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.WriteDelay = TimeSpan.FromMilliseconds(300);

        Stopwatch time = Stopwatch.StartNew();
        await client.ClearTroubleCodesAsync();

        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(500), time.Elapsed);
    }

    #endregion

    #region Methods - Safety

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_nothing_without_permission()
    {
        foreach (ObdClientOptions? options in new[] { null, new ObdClientOptions(), new ObdClientOptions { AllowClearTroubleCodes = false } })
        {
            SimulatedAdapter adapter = CreateAdapter();
            await using ObdClient client = await ObdClient.ConnectAsync(adapter, options);
            int count = adapter.ReceivedCount;

            Assert.ThrowsExactly<InvalidOperationException>(() => client.ClearTroubleCodes());
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.ClearTroubleCodesAsync());

            Assert.AreEqual(count, adapter.ReceivedCount);
        }
    }

    // Queries are repeated if there is a problem, so they must never be able to do this.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Permission_does_not_include_own_commands()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.ReceivedCount;

        foreach (byte service in new byte[] { 0x04, 0x08, 0x14, 0x2E, 0x31 })
        {
            ObdCommand<int> command = new(service, [], "Test", null, _ => 0);
            Assert.ThrowsExactly<InvalidOperationException>(() => client.Query(command));
            Assert.ThrowsExactly<InvalidOperationException>(() => client.TryQuery(command, out _));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.QueryAllAsync(command));
        }

        Assert.AreEqual(count, adapter.ReceivedCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Recovers_from_an_earlier_restart_before_clearing(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);

        adapter.Restart(null);
        await Clear(client, isAsync);

        Assert.AreEqual(1, CountRequests(adapter));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_repeat_the_request_after_a_restart(bool isAsync)
    {
        foreach (string[] answer in new[] { new[] { "LV RESET" }, ["7E8 01 44", "LV RESET"], [SimulatedAdapter.Version] })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.RespondOnce("04", answer);
            await using ObdClient client = await Connect(adapter, isAsync);

            await AssertFails(ObdError.AdapterReset, client, isAsync);
            Assert.AreEqual(1, CountRequests(adapter));

            // The next request sets the adapter up again.
            Assert.IsEmpty(await client.ReadTroubleCodesAsync());
            Assert.AreEqual(1, CountRequests(adapter));
        }
    }

    [TestMethod]
    [DataRow("NO DATA", ObdError.NoData)]
    [DataRow("UNABLE TO CONNECT", ObdError.UnableToConnect)]
    [DataRow("SOMETHING", ObdError.UnexpectedResponse)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_nothing_if_the_car_does_not_respond(string answer, ObdError error)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.Respond("0100", answer);

        await AssertFails(error, client, true);

        Assert.AreEqual(0, CountRequests(adapter));
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow("7E8 03 7F 04 22", ObdError.Rejected, DisplayName = "Engine is running")]
    [DataRow("7E8 01 44|7E9 03 7F 04 22", ObdError.Rejected, DisplayName = "Rejected by one ECU")]
    [DataRow("7E8 03 7F 04 11", ObdError.Rejected, DisplayName = "Not supported")]
    [DataRow("7E8 03 7F 04 78", ObdError.Rejected, DisplayName = "Announced, but never sent")]
    [DataRow("7E8 01 44|7E9 01", ObdError.DataError, DisplayName = "Damaged line")]
    [DataRow("7E8 01 44|BUFFER FULL", ObdError.BufferFull, DisplayName = "Buffer full")]
    [DataRow("NO DATA", ObdError.NoData, DisplayName = "No answer")]
    [DataRow("7E8 02 43 00", ObdError.UnexpectedResponse, DisplayName = "Other answer")]
    [DataRow("UNABLE TO CONNECT", ObdError.UnableToConnect, DisplayName = "Car lost")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_without_asking_again(string answer, ObdError error)
    {
        foreach (bool isAsync in new[] { false, true })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.Respond("04", answer.Split('|'));
            await using ObdClient client = await Connect(adapter, isAsync);

            await AssertFails(error, client, isAsync);
            Assert.AreEqual(1, CountRequests(adapter));

            Assert.IsEmpty(await client.ReadTroubleCodesAsync());
            Assert.AreEqual(1, CountRequests(adapter));
        }
    }

    [TestMethod]
    [DataRow("7E8 01 44|7E9 03 7F 04 11", DisplayName = "Other ECU has no codes")]
    [DataRow("7E8 03 7F 04 78|7E8 01 44", DisplayName = "Needed more time")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_harmless_rejections(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("04", answer.Split('|'));
        await using ObdClient client = await Connect(adapter, true);

        await Clear(client, true);

        Assert.AreEqual(1, CountRequests(adapter));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_repeat_the_request_after_a_timeout(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("04");
        await using ObdClient client = await Connect(adapter, isAsync, new ObdClientOptions { AllowClearTroubleCodes = true, RequestTimeout = TimeSpan.FromSeconds(1) });

        await AssertFails(ObdError.Timeout, client, isAsync);
        Assert.IsEmpty(await client.ReadTroubleCodesAsync());

        Assert.AreEqual(1, CountRequests(adapter));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("04");
        await using ObdClient client = await Connect(adapter, true);

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.ClearTroubleCodesAsync(new CancellationToken(true)));
        Assert.AreEqual(0, CountRequests(adapter));

        using CancellationTokenSource source = new();
        Task clearing = client.ClearTroubleCodesAsync(source.Token);
        while (CountRequests(adapter) == 0)
            await Task.Delay(1);

        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => clearing);
        Assert.IsEmpty(await client.ReadTroubleCodesAsync());
        Assert.AreEqual(1, CountRequests(adapter));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_after_disposing(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        await client.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => Clear(client, isAsync));
        Assert.AreEqual(0, CountRequests(adapter));
    }

    #endregion

    #region Methods - Logging and metrics

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_part_of_the_log_and_the_metrics()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce("04", "7E8 03 7F 04 22");
        TestLogger logger = new(LogLevel.Information);
        using TestMetrics metrics = new();
        await using ObdClient client = await Connect(adapter, true, new ObdClientOptions { AllowClearTroubleCodes = true, Logger = logger, Metrics = metrics.Metrics });
        metrics.Clear();

        await AssertFails(ObdError.Rejected, client, true);
        await Clear(client, true);

        Assert.AreEqual("Connecting CarConnected ClearingTroubleCodes ClearingTroubleCodes TroubleCodesCleared", logger.GetEvents(LogLevel.Trace));
        Assert.AreEqual("obd.operation.name=ClearTroubleCodes error.type=Rejected|obd.operation.name=ClearTroubleCodes", metrics.GetTags("obd.client.operations"));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("03", "7E8 02 43 00");
        adapter.Respond("04", "7E8 01 44");
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync, ObdClientOptions? options = null)
    {
        options ??= new ObdClientOptions { AllowClearTroubleCodes = true };
        return isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);
    }

    private static async Task Clear(ObdClient client, bool isAsync)
    {
        if (isAsync)
            await client.ClearTroubleCodesAsync();
        else
            client.ClearTroubleCodes();
    }

    private static async Task AssertFails(ObdError error, ObdClient client, bool isAsync)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(() => Clear(client, isAsync))).Error);

    private static int CountRequests(SimulatedAdapter adapter) => adapter.Commands.Count(x => x == "04");

    private static string GetCommands(SimulatedAdapter adapter, int skippedCount) => string.Join(' ', adapter.Commands.Skip(skippedCount));

    #endregion
}