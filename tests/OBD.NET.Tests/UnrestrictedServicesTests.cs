using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests;

[TestClass]
public class UnrestrictedServicesTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_all_services_with_permission(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using ObdClient client = await Connect(adapter, isAsync);

        foreach (byte service in new byte[] { 0x04, 0x08, 0x10, 0x14, 0x2E, 0x31, 0x3E })
        {
            adapter.Respond($"{service:X2}01", $"7E8 03 {service + 0x40:X2} 01 05");
            ObdCommand<string> command = new(service, [0x01], "Test", null, d => Convert.ToHexString(d.Bytes));

            Assert.AreEqual("0105", isAsync ? (await client.QueryAsync(command)).Value : client.Query(command).Value);
        }
    }

    // Some repeat all parameters, others only the first ones or nothing. The app gets everything to be able to check it.
    [TestMethod]
    [DataRow("7E8 03 6E F1 90", "F190")]
    [DataRow("7E8 01 6E", "")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_everything_after_the_service(string answer, string expected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("2EF19001", answer);
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual(expected, (await client.QueryAsync(new ObdCommand<string>(0x2E, [0xF1, 0x90, 0x01], "Test", null, d => Convert.ToHexString(d.Bytes)))).Value);
    }

    // The ECU doesn't repeat the second parameter.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_service_21_with_several_parameters()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("210101", "7E8 03 61 01 05");
        await using ObdClient client = await Connect(adapter, true);

        Assert.AreEqual("0105", (await client.QueryAsync(new ObdCommand<string>(0x21, [0x01, 0x01], "Test", null, d => Convert.ToHexString(d.Bytes)))).Value);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Reports_a_rejection()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("1003", "7E8 03 7F 10 22");
        await using ObdClient client = await Connect(adapter, true);

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.QueryAsync(CreateCommand(0x10, 0x03)));

        Assert.AreEqual(ObdError.Rejected, exception.Error);
    }

    #endregion

    #region Methods - Restart

    // Services that only read are repeated.
    [TestMethod]
    [DataRow((byte)0x2F, 1)]
    [DataRow((byte)0x22, 2)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Only_repeats_requests_that_read(byte service, int expectedCount)
    {
        string request = $"{service:X2}01";
        foreach (string answer in new[] { "LV RESET", SimulatedAdapter.Version })
        {
            SimulatedAdapter adapter = CreateAdapter();
            adapter.Respond(request, $"7E8 02 {service + 0x40:X2} 01");
            adapter.RespondOnce(request, answer);
            await using ObdClient client = await Connect(adapter, true);

            if (expectedCount == 1)
                Assert.AreEqual(ObdError.AdapterReset, (await Assert.ThrowsExactlyAsync<ObdException>(() => client.QueryAsync(CreateCommand(service, 0x01)))).Error);
            else
                await client.QueryAsync(CreateCommand(service, 0x01));

            Assert.AreEqual(expectedCount, adapter.Commands.Count(x => x == request));
        }
    }

    // After a restart the adapter would send it to all ECUs. The simulator only answers here if the right one was asked.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Selects_the_ecu_again_after_an_earlier_restart(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.RespondTo("7E1", "2F01", "7E9 02 6F 01");
        await using ObdClient client = await Connect(adapter, isAsync);
        ObdCommand<int> command = CreateCommand(0x2F, 0x01, new EcuAddress(0x7E1));
        await client.QueryAsync(command);

        adapter.Restart(null);
        int result = isAsync ? (await client.QueryAsync(command)).Value : client.Query(command).Value;

        Assert.AreEqual(1, result);
        Assert.AreEqual(2, adapter.Commands.Count(x => x == "2F01"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_the_settings_of_raw_commands()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("2F01", "7E8 02 6F 01");
        await using ObdClient client = await Connect(adapter, true);

        await client.SendRawCommandAsync("ATSH7E1");
        int count = adapter.Commands.Count;

        Assert.AreEqual(1, (await client.QueryAsync(CreateCommand(0x2F, 0x01))).Value);
        Assert.AreEqual("ATD", adapter.Commands[count]);
    }

    #endregion

    #region Methods - Helpers

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3E B8 10");
        return adapter;
    }

    private static ObdCommand<int> CreateCommand(byte service, byte parameter, EcuAddress? target = null) => new(service, [parameter], "Test", null, d => d.Length, target);

    private static async Task<ObdClient> Connect(SimulatedAdapter adapter, bool isAsync)
    {
        ObdClientOptions options = new() { AllowUnrestrictedCommands = true };
        return isAsync ? await ObdClient.ConnectAsync(adapter, options) : ObdClient.Connect(adapter, options);
    }

    #endregion
}