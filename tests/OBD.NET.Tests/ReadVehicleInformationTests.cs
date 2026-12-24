using System;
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

namespace OBD.NET.Tests;

[TestClass]
public class ReadVehicleInformationTests
{
    #region Constants

    private const int Timeout = 20_000;

    // This is the example of the ELM327 datasheet, not a real car.
    private const string Vin = "1D4GP00R55B123456";
    private static readonly string[] VinLines = ["10 14 49 02 01 31 44 34", "21 47 50 30 30 52 35 35", "22 42 31 32 33 34 35 36"];
    private static readonly string[] EmptyVinLines = ["10 14 49 02 01 00 00 00", "21 00 00 00 00 00 00 00", "22 00 00 00 00 00 00 00"];
    private static readonly string[] OldVinMessages = ["49 02 01 00 00 00 31", "49 02 02 44 34 47 50", "49 02 03 30 30 52 35", "49 02 04 35 42 31 32", "49 02 05 33 34 35 36"];

    #endregion

    #region Methods - VIN

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_vin(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0902", AddEcu("7E8", VinLines));
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        Assert.AreEqual(Vin, await ReadVin(client, isAsync));
        Assert.AreEqual("0902", string.Join(' ', adapter.Commands.Skip(count)));
        Assert.AreEqual(Vin, client.Query(VehicleInformation.Vin).Value);
    }

    [TestMethod]
    [DataRow("1", "48 6B 10", true)]
    [DataRow("2", "48 6B 10", true)]
    [DataRow("3", "48 6B 10", false)]
    [DataRow("4", "87 F1 10", false)]
    [DataRow("5", "87 F1 10", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Supports_older_protocols(string protocol, string header, bool isJ1850)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", MessageChecksum.Add($"{header.Replace("87", "86", StringComparison.Ordinal)} 41 00 BE 3E B8 10", isJ1850));
        string[] lines = [.. OldVinMessages.Select(x => MessageChecksum.Add($"{header} {x}", isJ1850))];
        adapter.Respond("0902", lines);
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual(Vin, await client.ReadVinAsync());

        // A missing part must not lead to a shorter VIN.
        for (int i = 0; i < lines.Length; i++)
        {
            adapter.Respond("0902", [.. lines.Where((_, index) => index != i)]);
            await AssertFails(ObdError.DataError, client, true);
        }
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_first_ecu_that_knows_the_vin()
    {
        SimulatedAdapter adapter = CreateAdapter();
        string[] other = [.. VinLines.Select(x => x.Replace("36", "39", StringComparison.Ordinal))];
        await using ObdClient client = await Connect(adapter, true);

        adapter.Respond("0902", [.. AddEcu("7E9", VinLines), .. AddEcu("7E8", EmptyVinLines)]);
        Assert.AreEqual(Vin, await client.ReadVinAsync());

        adapter.Respond("0902", [.. AddEcu("7E9", other), .. AddEcu("7E8", VinLines)]);
        Assert.AreEqual(Vin, await client.ReadVinAsync());

        adapter.Respond("0902", ["7EA 03 7F 09 12", .. AddEcu("7E9", VinLines)]);
        Assert.AreEqual(Vin, await client.ReadVinAsync());

        adapter.Respond("0902", AddEcu("7E8", EmptyVinLines));
        Assert.AreEqual(string.Empty, await client.ReadVinAsync());
    }

    [TestMethod]
    [DataRow("NO DATA", ObdError.NoData)]
    [DataRow("7E8 03 7F 09 11", ObdError.Rejected)]
    [DataRow("7E8 10 14 49 02 01 31 44 34|7E8 22 42 31 32 33 34 35 36", ObdError.DataError)]
    [DataRow("7E8 06 49 02 01 31 44 34", ObdError.DataError)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_why_there_is_no_vin(string answer, ObdError error)
    {
        foreach (bool isAsync in new[] { false, true })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.Respond("0902", answer.Split('|'));
            await using ObdClient client = await Connect(adapter, isAsync);

            await AssertFails(error, client, isAsync);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled_and_disposed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        await Assert.ThrowsAsync<OperationCanceledException>(() => ReadVin(client, isAsync, new CancellationToken(true)));
        Assert.HasCount(count, adapter.Commands);

        await client.DisposeAsync();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => ReadVin(client, isAsync));
    }

    // Only asynchronous writes are delayed by the simulator.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_asynchronous_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0902", AddEcu("7E8", VinLines));
        await using ObdClient client = await Connect(adapter, true);
        adapter.WriteDelay = TimeSpan.FromMilliseconds(300);

        Stopwatch time = Stopwatch.StartNew();
        await client.ReadVinAsync();

        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(200), time.Elapsed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_vin_out_of_the_log_and_the_metrics()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0902", AddEcu("7E8", VinLines));
        TestLogger logger = new(LogLevel.Debug);
        using TestMetrics metrics = new();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter, new ObdClientOptions { Logger = logger, Metrics = metrics.Metrics });
        metrics.Clear();

        Assert.AreEqual(Vin, await client.ReadVinAsync());
        adapter.Respond("0902", "NO DATA");
        await AssertFails(ObdError.NoData, client, true);

        Assert.AreEqual("obd.operation.name=ReadVin|obd.operation.name=ReadVin error.type=NoData", metrics.GetTags("obd.client.operations"));
        foreach (string secret in new[] { Vin, Vin[^6..], "31 44 34", "314434" })
            Assert.IsFalse(logger.Entries.Any(x => x.Message.Contains(secret, StringComparison.OrdinalIgnoreCase)));
    }

