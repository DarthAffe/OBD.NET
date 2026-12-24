using System;
using System.Collections;
using System.Collections.Generic;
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
public class QueryManyTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods - Values

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_example_of_the_datasheet(bool isAsync)
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 18 30 00 00");
        adapter.Respond("0104050B0C", "7E8 10 0A 41 04 3F 05 44 0B", "7E8 21 21 0C 17 B8 00 00 00");
        using ObdClient client = ObdClient.Connect(adapter);

        ObdReadings readings = await QueryMany(client, [Pids.EngineSpeed, Pids.CalculatedEngineLoad, Pids.IntakeManifoldAbsolutePressure, Pids.EngineCoolantTemperature], isAsync);

        Assert.AreEqual("0104050B0C", adapter.Commands[^1]);
        Assert.AreEqual(new Reading<RotationalSpeed>(RotationalSpeed.FromRevolutionsPerMinute(1518), 0x7E8), readings.Get(Pids.EngineSpeed));
        Assert.AreEqual(28, readings.Get(Pids.EngineCoolantTemperature).Value.Celsius);
        Assert.IsTrue(readings.TryGet(Pids.IntakeManifoldAbsolutePressure, out Reading<Pressure> pressure));
        Assert.AreEqual(33, pressure.Value.Kilopascals);

        // Chosen at runtime.
        Assert.AreEqual("0C 04 0B 05", string.Join(' ', readings.Pids.Select(x => $"{x.Id:X2}")));
        Assert.AreEqual(Pids.CalculatedEngineLoad.Decode([0x3F]), readings.Get(readings.Pids[1]).Value);
        Assert.IsTrue(readings.TryGet(readings.Pids[1], out Reading<object?> load));
        Assert.AreEqual(0x7E8U, load.Ecu);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Splits_many_pids_and_prefers_the_ecu_with_the_lowest_address()
    {
        SimulatedEcu gearbox = CreateEcu(0x7E9, 0x05, 0x0C, 0xA4);
        SimulatedEcu engine = CreateEcu(0x7E8, 0x04, 0x05, 0x0B, 0x0C, 0x0D, 0x0F, 0x10, 0x11);
        SimulatedAdapter adapter = CreateAdapter(gearbox, engine);
        using ObdClient client = ObdClient.Connect(adapter);
        client.GetSupportedPids();
        int count = adapter.Commands.Count;

        ObdReadings readings = client.QueryMany(client.GetSupportedPids());

        Assert.AreEqual("0104050B0C0D0F 011011A4", string.Join(' ', adapter.Commands.Skip(count)));
        foreach (byte id in engine.Values.Keys)
            Assert.AreEqual(0x7E8U, readings.Get(GetPid(id)).Ecu);

        Assert.AreEqual(0x7E9U, readings.Get(Pids.TransmissionGear).Ecu);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_random_cars() => await Task.WhenAll(Enumerable.Range(0, 100).Select(ReadRandomCar));

    private static async Task ReadRandomCar(int seed)
    {
        Random random = new(seed);
        Pid[] known = [.. Pids.All.Where(x => (x.Id % 0x20 != 0) && (x.Id is not (0x4F or 0x50)))];

        SimulatedEcu[] ecus = [.. Enumerable.Range(0, random.Next(1, 4)).Select(x => new SimulatedEcu(0x7E8 + (uint)x))];
        foreach (SimulatedEcu ecu in ecus)
        {
            foreach (Pid pid in random.GetItems(known, random.Next(1, 40)))
            {
                byte[] data = new byte[pid.Length ?? random.Next(1, 3)];
                random.NextBytes(data);
                ecu.Values[pid.Id] = data;
            }

            ecu.OnlyAnswersAll = random.Next(3) == 0;
            ecu.AnswerCombined = ids =>
            {
                random.Shuffle(ids);
                return ecu.CreateAnswer(ids);
            };
        }

        random.Shuffle(ecus);
        SimulatedAdapter adapter = CreateAdapter(ecus);
        await using ObdClient client = await ObdClient.ConnectAsync(adapter);
        for (int i = 0; i < 6; i++)
        {
            Pid[] pids = [.. random.GetItems(known, random.Next(0, 30))];
            ObdReadings readings = await client.QueryManyAsync(pids);
            foreach (Pid pid in pids)
            {
                Reading<object?>? expected = await client.TryQueryAsync(pid);
                Assert.AreEqual(expected.HasValue, readings.TryGet(pid, out Reading<object?> actual), pid.Name);
                if (expected.HasValue)
                    AssertEqual(expected.Value, actual);
            }

            // The same for a single ECU, which has to give the same values as if everyone was asked.
            uint id = 0x7E8 + (uint)random.Next(ecus.Length);
            readings = await client.QueryManyAsync(pids, new EcuAddress(id - 8));
            foreach (Pid pid in pids)
            {
                Reading<object?>[] expected = await client.TryQueryAsync(pid) == null ? [] : [.. (await client.QueryAllAsync(pid)).Where(x => x.Ecu == id)];
                Assert.AreEqual(expected.Length == 1, readings.TryGet(pid, out Reading<object?> actual), pid.Name);
                if (expected.Length == 1)
                    AssertEqual(expected[0], actual);
            }
        }

        // Everything had to fit, so there was never a reason to check the adapter again.
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATI"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_which_values_are_missing()
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D));
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        // Nobody asks for 0F, because it isn't on the list of the car.
        ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.IntakeAirTemperature, Pids.VehicleSpeed, Pids.VehicleSpeed]);
        Assert.AreEqual("010C0D", string.Join(' ', adapter.Commands.Skip(count)));
        Assert.HasCount(4, readings.Pids);

        Assert.IsTrue(readings.TryGet(Pids.EngineSpeed, out _));
        Assert.IsFalse(readings.TryGet(Pids.IntakeAirTemperature, out _));
        Assert.IsFalse(readings.TryGet((Pid)Pids.IntakeAirTemperature, out _));
        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => readings.Get(Pids.IntakeAirTemperature)).Error);

        // This one was forgotten by the app, not by the car.
        Assert.ThrowsExactly<ArgumentException>(() => readings.Get(Pids.CalculatedEngineLoad));
        Assert.ThrowsExactly<ArgumentException>(() => readings.TryGet(Pids.CalculatedEngineLoad, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => readings.Get(null!));

        Assert.IsEmpty(client.QueryMany([]).Pids);
        Assert.ThrowsExactly<ArgumentNullException>(() => client.QueryMany(null!));
        Assert.ThrowsExactly<ArgumentException>(() => client.QueryMany([Pids.EngineSpeed, null!]));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => client.QueryManyAsync(null!));
        Assert.AreEqual(count + 1, adapter.Commands.Count);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reads_pids_without_a_fixed_length_separately()
    {
        SimulatedEcu ecu = CreateEcu(0x7E8, 0x06, 0x07, 0x0C, 0x0D, 0x1D, 0x55);
        ecu.Values[0x06] = [0x80, 0x07];
        ecu.Values[0x07] = [0x90, 0x0D];
        ecu.Values[0x55] = [0x80, 0xFF];
        SimulatedAdapter adapter = CreateAdapter(ecu);
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        // Two definitions with a different length are not certain either.
        Pid<byte> own = new(0x0D, "Own speed", 2, d => d[0]);
        ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.ShortTermFuelTrimBank1, Pids.LongTermFuelTrimBank1, Pids.OxygenSensorsPresent4Banks, Pids.ShortTermSecondaryFuelTrimBanks1And3, Pids.VehicleSpeed, own]);

        Assert.AreEqual("010C1D 0106 0107 010D 0155", string.Join(' ', adapter.Commands.Skip(count)));
        Assert.AreEqual(12.5, readings.Get(Pids.LongTermFuelTrimBank1).Value.Percent, 1e-9);

        // With only two banks the fuel trims have a single byte.
        ecu.Values.Remove(0x1D);
        ecu.Values[0x06] = [0x80];
        ecu.Values[0x07] = [0x90];
        client.Dispose();
        using ObdClient next = ObdClient.Connect(adapter);
        Assert.AreEqual(12.5, next.QueryMany([Pids.ShortTermFuelTrimBank1, Pids.LongTermFuelTrimBank1]).Get(Pids.LongTermFuelTrimBank1).Value.Percent, 1e-9);
        Assert.AreEqual("010607", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Uses_the_scale_of_the_car()
    {
        SimulatedEcu ecu = CreateEcu(0x7E8, 0x0B, 0x0C, 0x4F);
        ecu.Values[0x0B] = [0xFF];
        ecu.Values[0x4F] = [0, 0, 0, 0x33];
        using ObdClient client = ObdClient.Connect(CreateAdapter(ecu));

        ObdReadings readings = client.QueryMany([Pids.IntakeManifoldAbsolutePressure, Pids.EngineSpeed]);
        Assert.AreEqual(510, readings.Get(Pids.IntakeManifoldAbsolutePressure).Value.Kilopascals, 1e-9);
        Assert.AreEqual(510, ((Pressure)readings.Get((Pid)Pids.IntakeManifoldAbsolutePressure).Value!).Kilopascals, 1e-9);
    }

    #endregion

    #region Methods - Single ECU

    [TestMethod]
    [DataRow("6", 0x7E1U, 0x7E8U, 0x7E9U, "ATSH7E1", "ATSH7DF", false)]
    [DataRow("8", 0x7E1U, 0x7E8U, 0x7E9U, "ATSH7E1", "ATSH7DF", true)]
    [DataRow("7", 0x18DA18F1U, 0x18DAF110U, 0x18DAF118U, "ATSHDA18F1", "ATSHDB33F1", true)]
    [DataRow("9", 0x18DA18F1U, 0x18DAF110U, 0x18DAF118U, "ATSHDA18F1", "ATSHDB33F1", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_a_single_ecu(string protocol, uint request, uint engine, uint gearbox, string select, string reset, bool isAsync)
    {
        byte[] ids = [0x04, 0x05, 0x0B, 0x0C, 0x0D, 0x0F, 0x10, 0x11];
        SimulatedEcu ecu = CreateEcu(gearbox, ids);
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(engine, ids), ecu);
        adapter.ProtocolNumber = protocol;
        adapter.RespondTo(select[4..], "221940", $"{gearbox:X}0462194005");
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        EcuAddress target = new(request);
        ObdCommand<byte> own = new(0x22, [0x19, 0x40], "Own", 1, d => d[0], target);
        Pid[] pids = [.. ids.Select(GetPid)];
        for (int i = 0; i < 3; i++)
        {
            ObdReadings readings = await QueryMany(client, pids, target, isAsync);
            foreach (Pid pid in pids)
                AssertEqual(new Reading<object?>(((IObdDecoder<object?>)pid).Decode(ecu.Values[pid.Id], default), gearbox), readings.Get(pid));

            Assert.AreEqual(5, client.Query(own).Value);
        }

        // The address is only selected once, and the number of lines is learned.
        Assert.AreEqual($"{select} 0104050B0C0D0F 011011 221940 0104050B0C0D0F 011011 221940 0104050B0C0D0F3 0110111 2219401", string.Join(' ', adapter.Commands.Skip(count)));

        // Without an ECU all of them are asked again.
        Assert.AreEqual(engine, (await QueryMany(client, pids, null, isAsync)).Get(Pids.EngineSpeed).Ecu);
        Assert.AreEqual($"{reset} 0104050B0C0D0F 011011", string.Join(' ', adapter.Commands.TakeLast(3)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Only_asks_for_pids_of_the_ecu()
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D, 0x1D), CreateEcu(0x7E9, 0x05, 0x06, 0x07, 0x0D, 0xA4));
        using ObdClient client = ObdClient.Connect(adapter);
        EcuAddress gearbox = new(0x7E1);
        int count = adapter.Commands.Count;

        // Asking for the other ones again and again would cost a request each time.
        for (int i = 0; i < 2; i++)
        {
            ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature], gearbox);
            Assert.HasCount(3, readings.Pids);
            Assert.IsFalse(readings.TryGet(Pids.EngineSpeed, out _));
            Assert.AreEqual(0x7E9U, readings.Get(Pids.VehicleSpeed).Ecu);
        }

        Assert.AreEqual("ATSH7E1 01050D 01050D", string.Join(' ', adapter.Commands.Skip(count)));

        // The number of banks is the one of the car.
        client.QueryMany([Pids.ShortTermFuelTrimBank1, Pids.LongTermFuelTrimBank1], gearbox);
        Assert.AreEqual("0106 0107", string.Join(' ', adapter.Commands.TakeLast(2)));

        // The remaining lists are read from all ECUs, but only once.
        count = adapter.Commands.Count;
        for (int i = 0; i < 2; i++)
            Assert.AreEqual(0x7E9U, client.QueryMany([Pids.TransmissionGear, Pids.VehicleSpeed], gearbox).Get(Pids.TransmissionGear).Ecu);

        Assert.IsFalse(client.QueryMany([Pids.TransmissionGear], new EcuAddress(0x7E0)).TryGet(Pids.TransmissionGear, out _));
        Assert.AreEqual("ATSH7DF 0160 0180 01A0 ATSH7E1 010DA4 010DA4", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Remembers_for_each_ecu_if_it_can_combine()
    {
        SimulatedEcu gearbox = CreateEcu(0x7E9, 0x0C, 0x0D);
        gearbox.AnswerCombined = _ => null;
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D), gearbox);
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        for (int i = 0; i < 4; i++)
            Assert.AreEqual(0x7E9U, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(0x7E1)).Get(Pids.VehicleSpeed).Ecu);

        Assert.AreEqual("ATSH7E1 010C0D ATSH7DF 010C0D ATSH7E1 010C 010D 010C0D 010C 010D 010C0D 010C1 010D1 010C1 010D1", string.Join(' ', adapter.Commands.Skip(count)));

        count = adapter.Commands.Count;
        client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(0x7E0));
        client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]);
        Assert.AreEqual("ATSH7E0 010C0D ATSH7DF 010C0D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow("6", 0x7E1U, 0x7E8U, 0x7E9U, "ATSH7E1", "ATSH7DF", false, false)]
    [DataRow("6", 0x7E1U, 0x7E8U, 0x7E9U, "ATSH7E1", "ATSH7DF", true, true)]
    [DataRow("7", 0x18DA18F1U, 0x18DAF110U, 0x18DAF118U, "ATSHDA18F1", "ATSHDB33F1", false, true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_all_if_the_ecu_only_answers_this(string protocol, uint request, uint engine, uint gearbox, string select, string reset, bool isRejected, bool isAsync)
    {
        SimulatedEcu ecu = CreateEcu(gearbox, 0x0C, 0x0D);
        ecu.OnlyAnswersAll = true;
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(engine, 0x0C, 0x0D), ecu);
        adapter.ProtocolNumber = protocol;
        if (isRejected)
            adapter.RespondTo(select[4..], "010C0D", $"{gearbox:X}037F0111");

        TestLogger logger = new(LogLevel.Information);
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Logger = logger });
        int count = adapter.Commands.Count;

        for (int i = 0; i < 5; i++)
        {
            ObdReadings readings = await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(request), isAsync);
            foreach (Pid pid in readings.Pids)
                AssertEqual(new Reading<object?>(((IObdDecoder<object?>)pid).Decode(ecu.Values[pid.Id], default), gearbox), readings.Get(pid));
        }

        // A single missing answer could be a coincidence, so it tries several times.
        Assert.AreEqual($"{select} 010C0D {reset} 010C0D {select} 010C0D {reset} 010C0D {select} 010C0D {reset} 010C0D2 010C0D2 010C0D2", string.Join(' ', adapter.Commands.Skip(count)));
        Assert.HasCount(1, logger.Entries.Where(x => x.Message.Contains($"{gearbox:X} only answers", StringComparison.Ordinal)));

        // Others are not affected.
        count = adapter.Commands.Count;
        Assert.AreEqual(engine, (await QueryMany(client, [Pids.EngineSpeed], new EcuAddress(engine <= 0x7FF ? engine - 8 : 0x18DA10F1), isAsync)).Get(Pids.EngineSpeed).Ecu);
        Assert.HasCount(2, adapter.Commands.Skip(count));

        // The ECU doesn't answer at all, but the other one does.
        ecu.IsSilent = true;
        Assert.IsFalse((await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(request), isAsync)).TryGet(Pids.EngineSpeed, out _));
        ecu.IsSilent = false;
        Assert.AreEqual(gearbox, (await QueryMany(client, [Pids.EngineSpeed], new EcuAddress(request), isAsync)).Get(Pids.EngineSpeed).Ecu);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Continues_to_ask_a_single_ecu_after_missing_answers()
    {
        SimulatedEcu ecu = CreateEcu(0x7E9, 0x0C, 0x0D);
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D), ecu);
        using ObdClient client = ObdClient.Connect(adapter);
        EcuAddress gearbox = new(0x7E1);
        int count = adapter.Commands.Count;

        // Only the first two requests get lost.
        ecu.OnlyAnswersAll = true;
        for (int i = 0; i < 2; i++)
            Assert.AreEqual(0x7E9U, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], gearbox).Get(Pids.EngineSpeed).Ecu);

        ecu.OnlyAnswersAll = false;
        Assert.AreEqual(0x7E9U, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], gearbox).Get(Pids.EngineSpeed).Ecu);
        Assert.AreEqual("ATSH7E1 010C0D ATSH7DF 010C0D ATSH7E1 010C0D ATSH7DF 010C0D ATSH7E1 010C0D", string.Join(' ', adapter.Commands.Skip(count)));

        // Once it has answered directly, there is no reason to ask everyone.
        count = adapter.Commands.Count;
        ecu.IsSilent = true;
        for (int i = 0; i < 4; i++)
            Assert.IsFalse(client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], gearbox).TryGet(Pids.EngineSpeed, out _));

        Assert.DoesNotContain("ATSH7DF", adapter.Commands.Skip(count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reports_problems_when_asking_all_instead_of_the_ecu()
    {
        SimulatedEcu ecu = CreateEcu(0x7E9, 0x0C, 0x0D);
        ecu.OnlyAnswersAll = true;
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D), ecu);
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.RespondOnce("010C0D", "CAN ERROR");
        Assert.AreEqual(ObdError.BusError, Assert.ThrowsExactly<ObdException>(() => client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(0x7E1))).Error);
        Assert.AreEqual(0x7E9U, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(0x7E1)).Get(Pids.EngineSpeed).Ecu);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_nothing_if_the_ecu_has_no_pids(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D));
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        // Not part of the OBD standard, or it has never answered.
        foreach (EcuAddress target in (EcuAddress[])[new(0x710, 0x77A), new(0x7E1)])
            Assert.IsFalse((await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], target, isAsync)).TryGet(Pids.EngineSpeed, out _));

        // The protocol doesn't have such an address.
        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => QueryMany(client, [Pids.EngineSpeed], new EcuAddress(0x18DA10F1), isAsync));
        Assert.AreEqual(ObdError.NoData, exception.Error);
        Assert.Contains("18DA10F1", exception.Message);
        Assert.AreEqual(count, adapter.Commands.Count);
    }

    [TestMethod]
    [DataRow("1", 0xC410F1U, "41 6B", "C4 F1", "C4 F1", "ATSHC410F1 ATAL")]
    [DataRow("2", 0x6C10F1U, "48 6B", "6C F1", "6C F1", "ATSH6C10F1 ATAL")]
    [DataRow("5", 0x8210F1U, "86 F1", "84 F1", "83 F1", "ATSH8210F1 ATAL")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Asks_a_single_ecu_with_older_protocols(string protocol, uint request, string supported, string engineSpeed, string speed, string select)
    {
        bool isJ1850 = protocol != "5";
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", AddChecksum($"{supported} 10 41 00 00 18 00 00", isJ1850));
        adapter.RespondTo($"{request:X}", "010C", AddChecksum($"{engineSpeed} 10 41 0C 1A F8", isJ1850));
        adapter.RespondTo($"{request:X}", "010D", AddChecksum($"{speed} 10 41 0D 32", isJ1850));
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(50), 0x10), client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], new EcuAddress(request)).Get(Pids.VehicleSpeed));
        Assert.AreEqual($"{select} 010C 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Selects_the_ecu_again_after_a_restart_or_cancellation(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D), CreateEcu(0x7E9, 0x0C, 0x0D));
        using ObdClient client = ObdClient.Connect(adapter);
        EcuAddress gearbox = new(0x7E1);
        await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], gearbox, isAsync);

        adapter.Restart(null);
        Assert.AreEqual(0x7E9U, (await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], gearbox, isAsync)).Get(Pids.EngineSpeed).Ecu);
        Assert.AreEqual("ATSH7E1 010C0D", string.Join(' ', adapter.Commands.TakeLast(2)));

        adapter.Hold("010C0D");
        using CancellationTokenSource source = new(20);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.QueryManyAsync([Pids.EngineSpeed, Pids.VehicleSpeed], gearbox, source.Token) : client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], gearbox, source.Token));
        Assert.AreEqual(0x7E9U, (await QueryMany(client, [Pids.EngineSpeed], gearbox, isAsync)).Get(Pids.EngineSpeed).Ecu);
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow("first")]
    [DataRow("rejected")]
    [DataRow("silent")]
    [DataRow("too short")]
    [DataRow("too long")]
    [DataRow("twice")]
    [DataRow("other pid")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_cars_that_can_not_combine(string problem)
    {
        SimulatedEcu ecu = CreateEcu(0x7E8, 0x05, 0x0C, 0x0D);
        ecu.AnswerCombined = ids => problem switch
        {
            "first" => ecu.CreateAnswer(ids[..1]),
            "rejected" => [0x7F, 0x01, 0x12],
            "too short" => ecu.CreateAnswer(ids)![..^1],
            "too long" => [.. ecu.CreateAnswer(ids)!, 0x00],
            "twice" => ecu.CreateAnswer([0x05, 0x05, 0x0C]),
            "other pid" => [0x41, 0x04, 0x00],
            _ => null
        };
        SimulatedAdapter adapter = CreateAdapter(ecu);
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 5; i++)
        {
            ObdReadings readings = await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature], i % 2 == 0);
            foreach (Pid pid in readings.Pids)
                AssertEqual(((IObdDecoder<object?>)pid).Decode(ecu.Values[pid.Id], default), readings.Get(pid).Value);
        }

        // It stops trying at some point.
        Assert.AreEqual(3, adapter.Commands.Count(x => x.StartsWith("01050C0D", StringComparison.Ordinal)));
        Assert.DoesNotContain("010C0D", adapter.Commands);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Continues_to_combine_after_a_single_problem()
    {
        SimulatedEcu ecu = CreateEcu(0x7E8, 0x0C, 0x0D);
        SimulatedAdapter adapter = CreateAdapter(ecu);
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 10; i++)
        {
            int number = i;
            ecu.AnswerCombined = ids => number % 3 == 2 ? ecu.CreateAnswer(ids) : null;
            Assert.IsTrue(client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]).TryGet(Pids.EngineSpeed, out _));
        }

        Assert.AreEqual(10, adapter.Commands.Count(x => x.StartsWith("010C0D", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Uses_the_good_answer_if_the_one_of_another_ecu_is_damaged()
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D), CreateEcu(0x7E9, 0x05));
        adapter.RespondOnce("01050C0D", "7E9 03 41 05", "7E8 07 41 0C 1A F8 0D 32 55");
        adapter.RespondOnce("010C0D", "7E9 03 41 05", "7E8 06 41 0C 1A F8 0D 32");
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]);
        Assert.AreEqual(50, readings.Get(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("010C0D", string.Join(' ', adapter.Commands.Skip(count)));

        // The message of the engine is one byte too long, so none of it is used.
        Assert.IsTrue(client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature]).TryGet(Pids.EngineCoolantTemperature, out _));
        Assert.AreEqual("010C0D 01050C0D ATI 0105 010C 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow("CAN ERROR", ObdError.BusError)]
    [DataRow("UNABLE TO CONNECT", ObdError.UnableToConnect)]
    [DataRow("STOPPED", ObdError.Interrupted)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_problem_is_not_about_the_combination(string answer, ObdError error)
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D));
        adapter.RespondOnce("010C0D", answer);
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(error, Assert.ThrowsExactly<ObdException>(() => client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed])).Error);
        Assert.AreEqual("010C0D", adapter.Commands[^1]);
        Assert.IsTrue((await client.QueryManyAsync([Pids.EngineSpeed, Pids.VehicleSpeed])).TryGet(Pids.EngineSpeed, out _));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_ask_for_each_value_if_the_car_is_silent()
    {
        SimulatedEcu ecu = CreateEcu(0x7E8, 0x05, 0x0B, 0x0C, 0x0D);
        SimulatedAdapter adapter = CreateAdapter(ecu);
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        ecu.IsSilent = true;
        Assert.IsFalse(client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature, Pids.IntakeManifoldAbsolutePressure]).TryGet(Pids.EngineSpeed, out _));
        Assert.AreEqual("01050B0C0D 0105", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reports_values_that_can_not_be_read()
    {
        Pid<int> broken = new(0x0D, "Broken", 1, d => d[3]);
        using ObdClient client = ObdClient.Connect(CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D)));

        ObdReadings readings = client.QueryMany([Pids.EngineSpeed, broken]);
        Assert.IsTrue(readings.TryGet(Pids.EngineSpeed, out _));
        Assert.AreEqual(ObdError.DataError, Assert.ThrowsExactly<ObdException>(() => readings.TryGet(broken, out _)).Error);
    }

    [TestMethod]
    [DataRow("1", "48 6B 10 41 00 00 18 00 00", true)]
    [DataRow("3", "48 6B 10 41 00 00 18 00 00", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reads_the_values_separately_with_older_protocols(string protocol, string supported, bool isJ1850)
    {
        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", AddChecksum(supported, isJ1850));
        adapter.Respond("010C", AddChecksum("48 6B 10 41 0C 1A F8", isJ1850));
        adapter.Respond("010D", AddChecksum("48 6B 10 41 0D 32", isJ1850));
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        for (int i = 0; i < 3; i++)
            Assert.AreEqual(50, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]).Get(Pids.VehicleSpeed).Value.KilometersPerHour);

        // Old cars with J1850 need the pause after an answer.
        Assert.AreEqual(isJ1850 ? "010C 010D 010C 010D 010C 010D" : "010C 010D 010C 010D 010C1 010D1", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled_and_continues_after_a_restart(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter(CreateEcu(0x7E8, 0x0C, 0x0D));
        using ObdClient client = ObdClient.Connect(adapter);
        Assert.IsTrue((await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], isAsync)).TryGet(Pids.EngineSpeed, out _));

        adapter.Restart(null);
        Assert.IsTrue((await QueryMany(client, [Pids.EngineSpeed, Pids.VehicleSpeed], isAsync)).TryGet(Pids.EngineSpeed, out _));

        adapter.Hold("010C0D");
        using CancellationTokenSource source = new(20);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.QueryManyAsync([Pids.EngineSpeed, Pids.VehicleSpeed], source.Token) : client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], source.Token));
        Assert.IsTrue((await QueryMany(client, [Pids.EngineSpeed], isAsync)).TryGet(Pids.EngineSpeed, out _));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter(params SimulatedEcu[] ecus)
    {
        SimulatedAdapter adapter = new();
        foreach (SimulatedEcu ecu in ecus)
            adapter.Ecus.Add(ecu);

        return adapter;
    }

    // Every PID has different data.
    private static SimulatedEcu CreateEcu(uint id, params byte[] pids)
    {
        SimulatedEcu ecu = new(id);
        foreach (byte pid in pids)
            ecu.Values[pid] = [.. Enumerable.Range(0, GetPid(pid).Length ?? 1).Select(x => (byte)(pid + (x * 7) + id))];

        return ecu;
    }

    private static Pid GetPid(byte id) => Pids.All.Single(x => x.Id == id);

    private static async Task<ObdReadings> QueryMany(ObdClient client, IEnumerable<Pid> pids, bool isAsync) => isAsync ? await client.QueryManyAsync(pids) : client.QueryMany(pids);

    private static async Task<ObdReadings> QueryMany(ObdClient client, IEnumerable<Pid> pids, EcuAddress? target, bool isAsync) => isAsync ? await client.QueryManyAsync(pids, target) : client.QueryMany(pids, target);

    private static void AssertEqual(Reading<object?> expected, Reading<object?> actual)
    {
        Assert.AreEqual(expected.Ecu, actual.Ecu);
        AssertEqual(expected.Value, actual.Value);
    }

    private static void AssertEqual(object? expected, object? actual)
    {
        if (expected is IEnumerable)
            Assert.AreEqual(Format(expected), Format(actual));
        else
            Assert.AreEqual(expected, actual);
    }

    private static string Format(object? value) => value is IEnumerable values ? string.Join(' ', values.Cast<object>()) : $"{value}";

    private static string AddChecksum(string line, bool isJ1850)
    {
        byte[] data = Convert.FromHexString(line.Replace(" ", "", StringComparison.Ordinal));
        if (!isJ1850)
            return $"{line} {(byte)data.Sum(x => x):X2}";

        int crc = 0xFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x1D) & 0xFF : crc << 1;
        }

        return $"{line} {(byte)~crc:X2}";
    }

    #endregion
}