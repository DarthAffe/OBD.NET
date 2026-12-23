using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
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
        SimulatedAdapter adapter = new() { Protocol = protocol };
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
        adapter.Ecus.AddRange(ecus);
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