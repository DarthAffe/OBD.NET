using System;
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
    public void Needs_an_id_that_is_defined_for_answers(uint id) => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SimulatedEcu(id));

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