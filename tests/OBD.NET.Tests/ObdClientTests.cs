using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests;

[TestClass]
public class ObdClientTests
{
    #region Constants

    private const int Timeout = 20_000;

    private const string Setup = "ATD ATE0 ATL0 ATS0 ATD0 ATM0 ATH1 ATTP0 0100 ATDPN";

    // Set protocol, programmable parameters, save data byte, calibrate voltage and turning on the memory.
    private static readonly string[] PermanentCommands = ["ATSP", "ATPP", "ATSD", "ATCV", "ATM1"];

    // The services that only read data.
    private static readonly byte[] AllowedServices = [0x01, 0x02, 0x03, 0x05, 0x06, 0x07, 0x09, 0x0A, 0x19, 0x21, 0x22];

    #endregion

    #region Methods - Connecting

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Connects_and_reads_a_value(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "SEARCHING...", "7E8 06 41 00 BE 3F A8 12");
        ObdClient client = await Connect(adapter, isAsync);

        Assert.AreEqual(ObdProtocol.Can11Bit500K, client.Protocol);
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(50), 0x7E8), await Query(client, Pids.VehicleSpeed, isAsync));

        await Dispose(client, isAsync);
        Assert.AreEqual($"ATI {Setup} 010D ATPC", string.Join(' ', adapter.Commands));
        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [DataRow("A6", ObdProtocol.Can11Bit500K, "7E8 06 41 00 BE 3F A8 12", "7E8 03 41 0D 32", 0x7E8U)]
    [DataRow("8", ObdProtocol.Can11Bit250K, "7E8 06 41 00 BE 3F A8 12", "7E8 03 41 0D 32", 0x7E8U)]
    [DataRow("A7", ObdProtocol.Can29Bit500K, "18 DA F1 10 06 41 00 BE 3F A8 12", "18 DA F1 10 03 41 0D 32", 0x18DAF110U)]
    [DataRow("9", ObdProtocol.Can29Bit250K, "18 DA F1 10 06 41 00 BE 3F A8 12", "18 DA F1 10 03 41 0D 32", 0x18DAF110U)]
    [DataRow("1", ObdProtocol.J1850Pwm, "48 6B 10 41 00 BE 3E B8 11 FA", "48 6B 10 41 0D 32 BA", 0x10U)]
    [DataRow("A2", ObdProtocol.J1850Vpw, "48 6B 10 41 00 BE 3E B8 11 FA", "48 6B 10 41 0D 32 BA", 0x10U)]
    [DataRow("3", ObdProtocol.Iso9141, "48 6B 10 41 00 BE 3E B8 10 C8", "48 6B 10 41 0D 32 43", 0x10U)]
    [DataRow("A4", ObdProtocol.KwpSlowInit, "86 F1 10 41 00 BE 3E B8 10 8C", "83 F1 10 41 0D 32 04", 0x10U)]
    [DataRow("5", ObdProtocol.KwpFastInit, "86 F1 10 41 00 BE 3E B8 10 8C", "83 F1 10 41 0D 32 04", 0x10U)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Supports_all_protocols(string number, ObdProtocol protocol, string supported, string speed, uint ecu)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = number };
        adapter.Respond("0100", supported);
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", speed);
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Protocol = protocol });

        Assert.AreEqual(protocol, client.Protocol);
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(50), ecu), client.Query(Pids.VehicleSpeed));
        Assert.Contains($"ATTP{(int)protocol}", adapter.Commands);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Never_saves_anything_in_the_adapter()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using (ObdClient client = ObdClient.Connect(adapter))
            client.GetSupportedPids();

        foreach (string command in adapter.Commands)
            Assert.IsFalse(PermanentCommands.Any(x => command.StartsWith(x, StringComparison.Ordinal)), command);
    }

    [TestMethod]
    [DataRow("UNABLE TO CONNECT", ObdError.UnableToConnect)]
    [DataRow("BUS INIT: ...ERROR", ObdError.UnableToConnect)]
    [DataRow("NO DATA", ObdError.NoData)]
    [DataRow("CAN ERROR", ObdError.BusError)]
    [DataRow("STOPPED", ObdError.Interrupted)]
    [DataRow("LV RESET", ObdError.AdapterReset)]
    [DataRow("ERR71", ObdError.AdapterFailure)]
    [DataRow("7E8 06 41 00 BE", ObdError.DataError)]
    [DataRow("7E8 03 41 0C 12", ObdError.UnexpectedResponse)]
    [DataRow("?", ObdError.UnknownCommand)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_why_the_car_can_not_be_reached(string answer, ObdError expected)
    {
        foreach (bool isAsync in new[] { false, true })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.Respond("0100", "SEARCHING...", answer);

            await AssertFails(expected, () => Connect(adapter, isAsync));
            Assert.IsFalse(adapter.IsOpen);
        }
    }

    [TestMethod]
    [DataRow("AA")]
    [DataRow("A")]
    [DataRow("B")]
    [DataRow("A0")]
    [DataRow("0")]
    [DataRow("?")]
    [DataRow("")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_unknown_protocols(string number)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.ProtocolNumber = number;

        await AssertFails(ObdError.UnexpectedResponse, () => Connect(adapter, true));
        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Only_needs_the_important_settings()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.AlwaysEchoes = true;
        foreach (string command in new[] { "ATE0", "ATL0", "ATS0", "ATD0", "ATM0" })
            adapter.Respond(command, "?");

        using (ObdClient client = ObdClient.Connect(adapter))
        {
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATD"));
        }

        foreach (string command in new[] { "ATD", "ATH1", "ATTP0" })
        {
            adapter = CreateAdapter();
            adapter.Respond(command, "?");
            await AssertFails(ObdError.UnknownCommand, () => Connect(adapter, true));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Gives_up_if_the_adapter_or_the_car_is_silent(bool isAsync)
    {
        SimulatedAdapter silent = new() { IsSilent = true };
        await AssertFails(ObdError.Timeout, () => Connect(silent, isAsync));
        Assert.IsFalse(silent.IsOpen);

        SimulatedAdapter searching = CreateAdapter();
        searching.Hold("0100");
        await AssertFails(ObdError.Timeout, () => Connect(searching, isAsync, new ObdClientOptions { SearchTimeout = TimeSpan.FromMilliseconds(50) }));
        Assert.IsFalse(searching.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closes_the_connection_if_connecting_is_cancelled(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Connect(adapter, isAsync, null, new CancellationToken(true)));
        Assert.IsEmpty(adapter.Commands);

        adapter.Hold("0100");
        using CancellationTokenSource source = new();
        Task<ObdClient> connecting = Task.Run(() => Connect(adapter, isAsync, null, source.Token));
        await WaitForCommand(adapter, "0100");
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => connecting);
        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Passes_on_why_the_connection_can_not_be_opened(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using Stream stream = adapter.Open();

        await Assert.ThrowsExactlyAsync<IOException>(() => Connect(adapter, isAsync));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Connect(null!, isAsync));
    }

    #endregion

    #region Methods - Queries

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Prefers_the_ecu_with_the_lowest_address(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("010D", "7EA 03 41 0D 34", "7E8 03 41 0D 32", "7E9 03 41 0D 33");
        using ObdClient client = await Connect(adapter, isAsync);

        Assert.AreEqual(0x7E8U, (await Query(client, Pids.VehicleSpeed, isAsync)).Ecu);

        IReadOnlyList<Reading<Speed>> readings = isAsync ? await client.QueryAllAsync(Pids.VehicleSpeed) : client.QueryAll(Pids.VehicleSpeed);
        Assert.AreEqual("7E8:50 7E9:51 7EA:52", string.Join(' ', readings.Select(x => $"{x.Ecu:X}:{x.Value.KilometersPerHour}")));
    }

    [TestMethod]
    [DataRow("NO DATA", ObdError.NoData, true)]
    [DataRow("7E8 03 7F 01 12", ObdError.Rejected, true)]
    [DataRow("7E8 03 41 0D", ObdError.DataError, false)]
    [DataRow("7E8 02 41 0D", ObdError.DataError, false)]
    [DataRow("CAN ERROR", ObdError.BusError, false)]
    [DataRow("7E8 03 41 0C 32", ObdError.UnexpectedResponse, false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_missing_values_from_problems(string answer, ObdError error, bool isMissing)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("010D", answer);
        using ObdClient client = ObdClient.Connect(adapter);

        foreach (bool isAsync in new[] { false, true })
        {
            await AssertFails(error, () => Query(client, Pids.VehicleSpeed, isAsync));
            await AssertFails(error, async () => _ = isAsync ? await client.QueryAllAsync(Pids.VehicleSpeed) : client.QueryAll(Pids.VehicleSpeed));

            if (isMissing)
                Assert.IsNull(await TryQuery(client, Pids.VehicleSpeed, isAsync));
            else
                await AssertFails(error, () => TryQuery(client, Pids.VehicleSpeed, isAsync));
        }

        adapter.Respond("010D", "7E8 03 41 0D 00");
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(0), 0x7E8), await TryQuery(client, Pids.VehicleSpeed, false));
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(0), 0x7E8), await TryQuery(client, Pids.VehicleSpeed, true));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Supports_all_kinds_of_commands()
    {
        Pid<int> pid = new(0xE1, "Own PID", 2, d => d.UInt16(0));
        ObdCommand<string> command = new(0x22, [0x12, 0x34], "Own command", null, d => Convert.ToHexString(d.Bytes));

        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("01E1", "7E8 04 41 E1 01 02");
        adapter.Respond("221234", "7E8 05 62 12 34 AB CD");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(258, client.Query(pid).Value);
        Assert.AreEqual("ABCD", client.Query(command).Value);
        Assert.AreEqual("ABCD", (await client.QueryAsync(command)).Value);
        Assert.AreEqual("ABCD", client.QueryAll(command)[0].Value);
        Assert.AreEqual("ABCD", (await client.QueryAllAsync(command))[0].Value);
        Assert.IsTrue(client.TryQuery(command, out Reading<string> text));
        Assert.AreEqual("ABCD", text.Value);
        Assert.AreEqual("ABCD", (await client.TryQueryAsync(command))?.Value);

        // Chosen at runtime.
        ObdCommand[] commands = [pid, command];
        object[] expected = [258, "ABCD"];
        for (int i = 0; i < commands.Length; i++)
        {
            Assert.AreEqual(expected[i], client.Query(commands[i]).Value);
            Assert.AreEqual(expected[i], (await client.QueryAsync(commands[i])).Value);
            Assert.AreEqual(expected[i], client.QueryAll(commands[i])[0].Value);
            Assert.AreEqual(expected[i], (await client.QueryAllAsync(commands[i]))[0].Value);
            Assert.IsTrue(client.TryQuery(commands[i], out Reading<object?> value));
            Assert.AreEqual(expected[i], value.Value);
            Assert.AreEqual(expected[i], (await client.TryQueryAsync(commands[i]))?.Value);
        }
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_everything_that_does_not_only_read()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        for (int service = 0; service <= byte.MaxValue; service++)
        {
            ObdCommand<int> command = new((byte)service, [0x01], "Test", null, _ => 0);

            // An app can check this without a connection.
            Assert.AreEqual(AllowedServices.Contains((byte)service), command.OnlyReads);
            if (AllowedServices.Contains((byte)service))
            {
                Assert.IsFalse(client.TryQuery(command, out _));
                Assert.AreEqual(++count, adapter.Commands.Count);
                continue;
            }

            Assert.ThrowsExactly<InvalidOperationException>(() => client.Query(command));
            Assert.ThrowsExactly<InvalidOperationException>(() => client.TryQuery(command, out _));
            Assert.ThrowsExactly<InvalidOperationException>(() => client.QueryAll(command));
            Assert.ThrowsExactly<InvalidOperationException>(() => client.Query((ObdCommand)command));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.QueryAsync(command));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.TryQueryAsync(command));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.QueryAllAsync(command));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.QueryAsync((ObdCommand)command));
        }

        Assert.AreEqual(count, adapter.Commands.Count);
    }

    // The second parameter 04 means that the ECU repeats its answer as fast as possible until it is stopped.
    [TestMethod]
    [DataRow()]
    [DataRow((byte)0x01, (byte)0x04)]
    [DataRow((byte)0x01, (byte)0x02, (byte)0x03)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_service_21_unless_it_has_exactly_one_parameter(params byte[] parameters)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        ObdCommand<int> command = new(0x21, parameters, "Test", null, _ => 0);
        Assert.IsFalse(command.OnlyReads);
        Assert.ThrowsExactly<InvalidOperationException>(() => client.Query(command));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.TryQueryAsync(command));
        Assert.AreEqual(count, adapter.Commands.Count);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Handles_requests_of_many_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        Pid<byte>[] pids = [.. Enumerable.Range(1, 200).Select(x => new Pid<byte>((byte)x, "Test", 1, d => d[0]))];
        foreach (Pid<byte> pid in pids)
            adapter.Respond($"01{pid.Id:X2}", $"7E8 03 41 {pid.Id:X2} {pid.Id ^ 0xFF:X2}");

        using ObdClient client = ObdClient.Connect(adapter);
        Task asynchronous = Task.WhenAll(pids.Select(async pid => Assert.AreEqual((byte)(pid.Id ^ 0xFF), (await client.QueryAsync(pid)).Value)));

        // Own threads, because blocking the ones of the thread pool would slow down the other tests.
        Task synchronous = Task.WhenAll(pids.Chunk(25).Select(chunk => Task.Factory.StartNew(() =>
        {
            foreach (Pid<byte> pid in chunk)
                Assert.AreEqual((byte)(pid.Id ^ 0xFF), client.Query(pid).Value);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        await asynchronous;
        await synchronous;
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_need_the_thread_of_the_caller()
    {
        SimulatedAdapter adapter = CreateScaledAdapter();
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(2);
        BlockedSynchronizationContext context = new();

        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            ObdClient client = ObdClient.ConnectAsync(adapter).GetAwaiter().GetResult();
            Task<Reading<Speed>> first = client.QueryAsync(Pids.VehicleSpeed);
            Task<Reading<Speed>?> second = client.TryQueryAsync(Pids.VehicleSpeed);
            Assert.AreEqual(50, first.GetAwaiter().GetResult().Value.KilometersPerHour);
            Assert.AreEqual(50, second.GetAwaiter().GetResult()?.Value.KilometersPerHour);
            Assert.HasCount(1, client.QueryAllAsync(Pids.VehicleSpeed).GetAwaiter().GetResult());
            Assert.IsNotEmpty(client.GetSupportedPidsAsync().GetAwaiter().GetResult());

            adapter.Restart(null);
            Assert.AreEqual(50, client.QueryAsync(Pids.VehicleSpeed).GetAwaiter().GetResult().Value.KilometersPerHour);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            client.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.AreEqual(0, context.PostCount);
    }

    #endregion

    #region Methods - Supported PIDs

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lists_the_pids_of_all_ecus(bool isAsync)
    {
        // 01, 0C, 0D, 20 and 05 of the second ECU, then 21 and 40, 60 and 80, 81, and an entry nobody has defined.
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E9 06 41 00 08 00 00 00", "7E8 06 41 00 80 18 00 01");
        adapter.Respond("0120", "7E8 06 41 20 80 00 00 01");
        adapter.Respond("0140", "7E8 06 41 40 00 00 00 01");
        adapter.Respond("0160", "7E8 06 41 60 00 00 00 01");
        adapter.Respond("0180", "7E8 06 41 80 80 00 00 01");
        adapter.Respond("01A0", "7E8 06 41 A0 00 00 00 01");
        adapter.Respond("01C0", "7E8 06 41 C0 00 00 00 01");
        adapter.Respond("01E0", "7E8 06 41 E0 80 00 00 03");
        adapter.Respond("01E1", "7E8 05 41 E1 01 02 03");

        Pid<int> replacement = new(0x0C, "Own engine speed", 2, d => d.UInt16(0));
        using ObdClient client = await Connect(adapter, isAsync, new ObdClientOptions { Pids = [.. Pids.All, replacement] });
        Assert.IsFalse(adapter.Commands.Contains("0160"));

        IReadOnlyList<Pid> pids = isAsync ? await client.GetSupportedPidsAsync() : client.GetSupportedPids();
        Assert.AreEqual("01 05 0C 0D 21 81 E1 FF", string.Join(' ', pids.Select(x => $"{x.Id:X2}")));
        Assert.AreSame(replacement, pids[2]);
        Assert.AreSame(Pids.VehicleSpeed, pids[3]);
        Assert.AreEqual("PID E1", pids[6].Name);
        Assert.AreEqual("1 2 3", string.Join(' ', (IReadOnlyList<byte>)client.Query(pids[6]).Value!));

        // Only the first call asks the car.
        int count = adapter.Commands.Count;
        Assert.HasCount(8, client.GetSupportedPids());
        Assert.HasCount(8, await client.GetSupportedPidsAsync());
        Assert.AreEqual(count, adapter.Commands.Count);
    }

    [TestMethod]
    [DataRow("NO DATA")]
    [DataRow("7E8 06 41 20 80")]
    [DataRow("CAN ERROR")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Asks_again_if_a_list_is_missing(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 00 00 00 01");
        adapter.Respond("0120", "7E8 06 41 20 80 00 00 00");
        adapter.RespondOnce("0120", answer);
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual((byte)0x21, client.GetSupportedPids().Single().Id);
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "0120"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Connects_if_an_announced_list_does_not_exist()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 80 00 00 01");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual((byte)0x01, client.GetSupportedPids().Single().Id);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reads_the_first_list_again_if_an_ecu_was_damaged()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 80 00 00 00", "7E9 06 41 00 08 00 00 00");
        adapter.RespondOnce("0100", "7E8 06 41 00 80 00 00 00", "7E9 06 41 00 08");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual("1 5", string.Join(' ', client.GetSupportedPids().Select(x => x.Id)));
    }

    #endregion

    #region Methods - Scale

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_scale_of_the_car(bool isAsync)
    {
        SimulatedAdapter adapter = CreateScaledAdapter();
        using ObdClient client = await Connect(adapter, isAsync);

        Assert.AreEqual($"ATI {Setup} 0120 0140 014F 0150", string.Join(' ', adapter.Commands));

        // The maximums are lambda 4, 16 V, 64 mA, 510 kPa and 1310.7 g/s. All values are at their highest, except for the current which is at its lowest.
        Assert.AreEqual(510, (await Query(client, Pids.IntakeManifoldAbsolutePressure, isAsync)).Value.Kilopascals, 1e-9);
        Assert.AreEqual(1310, (await Query(client, Pids.MassAirFlow, isAsync)).Value.GramsPerSecond, 1e-9);

        foreach (Pid<WideRangeOxygenSensorVoltage> pid in Pids.All.OfType<Pid<WideRangeOxygenSensorVoltage>>())
        {
            WideRangeOxygenSensorVoltage value = (await Query(client, pid, isAsync)).Value;
            Assert.AreEqual(4, value.Lambda, 1e-9);
            Assert.AreEqual(16, value.Voltage.Volts, 1e-9);
        }

        foreach (Pid<WideRangeOxygenSensorCurrent> pid in Pids.All.OfType<Pid<WideRangeOxygenSensorCurrent>>())
        {
            WideRangeOxygenSensorCurrent value = (await Query(client, pid, isAsync)).Value;
            Assert.AreEqual(4, value.Lambda, 1e-9);
            Assert.AreEqual(-64, value.Current.Milliamperes, 1e-9);
        }

        // Also if the PID is chosen at runtime, but not for own definitions.
        Assert.AreEqual(510, ((Pressure)client.Query((Pid)Pids.IntakeManifoldAbsolutePressure).Value!).Kilopascals, 1e-9);
        Assert.AreEqual(255, client.Query(new Pid<int>(0x0B, "Own PID", 1, d => d[0])).Value);
        Assert.AreEqual(255, Pids.IntakeManifoldAbsolutePressure.Decode([0xFF]).Kilopascals);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Uses_the_standard_scale_for_maximums_of_zero()
    {
        SimulatedAdapter adapter = CreateScaledAdapter();
        adapter.Respond("014F", "7E8 06 41 4F 00 00 00 00");
        adapter.Respond("0150", "7E8 06 41 50 00 00 00 00");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(255, client.Query(Pids.IntakeManifoldAbsolutePressure).Value.Kilopascals);
        Assert.AreEqual(655.35, client.Query(Pids.MassAirFlow).Value.GramsPerSecond, 1e-9);
        Assert.AreEqual(Pids.OxygenSensor1WideRangeVoltage.Decode([0xFF, 0xFF, 0xFF, 0xFF]), client.Query(Pids.OxygenSensor1WideRangeVoltage).Value);
        Assert.AreEqual(Pids.OxygenSensor1WideRangeCurrent.Decode([0xFF, 0xFF, 0, 0]), client.Query(Pids.OxygenSensor1WideRangeCurrent).Value);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_guess_the_scale()
    {
        // A single problem is not enough to use the wrong scale.
        SimulatedAdapter adapter = CreateScaledAdapter();
        adapter.RespondOnce("014F", "NO DATA");
        adapter.RespondOnce("0150", "7E8 06 41 50");
        using (ObdClient client = ObdClient.Connect(adapter))
        {
            Assert.AreEqual(510, client.Query(Pids.IntakeManifoldAbsolutePressure).Value.Kilopascals, 1e-9);
            Assert.AreEqual(1310, client.Query(Pids.MassAirFlow).Value.GramsPerSecond, 1e-9);
        }

        adapter = CreateScaledAdapter();
        adapter.Respond("014F", "7E8 06 41 4F");
        await AssertFails(ObdError.DataError, () => Connect(adapter, true));
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, null)]
    [DataRow(false, "ELM327 v2.2")]
    [DataRow(true, "LV RESET")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_the_adapter_has_restarted(bool isAsync, string? banner)
    {
        SimulatedAdapter adapter = CreateScaledAdapter();
        using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        adapter.Restart(banner);
        Assert.AreEqual(510, (await Query(client, Pids.IntakeManifoldAbsolutePressure, isAsync)).Value.Kilopascals, 1e-9);
        Assert.AreEqual($"010B ATI {Setup} 010B", string.Join(' ', adapter.Commands.Skip(count)));

        await Query(client, Pids.IntakeManifoldAbsolutePressure, isAsync);
        Assert.AreEqual("010B", string.Join(' ', adapter.Commands.Skip(count + 13)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Repeats_a_request_that_was_interrupted_by_a_restart()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.RespondOnce("010D", "7E8 03 41 0D 11", "LV RESET");
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);

        adapter.Respond("010D", "LV RESET");
        await AssertFails(ObdError.AdapterReset, () => client.QueryAsync(Pids.VehicleSpeed));
        Assert.AreEqual(4, adapter.Commands.Count(x => x == "010D"));

        adapter.Respond("010D", "7E8 03 41 0D 32");
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_mix_up_answers_after_an_unknown_banner()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        using ObdClient client = ObdClient.Connect(adapter);

        // An unknown banner arrives after the request was sent, but before its answer.
        Task<Reading<RotationalSpeed>> request = await StartAndWaitForCommand(adapter, () => client.QueryAsync(Pids.EngineSpeed));
        adapter.Send("\r\rSomething else\r\r>");
        await AssertFails(ObdError.UnexpectedResponse, () => request);

        // The answer only arrives when the next request was already sent.
        adapter.AnswerDelay = () => TimeSpan.FromSeconds(5);
        Task<Reading<Speed>> next = await StartAndWaitForCommand(adapter, () => client.QueryAsync(Pids.VehicleSpeed));
        adapter.AnswerDelay = null;
        adapter.Send("7E8 04 41 0C 1A F8\r\r>");

        Assert.AreEqual(50, (await next).Value.KilometersPerHour);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Connects_to_the_car_again_after_the_ignition_was_off()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Respond("0100", "UNABLE TO CONNECT");
        adapter.Respond("010D", "SEARCHING...", "UNABLE TO CONNECT");
        await AssertFails(ObdError.UnableToConnect, () => client.QueryAsync(Pids.VehicleSpeed));
        await AssertFails(ObdError.UnableToConnect, () => client.QueryAsync(Pids.VehicleSpeed));

        adapter.Respond("0100", "SEARCHING...", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(3, adapter.Commands.Count(x => x == "ATD"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_a_timeout(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        using ObdClient client = await Connect(adapter, isAsync, new ObdClientOptions { RequestTimeout = TimeSpan.FromMilliseconds(500) });

        await AssertFails(ObdError.Timeout, () => Query(client, Pids.EngineSpeed, isAsync));
        Assert.AreEqual(50, (await Query(client, Pids.VehicleSpeed, isAsync)).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_a_cancellation(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010C");
        using ObdClient client = await Connect(adapter, isAsync);

        using CancellationTokenSource source = new(20);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.QueryAsync(Pids.EngineSpeed, source.Token) : client.Query(Pids.EngineSpeed, source.Token));
        Assert.AreEqual(50, (await Query(client, Pids.VehicleSpeed, isAsync)).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reports_a_lost_connection(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        adapter.Disconnect();

        await AssertFails(ObdError.ConnectionLost, () => Query(client, Pids.VehicleSpeed, isAsync));
        await AssertFails(ObdError.ConnectionLost, () => TryQuery(client, Pids.VehicleSpeed, isAsync));
        await Dispose(client, isAsync);

        using ObdClient next = await Connect(adapter, isAsync);
        Assert.AreEqual(50, (await Query(next, Pids.VehicleSpeed, isAsync)).Value.KilometersPerHour);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_waiting_requests_when_it_is_disposed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010D");
        ObdClient client = await Connect(adapter, isAsync);

        // The second one waits for its turn.
        Task[] requests = [.. Enumerable.Range(0, 2).Select(_ => Task.Run(() => Query(client, Pids.VehicleSpeed, isAsync)))];
        await WaitForCommand(adapter, "010D");
        await Dispose(client, isAsync);

        foreach (Task request in requests)
            Assert.AreEqual(typeof(ObdClient).FullName, (await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => request)).ObjectName);

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => Query(client, Pids.VehicleSpeed, isAsync));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.GetSupportedPidsAsync());
        Assert.DoesNotContain("ATPC", adapter.Commands);
        Assert.IsFalse(adapter.IsOpen);

        await Dispose(client, isAsync);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closes_the_connection_to_the_car_after_the_current_request(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(100);

        Task<Reading<Speed>> request = Task.Run(() => Query(client, Pids.VehicleSpeed, isAsync));
        await WaitForCommand(adapter, "010D");
        await Dispose(client, isAsync);

        Assert.AreEqual(50, (await request).Value.KilometersPerHour);
        Assert.AreEqual("010D ATPC", string.Join(' ', adapter.Commands.TakeLast(2)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closes_the_connection_to_the_car_after_a_cancelled_request(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("010D");
        ObdClient client = await Connect(adapter, isAsync);

        using CancellationTokenSource source = new();
        Task request = Task.Run(async () => _ = isAsync ? await client.QueryAsync(Pids.VehicleSpeed, source.Token) : client.Query(Pids.VehicleSpeed, source.Token));
        await WaitForCommand(adapter, "010D");
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => request);
        await Dispose(client, isAsync);

        Assert.AreEqual("ATPC", adapter.Commands[^1]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_queries_with_several_requests_when_it_is_disposed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, isAsync);
        client.GetSupportedPids();
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(100);
        int count = adapter.Commands.Count;

        // There is no answer to the combined request, so each one would be asked for separately.
        Pid[] pids = [Pids.VehicleSpeed, Pids.EngineSpeed];
        Task request = Task.Run(async () => _ = isAsync ? await client.QueryManyAsync(pids) : client.QueryMany(pids));
        await WaitForCommand(adapter, "010C0D");
        await Dispose(client, isAsync);

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => request);
        Assert.AreEqual("010C0D ATPC", string.Join(' ', adapter.Commands.Skip(count)));
    }

    #endregion

    #region Methods - Options

    [TestMethod]
    public void Checks_the_options()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObdClientOptions { Protocol = (ObdProtocol)10 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObdClientOptions { RequestTimeout = TimeSpan.Zero });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObdClientOptions { SearchTimeout = TimeSpan.MaxValue });
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObdClientOptions { Pids = null! });
        Assert.AreSame(Pids.All, new ObdClientOptions().Pids);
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

    // A car that supports the PIDs 01 to 60 and reports own maximums.
    private static SimulatedAdapter CreateScaledAdapter()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 FF FF FF FF");
        adapter.Respond("0120", "7E8 06 41 20 FF FF FF FF");
        adapter.Respond("0140", "7E8 06 41 40 FF FF FF FE");
        adapter.Respond("014F", "7E8 06 41 4F 04 10 40 33");
        adapter.Respond("0150", "7E8 06 41 50 83 00 00 00");
        adapter.Respond("010B", "7E8 03 41 0B FF");
        adapter.Respond("0110", "7E8 04 41 10 FF FF");
        for (int i = 0; i < 8; i++)
        {
            adapter.Respond($"01{0x24 + i:X2}", $"7E8 06 41 {0x24 + i:X2} FF FF FF FF");
            adapter.Respond($"01{0x34 + i:X2}", $"7E8 06 41 {0x34 + i:X2} FF FF 00 00");
        }

        return adapter;
    }

    private static async Task<ObdClient> Connect(ObdConnection connection, bool isAsync, ObdClientOptions? options = null, CancellationToken cancellationToken = default)
        => isAsync ? await ObdClient.ConnectAsync(connection, options, cancellationToken) : ObdClient.Connect(connection, options, cancellationToken);

    private static async Task<Reading<T>> Query<T>(ObdClient client, Pid<T> pid, bool isAsync) => isAsync ? await client.QueryAsync(pid) : client.Query(pid);

    private static async Task<Reading<T>?> TryQuery<T>(ObdClient client, Pid<T> pid, bool isAsync)
    {
        if (isAsync)
            return await client.TryQueryAsync(pid);

        return client.TryQuery(pid, out Reading<T> reading) ? reading : null;
    }

    private static async Task Dispose(ObdClient client, bool isAsync)
    {
        if (isAsync)
            await client.DisposeAsync();
        else
            client.Dispose();
    }

    private static async Task<Task<T>> StartAndWaitForCommand<T>(SimulatedAdapter adapter, Func<Task<T>> start)
    {
        int count = adapter.Commands.Count;
        Task<T> request = start();
        while (adapter.Commands.Count == count)
            await Task.Delay(1);

        return request;
    }

    private static async Task WaitForCommand(SimulatedAdapter adapter, string command)
    {
        while (!adapter.Commands.Contains(command))
            await Task.Delay(1);
    }

    private static async Task AssertFails(ObdError error, Func<Task> action)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(action)).Error);

    #endregion
}