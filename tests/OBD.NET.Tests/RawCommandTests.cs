using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests;

[TestClass]
public class RawCommandTests
{
    #region Constants

    private const int Timeout = 20_000;

    // Everything the client sends to bring the adapter into a known state without asking the car.
    private const string Reset = "ATD ATE0 ATL0 ATS0 ATD0 ATM0 ATH1";

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_the_answer_as_text(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("STDI", "OBDLink SX r4.2");
        adapter.Respond("0902", "7E8 10 14 49 02 01 31", "", "7E8 21 41 42 43");
        await using ObdClient client = await Connect(adapter, isAsync);

        Assert.AreEqual("OBDLink SX r4.2", await Send(client, "STDI", isAsync));
        Assert.AreEqual("12.6V", await Send(client, " at rv ", isAsync));
        Assert.AreEqual("7E8 10 14 49 02 01 31\n7E8 21 41 42 43", await Send(client, "09 02", isAsync));
    }

    // The app has to look at the text itself, because only it knows what to expect.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_errors_of_the_adapter_as_text()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("?", await client.SendRawCommandAsync("ATXYZ"));
        Assert.AreEqual("NO DATA", await client.SendRawCommandAsync("01FF"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_the_text_unchanged()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.ReceivedCount;

        await client.SendRawCommandAsync("01 0C");

        // The first command only checks if the adapter has restarted.
        Assert.AreEqual("ATDPN\r01 0C\r".Length, adapter.ReceivedCount - count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Uses_the_given_timeout(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);
        adapter.Hold("ATMA");

        Stopwatch time = Stopwatch.StartNew();
        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => Send(client, "ATMA", isAsync, TimeSpan.FromMilliseconds(100)));

        // Without it this would take ten seconds.
        Assert.IsLessThan(TimeSpan.FromSeconds(8), time.Elapsed);
        Assert.AreEqual(ObdError.Timeout, exception.Error);
        Assert.AreEqual(3000, client.Query(Pids.EngineSpeed).Value.RevolutionsPerMinute);
    }

    // Only asynchronous writes are delayed by the simulator.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_block_asynchronous_callers()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.WriteDelay = TimeSpan.FromMilliseconds(500);

        Task<string> task = client.SendRawCommandAsync("ATRV");

        Assert.IsFalse(task.IsCompleted);
        Assert.AreEqual("12.6V", await task);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_measured(bool isAsync)
    {
        using TestMetrics metrics = new();
        ObdClientOptions options = new() { AllowUnrestrictedCommands = true, Metrics = metrics.Metrics };
        await using ObdClient client = await ObdClient.ConnectAsync(CreateAdapter(), options);

        await Send(client, "ATRV", isAsync);

        Assert.AreEqual("obd.operation.name=Connect|obd.operation.name=SendRawCommand", metrics.GetTags("obd.client.operations"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.Hold("ATMA");
        using CancellationTokenSource stop = new(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.SendRawCommandAsync("ATMA", cancellationToken: stop.Token));

        Assert.AreEqual("12.6V", await client.SendRawCommandAsync("ATRV"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_the_client_is_disposed()
    {
        ObdClient client = await Connect(CreateAdapter(), true);
        await client.DisposeAsync();

        Assert.ThrowsExactly<ObjectDisposedException>(() => client.SendRawCommand("ATRV"));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.SendRawCommandAsync("ATRV"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_send_a_waiting_command_after_disposing()
    {
        SimulatedAdapter adapter = CreateAdapter();
        ObdClient client = await Connect(adapter, true);
        adapter.Hold("010C");
        Task<string> first = client.SendRawCommandAsync("010C");
        Task<string> second = client.SendRawCommandAsync("2F0101");
        while (!adapter.Commands.Contains("010C"))
            await Task.Delay(5);

        ValueTask dispose = client.DisposeAsync();
        adapter.Send("NO DATA\r\r>");

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => second);
        await dispose;
        await ((Task)first).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Assert.DoesNotContain("2F0101", adapter.Commands);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_while_listening_to_the_bus()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Monitor("1A0 01");
        await using ObdClient client = await Connect(adapter, true);

        foreach (CanFrame _ in client.MonitorCan())
        {
            ObdException exception = Assert.ThrowsExactly<ObdException>(() => client.SendRawCommand("ATRV"));
            Assert.AreEqual(ObdError.AdapterBusy, exception.Error);
            break;
        }

        Assert.AreEqual("12.6V", client.SendRawCommand("ATRV"));
    }

    #endregion

    #region Methods - Safety

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_nothing_without_permission()
    {
        foreach (ObdClientOptions? options in new[] { null, new ObdClientOptions(), new ObdClientOptions { AllowClearTroubleCodes = true } })
        {
            SimulatedAdapter adapter = CreateAdapter();
            await using ObdClient client = await ObdClient.ConnectAsync(adapter, options);
            int count = adapter.ReceivedCount;

            foreach (string command in new[] { "ATRV", "010C", "04", "ATZ" })
            {
                Assert.ThrowsExactly<InvalidOperationException>(() => client.SendRawCommand(command));
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.SendRawCommandAsync(command));
            }

            Assert.AreEqual(count, adapter.ReceivedCount);
        }
    }

    // A line break would send two commands at once, and an empty one would repeat the last command.
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("ATRV\r")]
    [DataRow("ATRV\r04")]
    [DataRow("ATRV\n")]
    [DataRow("AT\0RV")]
    [DataRow("AT\u007FRV")]
    [DataRow("ATRVä")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_text_the_adapter_would_misunderstand(string? command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.ReceivedCount;

        Assert.Throws<ArgumentException>(() => client.SendRawCommand(command!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendRawCommandAsync(command!));

        Assert.AreEqual(count, adapter.ReceivedCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Refuses_invalid_timeouts()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        foreach (TimeSpan timeout in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1), TimeSpan.FromDays(2) })
        {
            ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => client.SendRawCommand("ATRV", timeout));
            Assert.AreEqual("timeout", exception.ParamName);
        }
    }

    #endregion

    #region Methods - Settings

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_settings_of_the_app_between_raw_commands()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "2101", "7E9 03 61 01 05");
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        await client.SendRawCommandAsync("ATSH7E1");
        await client.ReadBatteryVoltageAsync();

        Assert.AreEqual("7E9 03 61 01 05", await client.SendRawCommandAsync("2101"));
        Assert.AreEqual("ATDPN ATSH7E1 ATRV ATDPN 2101", GetCommands(adapter, count));

        // The settings are still not the ones of the library.
        Assert.AreEqual(3000, client.Query(Pids.EngineSpeed).Value.RevolutionsPerMinute);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sets_up_the_adapter_again_for_the_next_query(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);

        foreach (string command in new[] { "ATSH7E1", "ATH0", "ATE1", "ATZ", "ATCM000", "ATXYZ" })
        {
            await Send(client, command, isAsync);
            int count = adapter.Commands.Count;

            Assert.AreEqual(3000, client.Query(Pids.EngineSpeed).Value.RevolutionsPerMinute);
            Assert.StartsWith($"{Reset} ATTP0 0100 ATDPN 010C", GetCommands(adapter, count));

            // Only once.
            count = adapter.Commands.Count;
            client.Query(Pids.EngineSpeed);
            Assert.StartsWith("010C", GetCommands(adapter, count));
        }
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sets_up_the_adapter_again_after_a_command_without_an_answer()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.Lose("ATSH7E1");

        await Assert.ThrowsExactlyAsync<ObdException>(() => client.SendRawCommandAsync("ATSH7E1", TimeSpan.FromMilliseconds(50)));
        int count = adapter.Commands.Count;
        await client.QueryAsync(Pids.EngineSpeed);

        Assert.Contains($"{Reset} ATTP0 0100 ATDPN 010C", GetCommands(adapter, count));
    }

    // Requests to the car don't change the adapter, so the following queries stay fast.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Requests_to_the_car_need_no_new_setup()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        await client.SendRawCommandAsync("010C");
        await client.QueryAsync(Pids.EngineSpeed);

        Assert.AreEqual("ATDPN 010C 010C", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Starts_without_the_ecu_of_the_last_query()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "22F190", "7E9 04 62 F1 90 05");
        await using ObdClient client = await Connect(adapter, true);
        await client.QueryAsync(new ObdCommand<int>(0x22, [0xF1, 0x90], "Test", 1, d => d[0], new EcuAddress(0x7E1)));

        Assert.AreEqual("7E8 04 41 0C 2E E0", await client.SendRawCommandAsync("010C"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Queries_end_the_settings_of_the_app()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "22F190", "7E9 04 62 F1 90 05");
        await using ObdClient client = await Connect(adapter, true);
        await client.SendRawCommandAsync("ATSH7E2");
        await client.QueryAsync(new ObdCommand<int>(0x22, [0xF1, 0x90], "Test", 1, d => d[0], new EcuAddress(0x7E1)));

        Assert.AreEqual("7E8 04 41 0C 2E E0", await client.SendRawCommandAsync("010C"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_that_the_car_is_gone()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.RespondOnce("010C", "UNABLE TO CONNECT");

        Assert.AreEqual("UNABLE TO CONNECT", await client.SendRawCommandAsync("010C"));
        int count = adapter.Commands.Count;

        // This has to work without the car.
        adapter.Respond("0100", "UNABLE TO CONNECT");
        Assert.AreEqual("12.6V", await client.SendRawCommandAsync("ATRV"));
        Assert.AreEqual($"{Reset} ATTP6 ATRV", GetCommands(adapter, count));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Connects_to_the_car_again_for_a_request()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        adapter.RespondOnce("010C", "UNABLE TO CONNECT");
        await client.SendRawCommandAsync("010C");
        int count = adapter.Commands.Count;

        await client.SendRawCommandAsync("010C");

        Assert.AreEqual($"{Reset} ATTP0 0100 ATDPN 010C", GetCommands(adapter, count));
    }

    #endregion

    #region Methods - Restart

    [TestMethod]
    [DataRow("ATI")]
    [DataRow("ATZ")]
    [DataRow("ATWS")]
    [DataRow("AT@1")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Commands_that_return_the_version_are_no_restart(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("AT@1", SimulatedAdapter.Version);
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual(SimulatedAdapter.Version, await client.SendRawCommandAsync(command));
    }

    [TestMethod]
    [DataRow("ATE1")]
    [DataRow("ATD")]
    [DataRow("at z")]
    [DataRow("ATWS")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task The_echo_can_be_turned_on(string command)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        await client.SendRawCommandAsync(command);

        Assert.AreEqual("12.6V", await client.SendRawCommandAsync(" ATRV "));
        Assert.AreEqual("OK", await client.SendRawCommandAsync("ATSH7E1"));
        Assert.AreEqual("12.6V", await client.SendRawCommandAsync("ATRV"));
    }

    // The settings of the library are restored without help, so nobody has to know.
    [TestMethod]
    [DataRow("ATRV", "12.6V")]
    [DataRow("010C", "7E8 04 41 0C 2E E0")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Recovers_from_an_earlier_restart(string command, string expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);

        adapter.Restart(null);

        Assert.AreEqual(expected, await client.SendRawCommandAsync(command));
        Assert.AreEqual(1, adapter.Commands.Count(x => x == command));
    }

    // Otherwise the request would reach all ECUs instead of the one the app has selected.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_send_a_request_if_the_settings_of_the_app_are_lost(bool isAsync, bool readsVoltage)
    {
        foreach (string? voltage in new[] { null, "LV RESET" })
        {
            SimulatedAdapter adapter = CreateAdapter();
            await using ObdClient client = await Connect(adapter, isAsync);
            await Send(client, "ATSH7E1", isAsync);
            adapter.Restart(null);

            // Also notices the restart, but the app doesn't get to know it.
            if (voltage != null)
                adapter.RespondOnce("ATRV", voltage);
            if (readsVoltage)
                await client.ReadBatteryVoltageAsync();

            ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => Send(client, "2F0101", isAsync));

            Assert.AreEqual(ObdError.AdapterReset, exception.Error);
            Assert.DoesNotContain("2F0101", adapter.Commands);

            // The app knows it now and can start again.
            adapter.RespondTo("7E1", "2F0101", "7E9 01 6F");
            await Send(client, "ATSH7E1", isAsync);
            Assert.AreEqual("7E9016F", (await Send(client, "2F0101", isAsync)).Replace(" ", "", StringComparison.Ordinal));
        }
    }

    // Scripts for other libraries usually start like this.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_a_restart_after_the_app_has_turned_off_the_echo_again()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        foreach (string command in new[] { "ATZ", "ATE0", "ATSH7E1" })
            await client.SendRawCommandAsync(command);

        adapter.Restart(null);

        await Assert.ThrowsExactlyAsync<ObdException>(() => client.SendRawCommandAsync("2F0101"));
        Assert.DoesNotContain("2F0101", adapter.Commands);
    }

    [TestMethod]
    [DataRow("2F0101", "LV RESET")]
    [DataRow("2F0101", SimulatedAdapter.Version)]
    [DataRow("ATSH7E1", "LV RESET")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_repeat_a_command_after_a_restart(string command, string answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondOnce(command, answer);
        await using ObdClient client = await Connect(adapter, true);

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.SendRawCommandAsync(command));

        Assert.AreEqual(ObdError.AdapterReset, exception.Error);
        Assert.Contains(answer, exception.Response!);
        Assert.AreEqual(1, adapter.Commands.Count(x => x == command));

        // Starts with the settings of the library again.
        int count = adapter.Commands.Count;
        await client.SendRawCommandAsync("ATRV");

        // More could still arrive, so it has to ask for the version until the adapter is quiet.
        Assert.AreEqual($"ATI {Reset} ATTP6 ATRV", GetCommands(adapter, count));
    }

    // The banner of the restart could arrive at any time.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_until_the_adapter_is_quiet_after_an_earlier_restart()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        int count = adapter.Commands.Count;

        adapter.Restart(null);
        await client.SendRawCommandAsync("ATRV");

        Assert.AreEqual($"ATDPN ATI {Reset} ATTP6 ATRV", GetCommands(adapter, count));
    }

    // Between the check and the command itself.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_a_restart_at_the_last_moment()
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, true);
        bool hasRestarted = false;
        adapter.AnswerDelay = () =>
        {
            if (!hasRestarted)
                adapter.Restart(null);

            hasRestarted = true;
            return TimeSpan.Zero;
        };

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.SendRawCommandAsync("ATSH7E1"));

        Assert.AreEqual(ObdError.AdapterReset, exception.Error);
        Assert.AreEqual(1, adapter.Commands.Count(x => x == "ATSH7E1"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_adapters_that_always_echo()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.AlwaysEchoes = true;
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("OK", await client.SendRawCommandAsync("ATSH7E1"));
        Assert.AreEqual("12.6V", await client.SendRawCommandAsync("ATRV"));
        Assert.AreEqual(3000, client.Query(Pids.EngineSpeed).Value.RevolutionsPerMinute);
    }

    #endregion

    #region Methods - Closing

    // Closing the connection to the car would wake it up, and the battery could run low.
    [TestMethod]
    [DataRow("ATLP", false)]
    [DataRow("stsleep 5", false)]
    [DataRow("ATRV", true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Lets_the_adapter_sleep_after_closing(string command, bool isClosed)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("ATLP", "OK");
        adapter.Respond("STSLEEP5", "OK");
        ObdClient client = await Connect(adapter, true);

        await client.SendRawCommandAsync(command);
        await client.DisposeAsync();

        Assert.AreEqual(isClosed, adapter.Commands.Contains("ATPC"));
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3E B8 10");
        adapter.Respond("010C", "7E8 04 41 0C 2E E0");
        return adapter;
    }

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync)
    {
        ObdClientOptions options = new() { AllowUnrestrictedCommands = true };
        return isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);
    }

    private static async Task<string> Send(ObdClient client, string command, bool isAsync, TimeSpan? timeout = null)
        => isAsync ? await client.SendRawCommandAsync(command, timeout) : client.SendRawCommand(command, timeout);

    private static string GetCommands(SimulatedAdapter adapter, int skippedCount) => string.Join(' ', adapter.Commands.Skip(skippedCount));

    #endregion
}