using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests;

/// <summary>
/// Commands for a single ECU, which are mostly used for the data of the manufacturer.
/// </summary>
[TestClass]
public class TargetTests
{
    #region Constants

    private const int Timeout = 20_000;

    private static readonly EcuAddress Transmission = new(0x7E1);
    private static readonly EcuAddress Gateway = new(0x710, 0x77A);
    private static readonly EcuAddress Brakes = new(0x713, 0x77D);

    #endregion

    #region Methods - Addressing

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_only_the_target(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("221940", "7E8 04 62 19 40 01");
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        ObdCommand<byte> command = CreateCommand(Transmission);
        Assert.AreEqual(new Reading<byte>(0x5A, 0x7E9), isAsync ? await client.QueryAsync(command) : client.Query(command));
        Assert.AreEqual(new Reading<byte>(0x5A, 0x7E9), isAsync ? await client.TryQueryAsync(command) : client.TryQuery(command, out Reading<byte> value) ? value : null);
        Assert.AreEqual(new Reading<byte>(0x5A, 0x7E9), (isAsync ? await client.QueryAllAsync(command) : client.QueryAll(command)).Single());

        // Without a target it reaches all again.
        Assert.AreEqual(new Reading<byte>(0x01, 0x7E8), isAsync ? await client.QueryAsync(CreateCommand(null)) : client.Query(CreateCommand(null)));
        Assert.AreEqual(50, (isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed)).Value.KilometersPerHour);

        // The adapter is only told about changes, and how many lines to expect.
        Assert.AreEqual("ATSH7E1 221940 221940 2219401 ATSH7DF 221940 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reads_long_answers_of_unusual_addresses()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("710", "22F189", "77A 10 0B 62 F1 89 41 42 43", "77A 21 44 45 46 47 48 55 55");
        adapter.RespondTo("713", "22F189", "77D 05 62 F1 89 58 59 55 55");
        adapter.RespondTo("7E1", "22F189", "7E9 10 0B 62 F1 89 30 31 32", "7E9 21 33 34 35 36 37 55 55");
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(new Reading<string>("ABCDEFGH", 0x77A), client.Query(CreateTextCommand(Gateway)));
        Assert.AreEqual(new Reading<string>("XY", 0x77D), client.Query(CreateTextCommand(Brakes)));
        Assert.AreEqual(new Reading<string>("01234567", 0x7E9), client.Query(CreateTextCommand(Transmission)));
        Assert.AreEqual(new Reading<string>("ABCDEFGH", 0x77A), client.Query(CreateTextCommand(Gateway)));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);

