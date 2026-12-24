using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Values;

namespace OBD.NET.Tests;

[TestClass]
public class ReadTroubleCodesTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_each_kind_of_all_ecus(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("03", "7E9 04 43 01 D0 16", "7E8 10 08 43 03 01 33 11 31", "7E8 21 01 00 00 00 00 00 00");
        adapter.Respond("07", "7E8 06 47 02 04 20 01 33", "7E9 02 47 00");
        adapter.Respond("0A", "7E8 04 4A 01 04 20");
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        Assert.AreEqual("7E8:P0133 7E8:P1131 7E8:P0100 7E9:U1016", await Read(client, TroubleCodeKind.Stored, isAsync));
        Assert.AreEqual("7E8:P0420 7E8:P0133", await Read(client, TroubleCodeKind.Pending, isAsync));
        Assert.AreEqual("7E8:P0420", await Read(client, TroubleCodeKind.Permanent, isAsync));
        Assert.AreEqual("7E8:P0133 7E8:P1131 7E8:P0100 7E9:U1016", Format(isAsync ? await client.ReadTroubleCodesAsync() : client.ReadTroubleCodes()));
        Assert.AreEqual("03 07 0A 03", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_nothing_if_there_are_no_codes(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        foreach ((string request, string answer) in new[] { ("03", "43"), ("07", "47"), ("0A", "4A") })
            adapter.Respond(request, $"7E8 02 {answer} 00", $"7E9 02 {answer} 00");

        await using ObdClient client = await Connect(adapter, isAsync);
        foreach (TroubleCodeKind kind in Enum.GetValues<TroubleCodeKind>())
            Assert.AreEqual(string.Empty, await Read(client, kind, isAsync));
    }

    // With the older protocols there are up to three codes in a message, and an ECU sends as many messages as it needs.
    [TestMethod]
    [DataRow("1", "48 6B 10", true)]
    [DataRow("2", "48 6B 10", true)]
    [DataRow("3", "48 6B 10", false)]
    [DataRow("4", "87 F1 10", false)]
    [DataRow("5", "87 F1 10", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Supports_older_protocols(string protocol, string header, bool isJ1850)
    {
        SimulatedAdapter adapter = CreateOldAdapter(protocol, header, isJ1850);
        adapter.Respond("03", AddChecksum($"{header} 43 01 33 11 31 D0 16", isJ1850), AddChecksum($"{header[..6]}18 43 04 20 00 00 00 00", isJ1850), AddChecksum($"{header} 43 01 00 00 00 00 00", isJ1850));
        adapter.Respond("07", AddChecksum($"{header} 47 00 00 00 00 00 00", isJ1850));
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("10:P0133 10:P1131 10:U1016 10:P0100 18:P0420", await Read(client, TroubleCodeKind.Stored, true));
        Assert.AreEqual(string.Empty, await Read(client, TroubleCodeKind.Pending, true));
    }

    #endregion

    #region Methods - No answer

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lets_older_cars_confirm_that_there_are_no_codes(bool isAsync)
    {
        SimulatedAdapter adapter = CreateOldAdapter("3", "48 6B 10", false);
        adapter.Respond("0101", AddChecksum("48 6B 10 41 01 00 07 65 04", false), AddChecksum("48 6B 18 41 01 00 00 00 00", false));
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        Assert.AreEqual(string.Empty, await Read(client, TroubleCodeKind.Stored, isAsync));
        Assert.AreEqual(string.Empty, await Read(client, TroubleCodeKind.Pending, isAsync));
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Permanent, isAsync);
        Assert.AreEqual("03 0101 07 0101 0A", GetCommands(adapter, count));

        // One ECU has a code, but none of them has sent it.
        adapter.Respond("0101", AddChecksum("48 6B 10 41 01 00 07 65 04", false), AddChecksum("48 6B 18 41 01 81 00 00 00", false));
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Stored, isAsync);
        Assert.AreEqual(string.Empty, await Read(client, TroubleCodeKind.Pending, isAsync));

        // The ignition is off.
        adapter.Respond("0101", "NO DATA");
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Stored, isAsync);
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Pending, isAsync);

        // Nobody knows if the damaged answer contains a code.
        adapter.Respond("0101", AddChecksum("48 6B 10 41 01 00 07 65 04", false), "48 6B 18 41 01 81 00 00 00 00");
        await AssertFails(ObdError.DataError, client, TroubleCodeKind.Stored, isAsync);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_missing_lists_from_empty_ones()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0101", "7E8 06 41 01 00 07 65 04");
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual(string.Empty, await Read(client, TroubleCodeKind.Stored, true));
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Pending, true);
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Permanent, true);

        adapter.Respond("0A", "7E8 03 7F 0A 11");
        await AssertFails(ObdError.Rejected, client, TroubleCodeKind.Permanent, true);
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow("7E8 04 43 01 01 33|7E9 06 43 02 01", ObdError.DataError, DisplayName = "Damaged line")]
    [DataRow("7E8 04 43 01 01 33|7E9 10 08 43 03 01 33 11 31", ObdError.DataError, DisplayName = "Missing frame")]
    [DataRow("7E8 04 43 01 01 33|7E9 04 43 02 01 33", ObdError.DataError, DisplayName = "Wrong number")]
    [DataRow("7E8 04 43 01 01 33|7E9 01 43", ObdError.DataError, DisplayName = "No number")]
    [DataRow("7E8 04 43 01 01 33|7E9 03 7F 03 22", ObdError.Rejected, DisplayName = "Rejected by one ECU")]
    [DataRow("7E8 04 43 01 01 33|7E9 03 7F 03 78", ObdError.Rejected, DisplayName = "Announced, but never sent")]
    [DataRow("7E8 04 43 01 01 33|SOMETHING", ObdError.UnexpectedResponse, DisplayName = "Unknown text")]
    [DataRow("7E8 03 41 0D 32", ObdError.UnexpectedResponse, DisplayName = "Other answer")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Never_leaves_out_codes(string answer, ObdError error)
    {
        foreach (bool isAsync in new[] { false, true })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.Respond("03", answer.Split('|'));
            await using ObdClient client = await Connect(adapter, isAsync);

            await AssertFails(error, client, TroubleCodeKind.Stored, isAsync);
            Assert.AreEqual(2, adapter.Commands.Count(x => x == "03"));

            // A single problem is not a reason to fail.
            adapter.Respond("03", "7E8 04 43 01 01 33", "7E9 04 43 01 D0 16");
            adapter.RespondOnce("03", answer.Split('|'));
            Assert.AreEqual("7E8:P0133 7E9:U1016", await Read(client, TroubleCodeKind.Stored, isAsync));
        }
    }

    [TestMethod]
    [DataRow("7E8 04 43 01 01 33|7E9 03 7F 03 11", DisplayName = "Service not supported")]
    [DataRow("7E9 03 7F 03 12|7E8 04 43 01 01 33", DisplayName = "Function not supported")]
    [DataRow("7E8 03 7F 03 78|7E8 04 43 01 01 33", DisplayName = "Needed more time")]
    [DataRow("7E8 03 7F 03 21|7E8 04 43 01 01 33", DisplayName = "Was busy first")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_harmless_rejections(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("03", answer.Split('|'));
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("7E8:P0133", await Read(client, TroubleCodeKind.Stored, true));
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "03"));
    }

    [TestMethod]
    [DataRow("CAN ERROR", ObdError.BusError)]
    [DataRow("BUFFER FULL", ObdError.BufferFull)]
    [DataRow("7E8 04 43 01 01 33|BUFFER FULL", ObdError.BufferFull)]
    [DataRow("7E8 04 43 01 01 33|NO DATA", ObdError.NoData)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_ask_again_after_other_problems(string answer, ObdError error)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("03", answer.Split('|'));
        await using ObdClient client = await Connect(adapter, true);

        await AssertFails(error, client, TroubleCodeKind.Stored, true);
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "03"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Checks_arguments_and_state(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => Read(client, (TroubleCodeKind)3, isAsync));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Read(client, TroubleCodeKind.Stored, isAsync, new CancellationToken(true)));
        Assert.AreEqual(string.Empty, GetCommands(adapter, count));

        await client.DisposeAsync();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => Read(client, TroubleCodeKind.Stored, isAsync));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Allows_other_requests_after_a_problem()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("03", "7E8 04 43 02 01 33");
        adapter.Respond("07", "7E8 04 47 01 01 33");
        await using ObdClient client = await Connect(adapter, true);

        await AssertFails(ObdError.DataError, client, TroubleCodeKind.Stored, true);
        Assert.AreEqual("7E8:P0133", await Read(client, TroubleCodeKind.Pending, true));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_part_of_the_metrics()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("03", "7E8 02 43 00");
        using TestMetrics metrics = new();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter, new ObdClientOptions { Metrics = metrics.Metrics });
        metrics.Clear();

        await client.ReadTroubleCodesAsync();
        await AssertFails(ObdError.NoData, client, TroubleCodeKind.Permanent, true);

        Assert.AreEqual("obd.operation.name=ReadTroubleCodes|obd.operation.name=ReadTroubleCodes error.type=NoData", metrics.GetTags("obd.client.operations"));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        return adapter;
    }

    private static SimulatedAdapter CreateOldAdapter(string protocol, string header, bool isJ1850)
    {
        // The length is part of the header of KWP.
        string shortHeader = header.Replace("87", "86", StringComparison.Ordinal);

        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", AddChecksum($"{shortHeader} 41 00 BE 3E B8 10", isJ1850));
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync) => isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter);

    private static async Task<string> Read(ObdClient client, TroubleCodeKind kind, bool isAsync, CancellationToken cancellationToken = default)
        => Format(isAsync ? await client.ReadTroubleCodesAsync(kind, cancellationToken) : client.ReadTroubleCodes(kind, cancellationToken));

    private static async Task AssertFails(ObdError error, ObdClient client, TroubleCodeKind kind, bool isAsync)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(() => Read(client, kind, isAsync))).Error);

    private static string Format(IEnumerable<Reading<TroubleCode>> codes) => string.Join(' ', codes.Select(x => $"{x.Ecu:X}:{x.Value}"));

    private static string GetCommands(SimulatedAdapter adapter, int skippedCount) => string.Join(' ', adapter.Commands.Skip(skippedCount));

    private static string AddChecksum(string message, bool isJ1850) => MessageChecksum.Add(message, isJ1850);

    #endregion
}