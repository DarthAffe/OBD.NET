using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Values;

namespace OBD.NET.Tests;

[TestClass]
public class ReadTestResultsTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods - CAN

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_results_of_all_ecus(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        IReadOnlyList<Reading<OnBoardTestResult>> results = await Read(client, isAsync);

        AssertResults(
            """
            7E8 Oxygen sensor bank 1 sensor 1, minimum voltage: 0.365 V (0 to 0.45), Passed
            7E8 Oxygen sensor bank 1 sensor 1, rich to lean switch time: 0.12 s (0 to 0.1), Failed
            7E8 Oxygen sensor bank 1 sensor 2, test 80: 5 (1 to 10), Passed
            7E8 Catalyst bank 1, test 84: 0 (0 to 0), Unknown
            7E9 Oxygen sensor bank 1 sensor 2, test 81: 6 (1 to 10), Passed
            """, results);

        // Service 05 doesn't exist for CAN.
        Assert.AreEqual("0600 0620 0601 0602 0621", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_recorded_answers_of_a_car()
    {
        // From a Subaru: https://diag.net/discussion/sngvfaza3git0ujsg1mzdkpkri
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0600", "7E8 06 46 00 00 00 00 01");
        adapter.Respond("0620", "7E8 06 46 20 00 00 00 08");
        adapter.Respond("063D", "7E8 10 0A 46 3D 98 FE 00 69", "7E8 21 80 00 0D 8A 00 00 00");
        await using ObdClient client = await Connect(adapter, true);

        AssertResults("7E8 Purge flow, test 98: 26.25 Pa (-8192 to 866.5), Passed", await client.ReadTestResultsAsync());
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_nothing_if_there_are_no_tests()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0600", "7E8 06 46 00 00 00 00 00");
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        Assert.IsEmpty(await client.ReadTestResultsAsync());
        Assert.AreEqual("0600", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow("NO DATA")]
    [DataRow("7E8 03 7F 06 12")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Leaves_out_tests_without_a_result(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0601", answer);
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        Assert.AreEqual("02 21 02", string.Join(' ', (await client.ReadTestResultsAsync()).Select(x => $"{x.Value.MonitorId:X2}")));

        // They are requested twice, and at the end the client checks if the car still answers.
        Assert.StartsWith("0600 0620 0601 0601 0602 0621 0100", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Leaves_out_lists_without_an_answer()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0620", "NO DATA");
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        Assert.HasCount(4, await client.ReadTestResultsAsync());
        Assert.StartsWith("0600 0620 0620 0601 0602 0100", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Repeats_a_request_if_an_ecu_is_missing()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce("0602", Split("7E8", "46 02 80 01 00 05 00 01 00 0A"));
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        Assert.HasCount(5, await client.ReadTestResultsAsync());
        Assert.AreEqual("0600 0620 0601 0602 0602 0621", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_ecus_that_have_not_listed_the_test()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0621", [.. Split("7E8", "46 21 84 24 00 00 00 00 00 00"), .. Split("7E9", "46 21 84 24 00 00 00 00 00 00")]);
        await using ObdClient client = await Connect(adapter, true);

        Assert.HasCount(1, (await client.ReadTestResultsAsync()).Where(x => x.Value.MonitorId == 0x21).ToList());
    }

    #endregion

    #region Methods - Older cars

    [TestMethod]
    [DataRow("2", "48 6B", true)]
    [DataRow("3", "48 6B", false)]
    [DataRow("5", "87 F1", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_results_of_older_cars(string protocol, string header, bool isJ1850)
    {
        // The length is part of the header of KWP.
        string Create(string ecu, string message) => MessageChecksum.Add($"{header.Replace("87", $"8{(message.Length + 1) / 3}", StringComparison.Ordinal)} {ecu} {message}", isJ1850);

        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", Create("10", "41 00 BE 3E B8 10"));
        adapter.Respond("0113", Create("10", "41 13 11"));
        adapter.Respond("0600", Create("10", "46 00 FF 60 00 00 00"), Create("18", "46 00 FF 20 00 00 00"));
        adapter.Respond("0602", Create("10", "46 02 84 00 30 00 20"), Create("10", "46 02 04 00 30 00 40"), Create("10", "46 02 16 00 32 00 20"));
        adapter.Respond("0603", Create("18", "46 03 05 00 07 00 09"), Create("10", "46 03 05 00 08 00 09"));
        adapter.Respond("050001", Create("10", "45 00 01 88 00 00 00"));
        adapter.Respond("050010", Create("10", "45 00 10 80 00 00 00"));
        adapter.Respond("050101", Create("10", "45 01 01 5A"));
        adapter.Respond("050501", Create("10", "45 05 01 12 00 19"));
        adapter.Respond("050110", Create("10", "45 01 10 50"));
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        IReadOnlyList<Reading<OnBoardTestResult>> results = await client.ReadTestResultsAsync();

        AssertResults(
            """
            10 Test 02, component 04: 48 (32 to 64), Passed
            10 Test 02, component 16: 50 (at most 32), Failed
            10 Test 03, component 05: 8 (at most 9), Passed
            10 Oxygen sensor bank 1 sensor 1, rich to lean threshold voltage: 0.45 V, Unknown
            10 Oxygen sensor bank 1 sensor 1, rich to lean switch time: 0.072 s (0 to 0.1), Passed
            10 Oxygen sensor bank 2 sensor 1, rich to lean threshold voltage: 0.4 V, Unknown
            18 Test 03, component 05: 7 (at most 9), Passed
            """, results);
        Assert.AreEqual("0600 0602 0603 0113 050001 050101 050501 050010 050110", GetCommands(adapter, count).Replace("01131", "0113", StringComparison.Ordinal));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_only_the_oxygen_sensors_if_there_is_nothing_else()
    {
        // This car has PID 1D, so the bits belong to four banks with two sensors each.
        SimulatedAdapter adapter = new() { ProtocolNumber = "3" };
        adapter.Respond("0100", MessageChecksum.Add("48 6B 10 41 00 BE 3E 98 18", false));
        adapter.Respond("011D", MessageChecksum.Add("48 6B 10 41 1D 86", false));
        foreach (string sensor in new[] { "02", "04", "80" })
        {
            adapter.Respond($"0500{sensor}", MessageChecksum.Add($"48 6B 10 45 00 {sensor} 80 00 00 00", false));
            adapter.Respond($"0501{sensor}", MessageChecksum.Add($"48 6B 10 45 01 {sensor} 5A", false));
        }

        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("02 05 0E", string.Join(' ', (await client.ReadTestResultsAsync()).Select(x => $"{x.Value.MonitorId:X2}")));

        // Not every sensor is tested.
        adapter.Respond("050004", "NO DATA");
        int count = adapter.Commands.Count;
        Assert.AreEqual("02 0E", string.Join(' ', (await client.ReadTestResultsAsync()).Select(x => $"{x.Value.MonitorId:X2}")));
        Assert.Contains("0100", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_an_older_car_has_no_lists()
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = "3" };
        adapter.Respond("0100", MessageChecksum.Add("48 6B 10 41 00 BE 3E B8 10", false));
        adapter.Respond("0113", MessageChecksum.Add("48 6B 10 41 13 03", false));
        await using ObdClient client = await Connect(adapter, true);

        await AssertFails(ObdError.NoData, client, true);

        // This one doesn't tell which oxygen sensors it has.
        SimulatedAdapter other = new() { ProtocolNumber = "3" };
        other.Respond("0100", MessageChecksum.Add("48 6B 10 41 00 98 18 00 00", false));
        await using ObdClient otherClient = await Connect(other, true);

        await AssertFails(ObdError.NoData, otherClient, true);
    }

    #endregion

    #region Methods - Errors

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_car_does_not_support_it(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0600", "NO DATA");
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        await AssertFails(ObdError.NoData, client, isAsync);
        Assert.AreEqual("0600", GetCommands(adapter, count));

        adapter.Respond("0600", "7E8 03 7F 06 11");
        await AssertFails(ObdError.Rejected, client, isAsync);
    }

    [TestMethod]
    [DataRow("0600", "7E8 06 46 00 C0 00 00")]
    [DataRow("0600", "7E8 05 46 00 C0 00 00")]
    [DataRow("0601", "7E8 10 13 46 01 07 0B 01 6D")]
    [DataRow("0601", "7E8 07 46 01 07 0B 01 6D 00")]
    [DataRow("0602", "BUFFER FULL")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_an_answer_is_damaged(string command, string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond(command, answer);
        await using ObdClient client = await Connect(adapter, true);

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.ReadTestResultsAsync());

        Assert.AreEqual(answer == "BUFFER FULL" ? ObdError.BufferFull : ObdError.DataError, exception.Error);
    }

    [TestMethod]
    [DataRow("0600", "7E8 06 46 00 C0 00 00")]
    [DataRow("0600", "7E8 03 7F 06 21")]
    [DataRow("0601", "7E8 10 13 46 01 07 0B 01 6D")]
    [DataRow("0601", "BUFFER FULL")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Repeats_a_request_after_a_single_error(string command, string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce(command, answer);
        await using ObdClient client = await Connect(adapter, true);

        Assert.HasCount(5, await client.ReadTestResultsAsync());
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_one_of_several_ecus_sends_a_damaged_answer()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0602", [.. Split("7E8", "46 02 80 01 00 05 00 01 00 0A"), "7E9 10 0A 46 02 81 01 00 06"]);
        await using ObdClient client = await Connect(adapter, true);

        await AssertFails(ObdError.DataError, client, true);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_one_of_several_lists_is_damaged()
    {
        // Otherwise nobody would know that the results of this ECU are missing.
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0600", "7E8 06 46 00 C0 00 00 01", "7E9 06 46 00 40 00");
        await using ObdClient client = await Connect(adapter, true);

        await AssertFails(ObdError.DataError, client, true);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_connection_to_the_car_is_lost()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        adapter.RespondOnce("0602", "CAN ERROR");
        await AssertFails(ObdError.BusError, client, true);

        // The ignition is turned off while reading. Without the check at the end, this would only look like missing results.
        adapter.AnswerDelay = () =>
        {
            foreach (string command in new[] { "0100", "0602", "0621" })
                adapter.Respond(command, "NO DATA");

            return TimeSpan.Zero;
        };
        await AssertFails(ObdError.NoData, client, true);
    }

    #endregion

    #region Methods - Behaviour

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lets_other_queries_run_in_between()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("010D", "7E8 03 41 0D 21");
        await using ObdClient client = await Connect(adapter, true);
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(20);

        Task<IReadOnlyList<Reading<OnBoardTestResult>>> task = client.ReadTestResultsAsync();
        Assert.AreEqual(33, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);

        Assert.HasCount(5, await task);
        Assert.IsLessThan(adapter.Commands.Count - 2, adapter.Commands.ToList().IndexOf("010D"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_asynchronous_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        // This only affects asynchronous writes.
        adapter.WriteDelay = TimeSpan.FromMilliseconds(100);
        Stopwatch time = Stopwatch.StartNew();
        await client.ReadTestResultsAsync();
        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(450), time.Elapsed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);
        adapter.Hold("0602");
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAsync<OperationCanceledException>(() => Read(client, isAsync, cancellation.Token));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_measured_as_one_operation()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using TestMetrics metrics = new();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter, new ObdClientOptions { Metrics = metrics.Metrics });
        metrics.Clear();

        await client.ReadTestResultsAsync();
        adapter.Respond("0600", "NO DATA");
        await AssertFails(ObdError.NoData, client, true);

        Assert.AreEqual("obd.operation.name=ReadTestResults|obd.operation.name=ReadTestResults error.type=NoData", metrics.GetTags("obd.client.operations"));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12", "7E9 06 41 00 80 00 00 00");
        adapter.Respond("0600", "7E9 06 46 00 40 00 00 00", "7E8 06 46 00 C0 00 00 01");
        adapter.Respond("0620", "7E8 06 46 20 80 00 00 00");
        adapter.Respond("0601", Split("7E8", "46 01 07 0B 01 6D 00 00 01 C2 01 05 10 00 78 00 00 00 64"));
        adapter.Respond("0602", [.. Split("7E9", "46 02 81 01 00 06 00 01 00 0A"), .. Split("7E8", "46 02 80 01 00 05 00 01 00 0A")]);
        adapter.Respond("0621", Split("7E8", "46 21 84 24 00 00 00 00 00 00"));
        return adapter;
    }

    // Splits a message that is too long for a single CAN frame.
    private static string[] Split(string ecu, string message)
    {
        string[] bytes = message.Split(' ');
        return
        [
            $"{ecu} 10 {bytes.Length:X2} {string.Join(' ', bytes.Take(6))}",
            .. bytes.Skip(6).Chunk(7).Select((x, i) => $"{ecu} 2{i + 1:X1} {string.Join(' ', x.Concat(Enumerable.Repeat("00", 7 - x.Length)))}")
        ];
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync) => isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter);

    private static async Task<IReadOnlyList<Reading<OnBoardTestResult>>> Read(ObdClient client, bool isAsync, CancellationToken cancellationToken = default)
        => isAsync ? await client.ReadTestResultsAsync(cancellationToken) : client.ReadTestResults(cancellationToken);

    private static void AssertResults(string expected, IReadOnlyList<Reading<OnBoardTestResult>> results)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), string.Join('\n', results.Select(x => $"{x.Ecu:X} {x.Value}")));
    }

    private static async Task AssertFails(ObdError error, ObdClient client, bool isAsync)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(() => Read(client, isAsync))).Error);

    private static string GetCommands(SimulatedAdapter adapter, int skippedCount) => string.Join(' ', adapter.Commands.Skip(skippedCount));

    #endregion
}