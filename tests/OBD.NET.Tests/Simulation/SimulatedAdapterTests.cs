using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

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