        Assert.AreEqual("ATSH710 ATCRA77A ATFCSH710 ATFCSD300000 ATFCSM1 22F189 "
                      + "ATSH713 ATCRA77D ATFCSH713 ATFCSD300000 ATFCSM1 22F189 "
                      + "ATCRA ATFCSM0 ATSH7E1 22F189 "
                      + "ATSH710 ATCRA77A ATFCSH710 ATFCSD300000 ATFCSM1 22F189 "
                      + "ATCRA ATFCSM0 ATSH7DF 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow("7", 0x18DA10F1U, 0x18DAF110U, "18 DA F1 10 06 41 00 00 18 00 00", "18 DA F1 10 04 62 19 40 5A", "18 DA F1 10 03 41 0D 32", "ATSHDA10F1", "ATSHDB33F1")]
    [DataRow("9", 0x18DA10F1U, 0x18DAF110U, "18 DA F1 10 06 41 00 00 18 00 00", "18 DA F1 10 04 62 19 40 5A", "18 DA F1 10 03 41 0D 32", "ATSHDA10F1", "ATSHDB33F1")]
    [DataRow("8", 0x7E0U, 0x7E8U, "7E8 06 41 00 00 18 00 00", "7E8 04 62 19 40 5A", "7E8 03 41 0D 32", "ATSH7E0", "ATSH7DF")]
    [DataRow("1", 0xC410F1U, 0x10U, "41 6B 10 41 00 00 18 00 00", "C4 F1 10 62 19 40 5A", "41 6B 10 41 0D 32", "ATSHC410F1 ATAL", "ATSH616AF1")]
    [DataRow("2", 0x6C10F1U, 0x10U, "48 6B 10 41 00 00 18 00 00", "6C F1 10 62 19 40 5A", "48 6B 10 41 0D 32", "ATSH6C10F1 ATAL", "ATSH686AF1")]
    [DataRow("4", 0x8210F1U, 0x10U, "86 F1 10 41 00 00 18 00 00", "84 F1 10 62 19 40 5A", "83 F1 10 41 0D 32", "ATSH8210F1 ATAL", "ATSHC233F1")]
    [DataRow("5", 0x8210F1U, 0x10U, "86 F1 10 41 00 00 18 00 00", "84 F1 10 62 19 40 5A", "83 F1 10 41 0D 32", "ATSH8210F1 ATAL", "ATSHC233F1")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Supports_most_protocols(string protocol, uint request, uint response, string supported, string answer, string speed, string select, string reset)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", AddChecksum(supported, protocol));
        adapter.Respond("010D", AddChecksum(speed, protocol));
        adapter.RespondTo($"{request & 0xFFFFFF:X}", "221940", AddChecksum(answer, protocol));
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(new Reading<byte>(0x5A, response), client.Query(CreateCommand(new EcuAddress(request))));
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(50), response), client.Query(Pids.VehicleSpeed));
        Assert.AreEqual($"{select} 221940 {reset} 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    // Mostly used by cars from before CAN, but some use it there too.
    [TestMethod]
    [DataRow("5", 0x8210F1U, 0x10U, "86 F1 10 41 00 00 18 00 00", new[] { "85 F1 10 61 01 05 06 07" }, 1)]
    [DataRow("6", 0x7E0U, 0x7E8U, "7E8 06 41 00 00 18 00 00", new[] { "7E8 05 61 01 05 06 07" }, 1)]
    [DataRow("6", 0x7E0U, 0x7E8U, "7E8 06 41 00 00 18 00 00", new[] { "7E8 10 09 61 01 05 06 07 08", "7E8 21 09 0A 0B 55 55 55 55" }, 2)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_data_of_older_cars(string protocol, uint request, uint response, string supported, string[] answer, int lineCount)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", AddChecksum(supported, protocol));
        adapter.RespondTo($"{request:X}", "2101", [.. answer.Select(x => AddChecksum(x, protocol))]);
        using ObdClient client = ObdClient.Connect(adapter);
        ObdCommand<string> command = new(0x21, [0x01], "Test", null, d => Convert.ToHexString(d.Bytes), new EcuAddress(request));
        Reading<string> expected = new(lineCount == 1 ? "050607" : "05060708090A0B", response);

        // The number isn't part of the data.
        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual(expected, client.Query(command));
            Assert.AreEqual(expected, await client.QueryAsync(command));
        }

        Assert.AreEqual($"2101 2101 2101{lineCount} 2101{lineCount}", string.Join(' ', adapter.Commands.TakeLast(4)));
    }

