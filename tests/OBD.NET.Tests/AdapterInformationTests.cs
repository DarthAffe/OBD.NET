using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests;

/// <summary>
/// Things the adapter knows without asking the car.
/// </summary>
[TestClass]
public class AdapterInformationTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods - Values

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reads_voltage_and_ignition(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(Voltage.FromVolts(12.6), await ReadVoltage(client, isAsync));
        Assert.IsTrue(await ReadIgnition(client, isAsync));

        adapter.Respond("ATIGN", "OFF");
        Assert.IsFalse(await ReadIgnition(client, isAsync));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATRV ATIGN ATIGN 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow("12.6V", 12.6)]
    [DataRow("9.0V", 9.0)]
    [DataRow("12.34", 12.34)]
    [DataRow(" 14.1 V ", 14.1)]
    [DataRow("0.0V", 0.0)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Understands_voltages(string answer, double expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("ATRV", answer);
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(expected, client.ReadBatteryVoltage().Volts, 1e-9);
    }

    [TestMethod]
    [DataRow("ATRV", "?", ObdError.UnknownCommand)]
    [DataRow("ATRV", "--.--", ObdError.UnexpectedResponse)]
    [DataRow("ATRV", "1,234V", ObdError.UnexpectedResponse)]
    [DataRow("ATRV", "-1.0V", ObdError.UnexpectedResponse)]
    [DataRow("ATRV", "", ObdError.UnexpectedResponse)]
    [DataRow("ATIGN", "?", ObdError.UnknownCommand)]
    [DataRow("ATIGN", "OK", ObdError.UnexpectedResponse)]
    [DataRow("ATIGN", "LV RESET", ObdError.AdapterReset)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reports_unusable_answers(string command, string answer, ObdError expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond(command, answer);
        using ObdClient client = ObdClient.Connect(adapter);

        foreach (bool isAsync in new[] { false, true })
        {
            ObdException exception = command == "ATRV" ? await Assert.ThrowsExactlyAsync<ObdException>(() => ReadVoltage(client, isAsync))
                                                       : await Assert.ThrowsExactlyAsync<ObdException>(() => ReadIgnition(client, isAsync));
            Assert.AreEqual(expected, exception.Error);
        }

        // The connection to the car is not affected.
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Skips_an_answer_that_belongs_to_something_else()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        int count = adapter.Commands.Count;
        adapter.RespondOnce("ATRV", "OK");
        Assert.AreEqual(ObdError.UnexpectedResponse, Assert.ThrowsExactly<ObdException>(() => client.ReadBatteryVoltage()).Error);
        Assert.AreEqual(12.6, client.ReadBatteryVoltage().Volts, 1e-9);

        // Checks that nothing else arrives before it continues.
        Assert.AreEqual("ATRV ATI ATRV", string.Join(' ', adapter.Commands.Skip(count)));
    }

    #endregion

    #region Methods - Information

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Describes_an_elm327(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(new AdapterInformation("ELM327", null, "ELM327", "2.2", "ELM327 v2.2"), await ReadInformation(client, isAsync));
        Assert.AreEqual("ATI STI", string.Join(' ', adapter.Commands.Skip(count)));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    // The answers of a real adapter, including the space at the end.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Describes_an_obdlink(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("ATI", "ELM327 v1.3a");
        adapter.Respond("STI", "STN1130 v3.3.0 ");
        adapter.Respond("STDI", "OBDLink SX r2.2");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(new AdapterInformation("OBDLink SX", "2.2", "STN1130", "3.3.0", "ELM327 v1.3a"), await ReadInformation(client, isAsync));
    }

    [TestMethod]
    [DataRow("ELM327 v2.2", null, null, "ELM327||ELM327|2.2")]
    [DataRow("OBDII V1.5", null, null, "OBDII||OBDII|1.5")]
    [DataRow("Some adapter", null, null, "Some adapter||Some adapter|")]
    [DataRow("Some very old one", null, null, "Some very old one||Some very old one|")]
    [DataRow("A very old one v1.0", null, null, "A very old one||A very old one|1.0")]
    [DataRow("ELM327  v1.5", null, null, "ELM327||ELM327|1.5")]
    [DataRow("Adapter v", null, null, "Adapter v||Adapter v|")]
    [DataRow(" v1.0", null, null, " v1.0|| v1.0|")]
    [DataRow("ELM327 v1.3a", "STN2232 v5.10.3", "OBDLink MX+ r3.2.1", "OBDLink MX+|3.2.1|STN2232|5.10.3")]
    [DataRow("ELM327 v1.3a", "STN1110 v4.2.0", null, "STN1110||STN1110|4.2.0")]
    [DataRow("ELM327 v1.3a", "STN1110 v4.2.0", "My reader", "My reader||STN1110|4.2.0")]
    public void Splits_names_and_versions(string identification, string? firmware, string? device, string expected)
    {
        AdapterInformation information = AdapterInformation.Create(identification, firmware, device);
        Assert.AreEqual(expected, $"{information.Model}|{information.HardwareVersion}|{information.Chip}|{information.FirmwareVersion}");
        Assert.AreEqual(identification, information.CompatibleWith);
    }

    [TestMethod]
    [DataRow("?", ObdError.UnknownCommand)]
    [DataRow("", ObdError.UnexpectedResponse)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Reports_an_adapter_without_identification(string answer, ObdError expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Respond("ATI", answer);
        Assert.AreEqual(expected, Assert.ThrowsExactly<ObdException>(() => client.ReadAdapterInformation()).Error);
    }

    #endregion

    #region Methods - Recovery

    // The next request to the car would fail, because the adapter searches for it again.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_without_the_car(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Respond("010D", "UNABLE TO CONNECT");
        adapter.Respond("0100", "UNABLE TO CONNECT");
        Assert.AreEqual(ObdError.UnableToConnect, Assert.ThrowsExactly<ObdException>(() => client.Query(Pids.VehicleSpeed)).Error);
        int count = adapter.Commands.Count;

        Assert.AreEqual(12.6, (await ReadVoltage(client, isAsync)).Volts, 1e-9);
        Assert.IsTrue(await ReadIgnition(client, isAsync));
        Assert.AreEqual("ELM327", (await ReadInformation(client, isAsync)).Model);
        Assert.AreEqual("ATRV ATIGN ATI STI", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_a_restart(bool isAsync)
    {
        TestLogger logger = new(LogLevel.Warning);
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { Logger = logger });
        int count = adapter.Commands.Count;

        // The answers are right, even though the settings are lost.
        adapter.Restart(null);
        Assert.AreEqual(12.6, (await ReadVoltage(client, isAsync)).Volts, 1e-9);
        Assert.IsTrue(await ReadIgnition(client, isAsync));
        Assert.AreEqual("ATRV ATIGN", string.Join(' ', adapter.Commands.Skip(count)));

        // Only reported once.
        Assert.AreEqual("AdapterRestarted", logger.GetEvents(LogLevel.Trace));
        AssertSetsUpAgain(client, adapter);
    }

    [TestMethod]
    [DataRow(false, SimulatedAdapter.Version)]
    [DataRow(true, SimulatedAdapter.Version)]
    [DataRow(true, "LV RESET")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Repeats_a_command_that_was_interrupted_by_a_restart(bool isAsync, string banner)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        adapter.RespondOnce("ATRV", "", "", banner);
        Assert.AreEqual(12.6, (await ReadVoltage(client, isAsync)).Volts, 1e-9);
        Assert.AreEqual("ATRV ATI ATRV", string.Join(' ', adapter.Commands.Skip(count)));

        AssertSetsUpAgain(client, adapter);
    }

    // The startup banner looks like the answer to ATI. The real one could still arrive and must not be taken for the next answer.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_not_confused_by_the_startup_banner(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("STI", "STN1130 v3.3.0");
        adapter.Respond("STDI", "OBDLink SX r2.2");
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        adapter.RespondOnce("ATI", "", "", SimulatedAdapter.Version);
        Assert.AreEqual(new AdapterInformation("OBDLink SX", "2.2", "STN1130", "3.3.0", "ELM327 v2.2"), await ReadInformation(client, isAsync));
        Assert.AreEqual("ATI ATI STI STDI", string.Join(' ', adapter.Commands.Skip(count)));
    }

    // Here the echo doesn't mean that the adapter has restarted.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Accepts_an_adapter_that_always_echoes()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.AlwaysEchoes = true;
        using ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        Assert.AreEqual(12.6, client.ReadBatteryVoltage().Volts, 1e-9);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATRV 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Keeps_the_selected_ecu()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "221940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);
        ObdCommand<byte> command = new(0x22, [0x19, 0x40], "Test", 1, d => d[0], new EcuAddress(0x7E1));

        client.Query(command);
        int count = adapter.Commands.Count;
        client.ReadBatteryVoltage();
        Assert.AreEqual(0x5A, client.Query(command).Value);
        Assert.AreEqual("ATRV 221940", string.Join(' ', adapter.Commands.Skip(count)));
    }

    #endregion

    #region Methods - Waiting and stopping

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_async_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);

        adapter.Hold("ATRV");
        Task<Voltage> task = client.ReadBatteryVoltageAsync();
        Assert.IsFalse(task.IsCompleted);

        while (adapter.Commands[^1] != "ATRV")
            await Task.Delay(1);

        adapter.Send("12.6V\r\r>");
        Assert.AreEqual(12.6, (await task).Volts, 1e-9);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_start_after_dispose()
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = ObdClient.Connect(adapter);

        adapter.Hold("010D");
        Task<Reading<Speed>> current = client.QueryAsync(Pids.VehicleSpeed);
        Task<Voltage> waiting = client.ReadBatteryVoltageAsync();
        while (adapter.Commands[^1] != "010D")
            await Task.Delay(1);

        // Marks the client as disposed right away and then waits for the current request.
        Task dispose = client.DisposeAsync().AsTask();
        adapter.Send("7E8 03 41 0D 32\r\r>");

        Assert.AreEqual(50, (await current).Value.KilometersPerHour);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting);
        await dispose;
        Assert.DoesNotContain("ATRV", adapter.Commands);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_after_dispose_or_cancelling(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = ObdClient.Connect(adapter);
        int count = adapter.Commands.Count;

        CancellationToken cancelled = new(true);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.ReadBatteryVoltageAsync(cancelled) : client.ReadBatteryVoltage(cancelled));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.ReadIgnitionStateAsync(cancelled) : client.ReadIgnitionState(cancelled));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = isAsync ? await client.ReadAdapterInformationAsync(cancelled) : client.ReadAdapterInformation(cancelled));
        Assert.HasCount(count, adapter.Commands);

        // A failed call must not keep the others waiting.
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);

        client.Dispose();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => ReadVoltage(client, isAsync));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => ReadIgnition(client, isAsync));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => ReadInformation(client, isAsync));
    }

    #endregion

    #region Methods - Helper

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 00 08 00 00");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    private static void AssertSetsUpAgain(ObdClient client, SimulatedAdapter adapter)
    {
        int count = adapter.Commands.Count;
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("ATD", adapter.Commands[count]);
    }

    private static async Task<Voltage> ReadVoltage(ObdClient client, bool isAsync) => isAsync ? await client.ReadBatteryVoltageAsync() : client.ReadBatteryVoltage();

    private static async Task<bool> ReadIgnition(ObdClient client, bool isAsync) => isAsync ? await client.ReadIgnitionStateAsync() : client.ReadIgnitionState();

    private static async Task<AdapterInformation> ReadInformation(ObdClient client, bool isAsync) => isAsync ? await client.ReadAdapterInformationAsync() : client.ReadAdapterInformation();

    #endregion
}