    #endregion

    #region Methods - Other information

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_information_of_all_ecus()
    {
        // The example of the datasheet, in which the lines of two ECUs are mixed. The last byte only fills the frame.
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0904", "7E8 10 13 49 04 01 35 36 30", "7E8 21 32 38 39 34 39 41 43", "7E9 10 13 49 04 01 35 36 30", "7E8 22 00 00 00 00 00 00 31", "7E9 21 32 38 39 35 34 41 43", "7E9 22 00 00 00 00 00 00 00");
        adapter.Respond("0906", "7E8 07 49 06 01 17 91 BC 82", "7E9 07 49 06 01 00 00 12 34");
        await using ObdClient client = await Connect(adapter, true);

        IReadOnlyList<Reading<IReadOnlyList<string>>> ids = await client.QueryAllAsync(VehicleInformation.CalibrationIds);
        Assert.AreEqual("7E8:56028949AC 7E9:56028954AC", string.Join(' ', ids.Select(x => $"{x.Ecu:X}:{string.Join(',', x.Value)}")));

        IReadOnlyList<Reading<IReadOnlyList<uint>>> numbers = await client.QueryAllAsync(VehicleInformation.CalibrationVerificationNumbers);
        Assert.AreEqual("7E8:1791BC82 7E9:00001234", string.Join(' ', numbers.Select(x => $"{x.Ecu:X}:{string.Join(',', x.Value.Select(y => $"{y:X8}"))}")));

        Assert.IsNull(await client.TryQueryAsync(VehicleInformation.EcuName));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_numbers_of_the_standard()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        foreach (ObdCommand command in new ObdCommand[]
                 {
                     VehicleInformation.Vin, VehicleInformation.CalibrationIds, VehicleInformation.CalibrationVerificationNumbers,
                     VehicleInformation.GasolineInUsePerformance, VehicleInformation.EcuName, VehicleInformation.DieselInUsePerformance
                 })
            Assert.IsNull(await client.TryQueryAsync(command));

        Assert.AreEqual("0902 0904 0906 0908 090A 090B", string.Join(' ', adapter.Commands.Skip(count)));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        return adapter;
    }

    private static string[] AddEcu(string ecu, string[] lines) => [.. lines.Select(x => $"{ecu} {x}")];

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync) => isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter);

    private static async Task<string> ReadVin(ObdClient client, bool isAsync, CancellationToken cancellationToken = default)
        => isAsync ? await client.ReadVinAsync(cancellationToken) : client.ReadVin(cancellationToken);

    private static async Task AssertFails(ObdError error, ObdClient client, bool isAsync)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(() => ReadVin(client, isAsync))).Error);

    #endregion
}