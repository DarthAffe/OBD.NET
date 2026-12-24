using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;

namespace OBD.NET.Tests.Simulation;

[TestClass]
public class SimulatedAdapterTests
{
    #region Constants

    private const int Timeout = 10_000;

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Answers_like_an_elm327()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("01 0D", "7E8 03 41 0D 32");
        using Stream stream = adapter.Open();

        Assert.AreEqual("ATZ\r\r\rELM327 v2.2\r\r>", Request(stream, "ATZ\r"));
        Assert.AreEqual("at e0\rOK\r\r>", Request(stream, "at e0\r"));
        Assert.AreEqual("7E8 03 41 0D 32\r\r>", Request(stream, "010D\r"));
        Assert.AreEqual("7E8 03 41 0D 32\r\r>", Request(stream, "\r"));
        Assert.AreEqual("NO DATA\r\r>", Request(stream, "010C\r"));
        Assert.AreEqual("?\r\r>", Request(stream, "ATXY\r"));
        Assert.AreEqual("?\r\r>", Request(stream, "hello\r"));
        Assert.AreEqual("OK\r\n\r\n>", Request(stream, "ATL1\r"));
        Assert.AreEqual("OK\r\n\r\n>", Request(stream, "ATSP6\r"));

        Assert.AreEqual("ATZ ATE0 010D 010D 010C ATXY HELLO ATL1 ATSP6", string.Join(' ', adapter.Commands));
    }

    // The examples of the documentation, which only use what is public.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Works_like_a_car()
    {
        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0C] = [0x1A, 0xF8], [0x0D] = [50] } });
        adapter.Respond("03", "7E8 04 43 01 03 01");
        adapter.RespondTo(new EcuAddress(0x7E1), "22 1940", "7E9 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(ObdProtocol.Can11Bit500K, client.Protocol);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(1726, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]).Get(Pids.EngineSpeed).Value.RevolutionsPerMinute);
        Assert.AreEqual("P0301", string.Join(' ', client.ReadTroubleCodes().Select(x => x.Value)));
        Assert.AreEqual(0x5A, client.Query(new ObdCommand<byte>(0x22, [0x19, 0x40], "Own", 1, d => d[0], new EcuAddress(0x7E1))).Value);
        Assert.AreEqual("0C 0D", string.Join(' ', client.GetSupportedPids().Select(x => $"{x.Id:X2}")));

        adapter.Disconnect();
        Assert.AreEqual(ObdError.ConnectionLost, Assert.ThrowsExactly<ObdException>(() => client.Query(Pids.VehicleSpeed)).Error);
    }

    [TestMethod]
    [DataRow(ObdProtocol.Can11Bit250K, 0x7E9U, 0x7E1U)]
    [DataRow(ObdProtocol.Can29Bit500K, 0x18DAF118U, 0x18DA18F1U)]
    [DataRow(ObdProtocol.Can29Bit250K, 0x18DAF118U, 0x18DA18F1U)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Has_the_chosen_protocol(ObdProtocol protocol, uint id, uint request)
    {
        SimulatedAdapter adapter = new() { Protocol = protocol };
        SimulatedEcu ecu = new(id) { Values = { [0x0D] = [50] } };
        adapter.Ecus.Add(ecu);
        adapter.RespondTo(new EcuAddress(request), "221940", $"{id:X} 04 62 19 40 5A");
        using ObdClient client = ObdClient.Connect(adapter);

        Assert.AreEqual(protocol, adapter.Protocol);
        Assert.AreEqual(protocol, client.Protocol);
        Assert.AreEqual(ecu.Id, client.QueryMany([Pids.VehicleSpeed], new EcuAddress(request)).Get(Pids.VehicleSpeed).Ecu);
        Assert.AreEqual(0x5A, client.Query(new ObdCommand<byte>(0x22, [0x19, 0x40], "Own", 1, d => d[0], new EcuAddress(request))).Value);

        // Without an ECU this goes to all of them, which is a different request.
        Assert.IsFalse(client.TryQuery(new ObdCommand<byte>(0x22, [0x19, 0x40], "Own", 1, d => d[0]), out _));
    }

    [TestMethod]
    [DataRow(ObdProtocol.Automatic)]
    [DataRow((ObdProtocol)10)]
    public void Needs_a_protocol_a_car_can_use(ObdProtocol protocol) => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedAdapter { Protocol = protocol });

    [TestMethod]
    [DataRow(0x7E0U)]
    [DataRow(0x7E7U)]
    [DataRow(0x7F0U)]
    [DataRow(0x18DA10F1U)]
    [DataRow(0x18DAF200U)]
    [DataRow(0x18DAF1F1U)]
    public void Needs_an_id_that_is_defined_for_answers(uint id) => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedEcu(id));

    [TestMethod]
    [DataRow(ObdProtocol.Can11Bit500K, 0x7E1U, 0x7E9U)]
    [DataRow(ObdProtocol.Can11Bit500K, 0x710U, 0x77AU)]
    [DataRow(ObdProtocol.Can29Bit500K, 0x18DA18F1U, 0x18DAF118U)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Has_data_of_the_manufacturer(ObdProtocol protocol, uint requestId, uint responseId)
    {
        EcuAddress address = new(requestId, responseId);
        SimulatedAdapter adapter = new() { Protocol = protocol };
        SimulatedEcu ecu = new(address) { ManufacturerValues = { [0x1940] = [0x5A], [0xF189] = [.. "ABCDEFGH"u8] } };
        adapter.Ecus.Add(new SimulatedEcu(protocol == ObdProtocol.Can29Bit500K ? 0x18DAF110U : 0x7E8U) { Values = { [0x0D] = [50] } });
        adapter.Ecus.Add(ecu);
        using ObdClient client = ObdClient.Connect(adapter);

        ObdCommand<byte> command = new(0x22, [0x19, 0x40], "Own", 1, d => d[0], address);
        Assert.AreEqual(responseId, ecu.Id);
        Assert.AreEqual(new Reading<byte>(0x5A, responseId), client.Query(command));

        ecu.ManufacturerValues[0x1940] = [0x5B];
        Assert.AreEqual(0x5B, client.Query(command).Value);
        Assert.AreEqual("ABCDEFGH", client.Query(new ObdCommand<string>(0x22, [0xF1, 0x89], "Text", null, d => Encoding.ASCII.GetString(d.Bytes), address)).Value);
        Assert.AreEqual(ObdError.Rejected, Assert.ThrowsExactly<ObdException>(() => client.Query(new ObdCommand<byte>(0x22, [0x19, 0x41], "Unknown", 1, d => d[0], address))).Error);

        ecu.IsSilent = true;
        Assert.AreEqual(ObdError.NoData, Assert.ThrowsExactly<ObdException>(() => client.Query(command)).Error);
    }

    [TestMethod]
    [DataRow("7DF", "221940", "7E9046219405A555555")]
    [DataRow("7DF", "221941", "NO DATA")]
    [DataRow("7E1", "221940", "7E9046219405A555555")]
    [DataRow("7E1", "221941", "7E9037F223155555555")]
    [DataRow("7E1", "2219401941", "7E9037F221355555555")]
    [DataRow("7E1", "22", "7E9037F221355555555")]
    [DataRow("7E1", "211940", "NO DATA")]
    [DataRow("7E2", "221940", "NO DATA")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Only_rejects_unknown_data_if_a_single_ecu_is_asked(string header, string request, string expected)
    {
        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(new SimulatedEcu(0x7E9) { ManufacturerValues = { [0x1940] = [0x5A] } });
        using Stream stream = adapter.Open();

        Request(stream, "ATE0\r");
        Request(stream, $"ATSH{header}\r");
        Assert.AreEqual($"{expected}\r\r>", Request(stream, $"{request}\r"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Own_addresses_need_their_own_settings()
    {
        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(new SimulatedEcu(new EcuAddress(0x710, 0x77A)) { Values = { [0x0D] = [50] } });
        using Stream stream = adapter.Open();

        Request(stream, "ATE0\r");
        Request(stream, "ATSH710\r");
        Assert.AreEqual("NO DATA\r\r>", Request(stream, "010D\r"));

        Request(stream, "ATCRA77A\r");
        Assert.AreEqual("77A03410D3255555555\r\r>", Request(stream, "010D\r"));

        Request(stream, "ATSH7DF\r");
        Assert.AreEqual("NO DATA\r\r>", Request(stream, "010D\r"));
    }

    [TestMethod]
    public void Needs_an_address_for_can()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SimulatedEcu(new EcuAddress(0x6C10F1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SimulatedEcu(null!));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Values_can_change_while_connected()
    {
        SimulatedAdapter adapter = new();
        SimulatedEcu ecu = new(0x7E8) { Values = { [0x0D] = [0] }, ManufacturerValues = { [0x1940] = [0] } };
        adapter.Ecus.Add(ecu);
        using ObdClient client = ObdClient.Connect(adapter);

        for (byte i = 1; i <= 3; i++)
        {
            ecu.Values[0x0D] = [i];
            Assert.AreEqual(i, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        }

        // The list of the supported PIDs has to look at all of them.
        using CancellationTokenSource cancellation = new();
        Task changes = Task.Run(() =>
        {
            for (int i = 0; !cancellation.IsCancellationRequested; i++)
            {
                byte pid = (byte)(0x21 + (i % 0x1F));
                if (!ecu.Values.Remove(pid))
                    ecu.Values[pid] = [1];

                ecu.ManufacturerValues[(ushort)i] = [1];
                ecu.ManufacturerValues.Remove((ushort)(i - 100));
            }
        }, CancellationToken.None);

        ObdCommand<byte> list = new(0x01, [0x00], "List", 4, d => d[1]);
        for (int i = 0; i < 2000; i++)
            Assert.AreEqual(0x08, client.Query(list).Value); // 0D

        await cancellation.CancelAsync();
        await changes;
    }

    // Everything that isn't delayed is already there after sending the command.
    [TestMethod]
    [DataRow("command", "ATRV", true)]
    [DataRow("command", "010D2", true)]
    [DataRow("waiting", "ATRV", false)]
    [DataRow("waiting", "ATXY", false)]
    [DataRow("waiting", "010D", true)]
    [DataRow("waiting", "010D3", true)]
    [DataRow("waiting", "010D2", false)]
    [DataRow("waiting", "010D1", false)]
    [DataRow("waiting", "010C1", true)]
    [DataRow("waiting", "03", true)]
    [DataRow("waiting", "031", false)]
    [DataRow("ecu", "ATRV", false)]
    [DataRow("ecu", "010D", true)]
    [DataRow("ecu", "010D2", true)]
    [DataRow("ecu", "010D1", false)]
    [DataRow("ecu", "010C", false)]
    [DataRow("ecu", "01051", false)]
    [DataRow("ecu", "03", false)]
    [DataRow("ignition", "ATRV", false)]
    [DataRow("ignition", "01051", true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Delays_only_what_needs_time(string kind, string command, bool isDelayed)
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(300);
        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0D] = [50] }, AnswerDelay = kind == "ecu" ? delay : TimeSpan.Zero });
        adapter.Ecus.Add(new SimulatedEcu(0x7E9) { Values = { [0x0D] = [51], [0x05] = [90] } });
        adapter.Respond("03", "7E8 02 43 00");
        using Stream stream = adapter.Open();
        Request(stream, "ATE0\r");

        adapter.CommandDelay = kind == "command" ? delay : TimeSpan.Zero;
        adapter.WaitingTime = kind is "waiting" or "ignition" ? delay : TimeSpan.Zero;
        adapter.IsIgnitionOn = kind != "ignition";
        long start = Stopwatch.GetTimestamp();
        string answer = Request(stream, $"{command}\r");

        Assert.AreEqual(isDelayed, Stopwatch.GetElapsedTime(start) > delay * 0.9);
        if (command.StartsWith("010D", StringComparison.Ordinal))
            Assert.StartsWith(kind == "ecu" ? "7E9" : "7E8", answer);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Adds_all_delays()
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(100);
        SimulatedAdapter adapter = new() { CommandDelay = delay, WaitingTime = delay };
        adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0D] = [50] }, AnswerDelay = delay });
        using Stream stream = adapter.Open();

        long start = Stopwatch.GetTimestamp();
        Request(stream, "010D\r");
        Assert.IsGreaterThan(delay * 2.9, Stopwatch.GetElapsedTime(start));
    }

    [TestMethod]
    public void Delays_are_never_negative()
    {
        TimeSpan delay = TimeSpan.FromMilliseconds(-1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedAdapter { CommandDelay = delay });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedAdapter { WaitingTime = delay });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedEcu(0x7E8) { AnswerDelay = delay });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_reach_the_car_without_ignition(bool isAsync)
    {
        EcuAddress engine = new(0x7E0);
        ObdCommand<byte> command = new(0x22, [0x19, 0x40], "Own", 1, d => d[0], engine);
        SimulatedAdapter adapter = new() { IsIgnitionOn = false };
        adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0D] = [50] }, ManufacturerValues = { [0x1940] = [0x5A] } });
        adapter.Respond("03", "7E8 04 43 01 03 01");

        await AssertIsOff(async () => _ = isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter));
        adapter.IsIgnitionOn = true;
        using ObdClient client = isAsync ? await ObdClient.ConnectAsync(adapter) : ObdClient.Connect(adapter);

        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(isAsync ? await client.ReadIgnitionStateAsync() : client.ReadIgnitionState());
            Assert.AreEqual(50, (isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed)).Value.KilometersPerHour);
            Assert.AreEqual(0x5A, (isAsync ? await client.QueryAsync(command) : client.Query(command)).Value);
            Assert.HasCount(1, isAsync ? await client.ReadTroubleCodesAsync() : client.ReadTroubleCodes());

            adapter.IsIgnitionOn = false;
            Assert.IsFalse(adapter.IsIgnitionOn);
            await AssertIsOff(async () => _ = isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed));
            await AssertIsOff(async () => _ = isAsync ? await client.QueryManyAsync([Pids.VehicleSpeed], engine) : client.QueryMany([Pids.VehicleSpeed], engine));
            await AssertIsOff(async () => _ = isAsync ? await client.QueryAsync(command) : client.Query(command));
            await AssertIsOff(async () => _ = isAsync ? await client.ReadTroubleCodesAsync() : client.ReadTroubleCodes());

            // The adapter itself still works.
            Assert.IsFalse(isAsync ? await client.ReadIgnitionStateAsync() : client.ReadIgnitionState());
            Assert.AreEqual(12.6, (isAsync ? await client.ReadBatteryVoltageAsync() : client.ReadBatteryVoltage()).Volts, 1e-9);
            adapter.IsIgnitionOn = true;
        }

        static async Task AssertIsOff(Func<Task> action) => Assert.AreEqual(ObdError.UnableToConnect, (await Assert.ThrowsExactlyAsync<ObdException>(action)).Error);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Only_requests_need_the_ignition()
    {
        SimulatedAdapter adapter = new() { IsIgnitionOn = false };
        adapter.Respond("0902", "7E8 02 49 02");
        adapter.RespondOnce("010D", "7E8 03 41 0D 32");
        adapter.Monitor("123 01");
        using Stream stream = adapter.Open();
        Request(stream, "ATE0\r");

        Assert.AreEqual("UNABLE TO CONNECT\r\r>", Request(stream, "0902\r"));
        Assert.AreEqual("UNABLE TO CONNECT\r\r>", Request(stream, "010D1\r"));
        Assert.AreEqual("OFF\r\r>", Request(stream, "ATIGN\r"));
        Assert.AreEqual("?\r\r>", Request(stream, "hello\r"));
        Assert.AreEqual("OK\r\r>", Request(stream, "ATCF123\r"));
        Assert.AreEqual("OK\r\r>", Request(stream, "ATCM7FF\r"));

        // Nothing happens on the bus until the ignition is on.
        stream.Write("ATMA\r"u8);
        Assert.AreEqual("STOPPED\r\r>", Request(stream, "\r"));

        adapter.IsIgnitionOn = true;
        stream.Write("ATMA\r"u8);
        Assert.StartsWith("123 01", Request(stream, "\r"));
        Request(stream, "ATD\r");
        Request(stream, "ATE0\r");
        Assert.AreEqual("7E8 03 41 0D 32\r\r>", Request(stream, "010D\r"));
        Assert.AreEqual("7E8 02 49 02\r\r>", Request(stream, "0902\r"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Loses_its_settings_when_it_restarts()
    {
        SimulatedAdapter adapter = new();
        adapter.Ecus.Add(new SimulatedEcu(0x7E9) { Values = { [0x0D] = [50] } });
        adapter.Restart(); // nobody is connected
        using Stream stream = adapter.Open();

        Request(stream, "ATE0\r");
        Request(stream, "ATSH7E0\r");
        Assert.AreEqual("NO DATA\r\r>", Request(stream, "010D\r"));

        adapter.Restart();
        Assert.AreEqual($"\r\r{SimulatedAdapter.Version}\r\r>", Request(stream, ""));
        Assert.StartsWith("010D\r7E9", Request(stream, "010D\r"));
        Assert.AreEqual("ATE0 ATSH7E0 010D 010D", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task The_client_continues_after_a_restart(bool isRequestRunning)
    {
        SimulatedAdapter adapter = new();
        SimulatedEcu ecu = new(0x7E8) { Values = { [0x0D] = [50] }, ManufacturerValues = { [0x1940] = [0x5A] } };
        adapter.Ecus.Add(ecu);
        ObdCommand<byte> command = new(0x22, [0x19, 0x40], "Own", 1, d => d[0], new EcuAddress(0x7E0));
        using ObdClient client = ObdClient.Connect(adapter);
        Assert.AreEqual(0x5A, client.Query(command).Value);
        int count = adapter.Commands.Count;

        // The answer to the running request would take much longer than the test.
        ecu.AnswerDelay = isRequestRunning ? TimeSpan.FromMinutes(1) : TimeSpan.Zero;
        Task<Reading<byte>>? request = isRequestRunning ? client.QueryAsync(command) : null;
        while (isRequestRunning && (adapter.Commands.Count == count))
            await Task.Delay(1);

        ecu.AnswerDelay = TimeSpan.Zero;
        adapter.Restart();
        Assert.AreEqual(0x5A, (request == null ? client.Query(command) : await request).Value);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual(1, adapter.Commands.Skip(count).Count(x => x == "ATD"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Accepts_commands_and_sends_answers_in_pieces()
    {
        SimulatedAdapter adapter = new() { MaximumReadLength = 1 };
        using Stream stream = adapter.Open();

        stream.Write("AT"u8);
        stream.Write("E0"u8);
        Assert.IsEmpty(adapter.Commands);

        Assert.AreEqual("ATE0\rOK\r\r>", Request(stream, "\r"));
        adapter.Send("ABC");
        Assert.AreEqual(1, stream.Read(new byte[10]));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_a_waiting_read_when_disconnected()
    {
        SimulatedAdapter adapter = new();

        await using Stream closed = adapter.Open();
        ValueTask<int> read = closed.ReadAsync(new byte[10], CancellationToken.None);
        Assert.IsFalse(read.IsCompleted);
        adapter.Disconnect();
        Assert.AreEqual(0, await read);
        Assert.ThrowsExactly<IOException>(() => closed.Write("ATZ\r"u8));

        await using Stream failed = adapter.Open();
        Task<int> failingRead = failed.ReadAsync(new byte[10], CancellationToken.None).AsTask();
        adapter.Disconnect(new IOException("Unplugged"));
        await Assert.ThrowsExactlyAsync<IOException>(() => failingRead);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ends_a_waiting_read_only_when_disposed_but_not_when_cancelled()
    {
        SimulatedAdapter adapter = new();
        using CancellationTokenSource cancellation = new();
        Stream stream = adapter.Open();

        Task<int> read = stream.ReadAsync(new byte[10], cancellation.Token).AsTask();
        await cancellation.CancelAsync();
        Assert.IsFalse(read.IsCompleted);

        await stream.DisposeAsync();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => read);
    }

    [TestMethod]
    public void Allows_one_connection_at_a_time()
    {
        SimulatedAdapter adapter = new();

        Stream stream = adapter.Open();
        Assert.IsTrue(adapter.IsOpen);
        Assert.ThrowsExactly<IOException>(() => adapter.Open());

        stream.Dispose();
        Assert.IsFalse(adapter.IsOpen);
        adapter.Open().Dispose();
    }

    private static string Request(Stream stream, string command)
    {
        stream.Write(Encoding.ASCII.GetBytes(command));

        StringBuilder answer = new();
        byte[] buffer = new byte[64];
        while ((answer.Length == 0) || (answer[^1] != '>'))
        {
            int count = stream.Read(buffer);
            Assert.AreNotEqual(0, count);
            answer.Append(Encoding.ASCII.GetString(buffer, 0, count));
        }

        return answer.ToString();
    }

    #endregion
}