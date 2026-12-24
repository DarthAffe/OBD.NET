using System;
using System.Collections.Generic;
using System.Diagnostics;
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

[TestClass]
public class ReadFreezeFramesTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods - Reading

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_the_values_of_all_ecus(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020200", "7E9 05 42 02 00 04 20", "7E8 05 42 02 00 01 33");
        adapter.Respond("020000", "7E9 07 42 00 00 48 08 00 00", "7E8 07 42 00 00 58 18 00 01");
        adapter.Respond("020500", "7E8 04 42 05 00 7B", "7E9 04 42 05 00 32");
        adapter.Respond("020D00", "7E9 04 42 0D 00 33", "7E8 04 42 0D 00 32");
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        IReadOnlyList<FreezeFrame> frames = await Read(client, isAsync);

        Assert.AreEqual("7E8:P0133 7E9:P0420", string.Join(' ', frames.Select(x => $"{x.Ecu:X}:{x.TroubleCode}")));
        Assert.AreEqual("04 05 0C 0D 2F|05 0D", string.Join('|', frames.Select(x => string.Join(' ', x.Pids.Select(y => $"{y.Id:X2}")))));
        Assert.AreEqual("83 °C|10 °C", string.Join('|', frames.Select(x => $"{x.Get(Pids.EngineCoolantTemperature).Celsius} °C")));
        Assert.AreEqual("50 km/h|51 km/h", string.Join('|', frames.Select(x => $"{x.Get(Pids.VehicleSpeed).KilometersPerHour} km/h")));

        Assert.IsTrue(frames[0].TryGet(Pids.EngineSpeed, out RotationalSpeed speed));
        Assert.AreEqual(1726, speed.RevolutionsPerMinute);
        Assert.IsFalse(frames[1].TryGet(Pids.EngineSpeed, out _));

        // Every request contains the number of the frame.
        Assert.AreEqual("020200 020000 022000 020400 020500 020C00 020D00 022F00 020200", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_nothing_if_nothing_is_saved(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020200", "7E8 05 42 02 00 00 00", "7E9 05 42 02 00 00 00");
        await using ObdClient client = await Connect(adapter, isAsync);
        int count = adapter.Commands.Count;

        Assert.IsEmpty(await Read(client, isAsync));
        Assert.AreEqual("020200", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_ecus_that_have_saved_nothing()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020200", "7E8 05 42 02 00 01 33", "7E9 05 42 02 00 00 00", "7EA 03 7F 02 12");
        adapter.Respond("020000", "7E8 07 42 00 00 58 18 00 01", "7E9 07 42 00 00 58 1C 00 01");
        adapter.Respond("020D00", "7E9 04 42 0D 00 33", "7E8 04 42 0D 00 32");
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual(0x7E8u, frame.Ecu);
        Assert.AreEqual(50, frame.Get(Pids.VehicleSpeed).KilometersPerHour);
        Assert.AreEqual(5, frame.Pids.Count);
        Assert.AreEqual("020200 020000 022000 020400 020500 020C00 020D00 022F00 020200", GetCommands(adapter, count));
    }

    [TestMethod]
    [DataRow("2", "48 6B 10", true)]
    [DataRow("3", "48 6B 10", false)]
    [DataRow("5", "87 F1 10", false)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_older_protocols(string protocol, string header, bool isJ1850)
    {
        // The length is part of the header of KWP.
        string GetHeader(int length) => header.Replace("87", $"8{length}", StringComparison.Ordinal);

        SimulatedAdapter adapter = new() { ProtocolNumber = protocol };
        adapter.Respond("0100", MessageChecksum.Add($"{GetHeader(6)} 41 00 BE 3E B8 10", isJ1850));
        adapter.Respond("020200", MessageChecksum.Add($"{GetHeader(5)} 42 02 00 01 33", isJ1850));
        adapter.Respond("020000", MessageChecksum.Add($"{GetHeader(7)} 42 00 00 40 18 00 00", isJ1850));
        adapter.Respond("020C00", MessageChecksum.Add($"{GetHeader(5)} 42 0C 00 1A F8", isJ1850));
        adapter.Respond("020D00", MessageChecksum.Add($"{GetHeader(4)} 42 0D 00 32", isJ1850));
        await using ObdClient client = await Connect(adapter, true);

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual("10:P0133", $"{frame.Ecu:X}:{frame.TroubleCode}");
        Assert.AreEqual(1726, frame.Get(Pids.EngineSpeed).RevolutionsPerMinute);
        Assert.AreEqual(50, frame.Get(Pids.VehicleSpeed).KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_scale_of_the_car()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 13");
        adapter.Respond("0120", "7E8 06 41 20 00 00 00 01");
        adapter.Respond("0140", "7E8 06 41 40 00 02 00 00");
        adapter.Respond("014F", "7E8 06 41 4F 00 00 00 FF");
        adapter.Respond("020000", "7E8 07 42 00 00 40 20 00 00");
        adapter.Respond("020B00", "7E8 04 42 0B 00 65");
        await using ObdClient client = await Connect(adapter, true);

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual(1010, frame.Get(Pids.IntakeManifoldAbsolutePressure).Kilopascals);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_pids_of_the_options()
    {
        Pid<int> own = new(0x0D, "Own speed", 1, d => d[0] * 2);
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await ObdClient.ConnectAsync(adapter, new ObdClientOptions { Pids = [own, Pids.EngineSpeed] });

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual("PID 04, PID 05, Engine speed, Own speed, PID 2F", string.Join(", ", frame.Pids.Select(x => x.Name)));
        Assert.AreEqual(100, frame.Get((Pid)own));
        Assert.IsTrue(frame.TryGet(frame.Pids[1], out object? value));
        Assert.AreEqual("7B", Convert.ToHexString([.. (IEnumerable<byte>)value!]));
        Assert.IsFalse(frame.TryGet((Pid)Pids.EngineOilTemperature, out value));
        Assert.IsNull(value);
        Assert.ThrowsExactly<ArgumentNullException>(() => frame.Get((Pid)null!));
    }

    #endregion

    #region Methods - Problems

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_car_does_not_tell_if_something_is_saved(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);

        adapter.Respond("020200", "NO DATA");
        await AssertFails(ObdError.NoData, client, isAsync);

        adapter.Respond("020200", "7E8 03 7F 02 11");
        await AssertFails(ObdError.Rejected, client, isAsync);

        // The answer of the second ECU is incomplete.
        adapter.Respond("020200", "7E8 05 42 02 00 01 33", "7E9 05 42 02");
        await AssertFails(ObdError.DataError, client, isAsync);

        adapter.Respond("020200", "7E8 04 42 02 00 01");
        await AssertFails(ObdError.DataError, client, isAsync);
    }

    [TestMethod]
    [DataRow("7E8 05 42 02")]
    [DataRow("7E8 03 7F 02 21")]
    [DataRow("7E8 04 41 0C 1A F8")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_again_for_the_trouble_code(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.RespondOnce("020200", answer);

        Assert.AreEqual("P0133", $"{(await client.ReadFreezeFramesAsync()).Single().TroubleCode}");
    }

    [TestMethod]
    [DataRow("NO DATA")]
    [DataRow("7E8 05 42 0C")]
    [DataRow("7E8 03 7F 02 21")]
    [DataRow("7E8 04 41 0C 1A F8")]
    [DataRow("BUFFER FULL")]
    [DataRow("?")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Shows_which_values_are_missing(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        adapter.RespondOnce("020C00", answer);
        Assert.AreEqual(1726, (await client.ReadFreezeFramesAsync()).Single().Get(Pids.EngineSpeed).RevolutionsPerMinute);

        adapter.Respond("020C00", answer);
        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.Contains(Pids.EngineSpeed, frame.Pids);
        Assert.IsFalse(frame.TryGet(Pids.EngineSpeed, out _));
        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => frame.Get(Pids.EngineSpeed)).Error);
        Assert.AreEqual(50, frame.Get(Pids.VehicleSpeed).KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Asks_again_if_one_ecu_is_missing()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020200", "7E8 05 42 02 00 01 33", "7E9 05 42 02 00 04 20");
        adapter.Respond("020000", "7E8 07 42 00 00 40 08 00 00", "7E9 07 42 00 00 40 08 00 00");
        adapter.RespondOnce("020000", "7E8 07 42 00 00 40 08 00 00");
        adapter.Respond("020D00", "7E8 04 42 0D 00 32", "7E9 04 42 0D 00 33");
        adapter.RespondOnce("020D00", "7E8 04 42 0D", "7E9 04 42 0D 00 33");
        await using ObdClient client = await Connect(adapter, true);

        IReadOnlyList<FreezeFrame> frames = await client.ReadFreezeFramesAsync();

        Assert.AreEqual("50 51", string.Join(' ', frames.Select(x => x.Get(Pids.VehicleSpeed).KilometersPerHour)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_list_of_the_values_is_damaged()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        adapter.RespondOnce("022000", "7E8 07 42 20");
        Assert.AreEqual(5, (await client.ReadFreezeFramesAsync()).Single().Pids.Count);

        adapter.Respond("022000", "7E8 07 42 20");
        await AssertFails(ObdError.DataError, client, true);

        // One of two ECUs.
        adapter.Respond("020200", "7E8 05 42 02 00 01 33", "7E9 05 42 02 00 04 20");
        adapter.Respond("020000", "7E8 07 42 00 00 40 08 00 00", "7E9 07 42 00");
        await AssertFails(ObdError.DataError, client, true);
    }

    [TestMethod]
    [DataRow("NO DATA")]
    [DataRow("7E8 03 7F 02 12")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_the_trouble_code_if_the_ecu_has_no_list(string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020000", answer);
        await using ObdClient client = await Connect(adapter, true);

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual("P0133", $"{frame.TroubleCode}");
        Assert.IsEmpty(frame.Pids);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_connection_to_the_car_is_lost()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        adapter.RespondOnce("020C00", "CAN ERROR");
        await AssertFails(ObdError.BusError, client, true);

        // The ignition is turned off after the first request. Without the check at the end, this would only look like missing values.
        adapter.AnswerDelay = () =>
        {
            foreach (string command in new[] { "020200", "020000", "022000", "020400", "020500", "020C00", "020D00", "022F00" })
                adapter.Respond(command, "NO DATA");

            return TimeSpan.Zero;
        };
        await AssertFails(ObdError.NoData, client, true);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Tells_if_a_value_can_not_be_read()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("020C00", "7E8 04 42 0C 00 1A");
        await using ObdClient client = await Connect(adapter, true);

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual(ObdError.DataError, Assert.ThrowsExactly<ObdException>(() => frame.TryGet(Pids.EngineSpeed, out _)).Error);
        Assert.AreEqual(50, frame.Get(Pids.VehicleSpeed).KilometersPerHour);
    }

    #endregion

    #region Methods - Changes while reading

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Starts_again_if_the_freeze_frame_is_replaced()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce("020200", "7E8 05 42 02 00 04 20");
        adapter.RespondOnce("020D00", "7E8 04 42 0D 00 64");
        await using ObdClient client = await Connect(adapter, true);

        FreezeFrame frame = (await client.ReadFreezeFramesAsync()).Single();

        Assert.AreEqual("P0133", $"{frame.TroubleCode}");
        Assert.AreEqual(50, frame.Get(Pids.VehicleSpeed).KilometersPerHour);

        // The codes were cleared.
        adapter.RespondOnce("020200", "7E8 05 42 02 00 04 20");
        adapter.Respond("020200", "7E8 05 42 02 00 00 00");
        Assert.IsEmpty(await client.ReadFreezeFramesAsync());
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Gives_up_if_the_freeze_frame_is_replaced_again_and_again()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int number = 0;
        adapter.AnswerDelay = () =>
        {
            adapter.Respond("020200", $"7E8 05 42 02 00 01 {++number:X2}");
            return TimeSpan.Zero;
        };

        await AssertFails(ObdError.DataError, client, true);
        Assert.AreEqual(3, adapter.Commands.Count(x => x == "020200"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lets_other_queries_run_in_between()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("010D", "7E8 03 41 0D 21");
        await using ObdClient client = await Connect(adapter, true);
        adapter.AnswerDelay = () => TimeSpan.FromMilliseconds(20);

        Task<IReadOnlyList<FreezeFrame>> task = client.ReadFreezeFramesAsync();
        Assert.AreEqual(33, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);

        Assert.HasCount(1, await task);
        Assert.IsLessThan(adapter.Commands.Count - 5, adapter.Commands.ToList().IndexOf("010D"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_asynchronous_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        // This only affects asynchronous writes.
        adapter.WriteDelay = TimeSpan.FromMilliseconds(50);
        Stopwatch time = Stopwatch.StartNew();
        await client.ReadFreezeFramesAsync();
        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(350), time.Elapsed);

        // This time only the trouble code is read.
        adapter.Respond("020200", "7E8 05 42 02 00 00 00");
        adapter.WriteDelay = TimeSpan.FromMilliseconds(300);
        time.Restart();
        await client.ReadFreezeFramesAsync();
        Assert.IsGreaterThan(TimeSpan.FromMilliseconds(250), time.Elapsed);
    }

    #endregion

    #region Methods - Cancelling and metrics

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);
        adapter.Hold("020C00");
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

        await client.ReadFreezeFramesAsync();
        adapter.Respond("020200", "NO DATA");
        await AssertFails(ObdError.NoData, client, true);

        Assert.AreEqual("obd.operation.name=ReadFreezeFrames|obd.operation.name=ReadFreezeFrames error.type=NoData", metrics.GetTags("obd.client.operations"));
    }

    #endregion

    #region Methods - Helpers

    // One ECU that has saved the PIDs 04, 05, 0C, 0D and 2F.
    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("020200", "7E8 05 42 02 00 01 33");
        adapter.Respond("020000", "7E8 07 42 00 00 58 18 00 01");
        adapter.Respond("022000", "7E8 07 42 20 00 00 02 00 00");
        adapter.Respond("020400", "7E8 04 42 04 00 80");
        adapter.Respond("020500", "7E8 04 42 05 00 7B");
        adapter.Respond("020C00", "7E8 05 42 0C 00 1A F8");
        adapter.Respond("020D00", "7E8 04 42 0D 00 32");
        adapter.Respond("022F00", "7E8 04 42 2F 00 FF");
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync) => isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter);

    private static async Task<IReadOnlyList<FreezeFrame>> Read(ObdClient client, bool isAsync, CancellationToken cancellationToken = default)
        => isAsync ? await client.ReadFreezeFramesAsync(cancellationToken) : client.ReadFreezeFrames(cancellationToken);

    private static async Task AssertFails(ObdError error, ObdClient client, bool isAsync)
        => Assert.AreEqual(error, (await Assert.ThrowsExactlyAsync<ObdException>(() => Read(client, isAsync))).Error);

    private static string GetCommands(SimulatedAdapter adapter, int skippedCount) => string.Join(' ', adapter.Commands.Skip(skippedCount));

    #endregion
}