    [TestMethod]
    [DataRow("6", 0x18DA10F1U)]
    [DataRow("7", 0x7E0U)]
    [DataRow("6", 0x6C10F1U)]
    [DataRow("2", 0x8210F1U)]
    [DataRow("4", 0x6C10F1U)]
    [DataRow("3", 0x6C10F1U)]
    [DataRow("3", 0x8210F1U)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_send_requests_the_protocol_has_no_address_for(string protocol, uint request)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", protocol switch
        {
            "6" => "7E8 06 41 00 00 18 00 00",
            "7" => "18 DA F1 10 06 41 00 00 18 00 00",
            "4" => AddChecksum("86 F1 10 41 00 00 18 00 00", protocol),
            _ => AddChecksum("48 6B 10 41 00 00 18 00 00", protocol)
        });

        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        ObdCommand<byte> command = CreateCommand(new EcuAddress(request));
        ObdException exception = Assert.ThrowsExactly<ObdException>(() => client.Query(command));
        Assert.AreEqual(ObdError.NoData, exception.Error);
        Assert.Contains($"{request:X}", exception.Message);
        Assert.IsNull(await client.TryQueryAsync(command));
        Assert.AreEqual(count, adapter.Commands.Count);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_other_ecus()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "221940", "7E8 04 62 19 40 01", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 4; i++)
            Assert.AreEqual(new Reading<byte>(0x5A, 0x7E9), client.QueryAll(CreateCommand(Transmission)).Single());

        adapter.RespondTo("7E1", "221940", "7E8 04 62 19 40 01");
        await AssertFails(ObdError.UnexpectedResponse, () => client.QueryAsync(CreateCommand(Transmission)));
    }

    // Both commands only differ in the target, and the answers have a different number of lines.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Remembers_the_number_of_lines_for_each_ecu()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E0", "22F189", "7E8 05 62 F1 89 58 59");
        adapter.RespondTo("7E1", "22F189", "7E9 10 0B 62 F1 89 30 31 32", "7E9 21 33 34 35 36 37 55 55");
        adapter.RespondTo("7E0", "010D", "7E8 03 41 0D 32");
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual("XY", client.Query(CreateTextCommand(new EcuAddress(0x7E0))).Value);
            Assert.AreEqual("01234567", client.Query(CreateTextCommand(Transmission)).Value);
        }

        Assert.AreEqual(2, adapter.Commands.Count(x => x == "22F1891"));
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "22F1892"));
        Assert.AreEqual(4, adapter.Commands.Count(x => x == "22F189"));

        // Live data of a single ECU must not be mixed up with the one of all.
        adapter.Respond("010D", "7E8 03 41 0D 32", "7E9 03 41 0D 33");
        ObdCommand<byte> speed = new(0x01, [0x0D], "Speed", 1, d => d[0], new EcuAddress(0x7E0));
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(50, client.Query(speed).Value);
            Assert.HasCount(2, client.QueryAll(Pids.VehicleSpeed));
        }

        Assert.AreEqual(2, adapter.Commands.Count(x => x == "010D1"));
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "010D2"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Remembers_the_number_of_lines_for_each_service()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E0", "010C", "7E8 04 41 0C 1A F8");
        adapter.RespondTo("7E0", "220C", "7E8 10 08 62 0C 01 02 03 04", "7E8 21 05 06 55 55 55 55 55");
        using ObdClient client = ObdClient.Connect(adapter);

        EcuAddress engine = new(0x7E0);
        ObdCommand<int> live = new(0x01, [0x0C], "Live", null, d => d.Length, engine);
        ObdCommand<int> manufacturer = new(0x22, [0x0C], "Manufacturer", null, d => d.Length, engine);
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(2, client.Query(live).Value);
            Assert.AreEqual(6, client.Query(manufacturer).Value);
        }

        Assert.AreEqual(2, adapter.Commands.Count(x => x == "010C1"));
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "220C2"));
    }

    // Without a target the number is only valid for a short time, because another ECU could start to answer.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_number_of_lines_for_rare_requests(bool isAsync)
    {
        ManualTimeProvider time = new();
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { TimeProvider = time });
        ObdCommand<byte> command = CreateCommand(Transmission);
        int count = adapter.Commands.Count;

        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(0x5A, (isAsync ? await client.QueryAsync(command) : client.Query(command)).Value);
            time.Elapsed += TimeSpan.FromHours(1);
        }

        Assert.AreEqual("ATSH7E1 221940 221940 2219401 2219401", string.Join(' ', adapter.Commands.Skip(count)));

        // It could be a different car.
        adapter.Restart(null);
        Assert.AreEqual(0x5A, client.Query(command).Value);
        Assert.AreEqual("221940", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Notices_if_the_answer_has_a_different_length()
    {
        ManualTimeProvider time = new();
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "22F189", "7E9 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { TimeProvider = time });
        ObdCommand<string> command = CreateTextCommand(Transmission);
        client.Query(command);
        client.Query(command);
        time.Elapsed += TimeSpan.FromHours(1);
        int count = adapter.Commands.Count;

        adapter.RespondTo("7E1", "22F189", "7E9 10 0B 62 F1 89 30 31 32", "7E9 21 33 34 35 36 37 55 55");
        for (int i = 0; i < 3; i++)
            Assert.AreEqual("01234567", client.Query(command).Value);

        // Nothing is missing if the answer is shorter, so it isn't asked for twice.
        adapter.RespondTo("7E1", "22F189", "7E9 05 62 F1 89 58 59");
        for (int i = 0; i < 2; i++)
            Assert.AreEqual("XY", client.Query(command).Value);

        Assert.AreEqual("22F1891 22F189 22F189 22F1892 22F1892 22F189", string.Join(' ', adapter.Commands.Skip(count).Where(x => x.StartsWith("22", StringComparison.Ordinal))));
    }

    // Nobody knows which ECUs feel responsible.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Always_waits_for_all_ecus_without_a_target()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("221940", "7E8 04 62 19 40 01");
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 4; i++)
            Assert.AreEqual(1, client.Query(CreateCommand(null)).Value);

        Assert.AreEqual(4, adapter.Commands.Count(x => x == "221940"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Waits_for_ecus_that_need_more_time()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);
        client.Query(CreateCommand(Transmission));
        client.Query(CreateCommand(Transmission));

        adapter.RespondTo("7E1", "221940", "7E9 03 7F 22 78", "7E9 04 62 19 40 5B");
        Assert.AreEqual(0x5B, client.Query(CreateCommand(Transmission)).Value);
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow("7E9 03 7F 22 31", ObdError.Rejected)]
    [DataRow("NO DATA", ObdError.NoData)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_if_the_ecu_does_not_know_the_data(string answer, ObdError error)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "221940", answer);
        using ObdClient client = ObdClient.Connect(adapter);

        await AssertFails(error, () => client.QueryAsync(CreateCommand(Transmission)));
        Assert.IsFalse(client.TryQuery(CreateCommand(Transmission), out _));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, null)]
    [DataRow(false, "ELM327 v2.2")]
    [DataRow(true, "LV RESET")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Selects_the_target_again_after_a_restart(bool isAsync, string? banner)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("22F189", "7E8 05 62 F1 89 58 58");
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter);
        ObdCommand<string> command = CreateTextCommand(Gateway);

        // Before the target is selected, while it is selected, and before it is changed back.
        for (int i = 0; i < 2; i++)
        {
            adapter.Restart(banner);
            Assert.AreEqual(new Reading<string>("XY", 0x77A), isAsync ? await client.QueryAsync(command) : client.Query(command));
        }

        adapter.Restart(banner);
        Assert.AreEqual(50, (isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed)).Value.KilometersPerHour);
        Assert.AreEqual(4, adapter.Commands.Count(x => x == "ATD"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Sets_up_adapters_again_that_can_not_remove_the_filter()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.CanResetFilter = false;
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        adapter.RespondTo("7E1", "22F189", "7E9 05 62 F1 89 30 31");
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual("XY", client.Query(CreateTextCommand(Gateway)).Value);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual("XY", client.Query(CreateTextCommand(Gateway)).Value);
            Assert.AreEqual("01", client.Query(CreateTextCommand(Transmission)).Value);
        }

        Assert.AreEqual(5, adapter.Commands.Count(x => x == "ATD"));
        Assert.AreEqual(4, adapter.Commands.Count(x => x == "ATCRA"));
    }

    [TestMethod]
    [DataRow("ATCRA77A")]
    [DataRow("ATFCSH710")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Never_uses_half_a_target(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond(command, "?");
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 2; i++)
        {
            await AssertFails(ObdError.UnknownCommand, () => client.QueryAsync(CreateTextCommand(Gateway)));
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        }

        Assert.DoesNotContain("22F189", adapter.Commands);
    }

    [TestMethod]
    [DataRow(false, "ATSH710")]
    [DataRow(true, "ATFCSM1")]
    [DataRow(false, "ATFCSM0")]
    [DataRow(true, "ATSH7DF")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_it_was_cancelled_while_changing_the_target(bool isAsync, string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        adapter.Hold(command);
        using ObdClient client = ObdClient.Connect(adapter);

        bool isReset = command is "ATFCSM0" or "ATSH7DF";
        if (isReset)
            Assert.AreEqual("XY", client.Query(CreateTextCommand(Gateway)).Value);

        using CancellationTokenSource source = new();
        ObdCommand request = isReset ? Pids.VehicleSpeed : CreateTextCommand(Gateway);
        Task query = Task.Run(async () => _ = isAsync ? await client.QueryAsync(request, source.Token) : client.Query(request, source.Token));
        await WaitForCommand(adapter, command);
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => query);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "ATD"));
    }

    // The request was not sent to the car yet, so it is repeated like any other.
    [TestMethod]
    [DataRow("ATSH710")]
    [DataRow("ATFCSM1")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Repeats_a_change_that_was_interrupted_by_a_restart(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce(command, "LV RESET");
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual("XY", client.Query(CreateTextCommand(Gateway)).Value);
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "ATD"));
    }

    // Something else arrives while the adapter is still busy, so its real answer comes later and must not be used for the next command.
    [TestMethod]
    [DataRow("ATSH710")]
    [DataRow("ATCRA")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_mix_up_answers_while_changing_the_target(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter);
        bool isReset = command == "ATCRA";
        if (isReset)
            Assert.AreEqual("XY", client.Query(CreateTextCommand(Gateway)).Value);

        adapter.Hold(command);
        Task<Reading<object?>> query = client.QueryAsync(isReset ? Pids.VehicleSpeed : CreateTextCommand(Gateway));
        await WaitForCommand(adapter, command);
        int count = adapter.Commands.Count;
        adapter.Send("\r\rSomething else\r\r>");

        if (isReset)
            Assert.AreEqual(Speed.FromKilometersPerHour(50), (await query).Value);
        else
            await AssertFails(ObdError.UnknownCommand, () => query);

        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATI ATD", string.Join(' ', adapter.Commands.Skip(count).Take(2)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sets_up_the_adapter_again_if_only_the_second_step_fails()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.CanResetFilter = false;
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        adapter.Respond("ATSH7E1", "?");
        using ObdClient client = ObdClient.Connect(adapter);

        client.Query(CreateTextCommand(Gateway));
        await AssertFails(ObdError.UnknownCommand, () => client.QueryAsync(CreateTextCommand(Transmission)));
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "ATD"));

        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(3, adapter.Commands.Count(x => x == "ATD"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_target_if_only_the_request_fails()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("221940");
        adapter.RespondTo("7E1", "22F189", "7E9 05 62 F1 89 30 31");
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { RequestTimeout = TimeSpan.FromMilliseconds(500) });

        await AssertFails(ObdError.Timeout, () => client.QueryAsync(CreateCommand(Transmission)));
        Assert.AreEqual("01", client.Query(CreateTextCommand(Transmission)).Value);
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATD"));
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATSH7E1"));
    }

    [TestMethod]
    [DataRow("ATSH710")]
    [DataRow("ATCRA")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_while_changing_the_target(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("710", "22F189", "77A 05 62 F1 89 58 59");
        using ObdClient client = ObdClient.Connect(adapter);
        bool isReset = command == "ATCRA";
        if (isReset)
            client.Query(CreateTextCommand(Gateway));

        // If it blocked, it would only return after the timeout.
        adapter.Hold(command);
        using CancellationTokenSource source = new();
        Task query = client.QueryAsync(isReset ? Pids.VehicleSpeed : CreateTextCommand(Gateway), source.Token);
        Assert.IsFalse(query.IsCompleted);

        await WaitForCommand(adapter, command);
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => query);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Clears_trouble_codes_of_all_ecus()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("04", "7E8 01 44");
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { AllowClearTroubleCodes = true });

        client.Query(CreateCommand(Transmission));
        client.ClearTroubleCodes();
        Assert.AreEqual("ATSH7DF 0100 04", string.Join(' ', adapter.Commands.TakeLast(3)));
    }

    #endregion

    #region Methods - Trouble codes

    // The answer repeats 02, but not the mask FF. Instead it contains the mask the ECU supports.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_trouble_code_information()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "1902FF", "7E9 07 59 02 7B 01 33 00 2F");
        adapter.RespondTo("7E1", "190A", "7E9 03 59 0A 7B");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual("7B0133002F", client.Query(new ObdCommand<string>(0x19, [0x02, 0xFF], "Codes", null, d => Convert.ToHexString(d.Bytes), Transmission)).Value);
        Assert.AreEqual("7B", client.Query(new ObdCommand<string>(0x19, [0x0A], "Codes", null, d => Convert.ToHexString(d.Bytes), Transmission)).Value);

        adapter.RespondTo("7E1", "1902FF", "7E9 03 59 01 7B");
        await AssertFails(ObdError.UnexpectedResponse, () => client.QueryAsync(new ObdCommand<int>(0x19, [0x02, 0xFF], "Codes", null, _ => 0, Transmission)));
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

    private static ObdCommand<byte> CreateCommand(EcuAddress? target) => new(0x22, [0x19, 0x40], "Test", 1, d => d[0], target);

    private static ObdCommand<string> CreateTextCommand(EcuAddress target) => new(0x22, [0xF1, 0x89], "Test", null, d => string.Concat(d.Bytes.ToArray().Select(x => (char)x)), target);

    private static string AddChecksum(string message, string protocol) => protocol switch
    {
        "1" or "2" => MessageChecksum.Add(message, true),
        "3" or "4" or "5" => MessageChecksum.Add(message, false),
        _ => message
    };

    private static async Task WaitForCommand(SimulatedAdapter adapter, string command)
    {
        while (!adapter.Commands.Contains(command))
            await Task.Delay(1);
    }

    private static async Task AssertFails(ObdError error, Func<Task> action) => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(action)).Error);

    #endregion
}