using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class AdapterSessionTests
{
    #region Constants

    private const int Timeout = 10_000;

    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_the_answer_without_echo_and_prompt(bool isAsync)
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("010D", "7E8 03 41 0D 32", "7E9 03 41 0D 32");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Assert.AreEqual("\r\rELM327 v2.2\r\r", await Send(session, "ATZ", isAsync));
        Assert.AreEqual("OK\r\r", await Send(session, "ATE0", isAsync));
        Assert.AreEqual("7E8 03 41 0D 32\r7E9 03 41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("ATI ATZ ATE0 010D", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Collects_answers_that_arrive_in_pieces(bool isAsync)
    {
        SimulatedAdapter adapter = new() { MaximumReadLength = 1 };
        adapter.Respond("0902", [.. Enumerable.Repeat("7E8 10 14 49 02 01 31 32 33", 500)]);
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Assert.AreEqual(string.Concat(Enumerable.Repeat("7E8 10 14 49 02 01 31 32 33\r", 500)) + "\r", await Send(session, "0902", isAsync));
        Assert.AreEqual("OK\r\r", await Send(session, "ATE0", isAsync));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Sends_the_next_command_only_after_the_prompt()
    {
        SimulatedAdapter adapter = new();
        adapter.Hold("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Task<string> first = Send(session, "0100", true);
        Task<string> second = Send(session, "ATI", true);

        await WaitForCommand(adapter, "0100");
        adapter.Send("7E8 06 41 00 BE\r");
        Assert.AreEqual("ATI 0100", string.Join(' ', adapter.Commands));
        Assert.IsFalse(first.IsCompleted);

        adapter.Send("\r>");
        Assert.AreEqual("7E8 06 41 00 BE\r\r", await first);
        Assert.AreEqual("ELM327 v2.2\r\r", await second);
        Assert.AreEqual("ATI 0100 ATI", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Gives_every_caller_its_own_answer()
    {
        SimulatedAdapter adapter = new() { MaximumReadLength = 3 };
        for (int i = 0; i < 256; i++)
            adapter.Respond($"01{i:X2}", $"41 {i:X2}");

        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        List<Task> callers = [];
        for (int i = 0; i < 8; i++)
        {
            int caller = i;
            callers.Add(Task.Run(async () =>
            {
                for (int j = caller; j < 256; j += 8)
                    Assert.AreEqual($"41 {j:X2}\r\r", await Send(session, $"01{j:X2}", caller % 2 == 0));
            }));
        }

        await Task.WhenAll(callers);
        Assert.HasCount(257, adapter.Commands);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(20, 0)]
    [DataRow(0, 20)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_need_the_thread_of_the_caller(int writeDelay, int flushDelay)
    {
        SimulatedAdapter adapter = new() { MaximumReadLength = 1, WriteDelay = TimeSpan.FromMilliseconds(writeDelay), FlushDelay = TimeSpan.FromMilliseconds(flushDelay) };
        BlockedSynchronizationContext context = new();

        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

            // The second request also has to wait for its turn.
            adapter.Hold("0100");
            Task<ReadOnlyMemory<byte>> first = session.SendAsync("0100"u8, AnswerTimeout);
            Task<ReadOnlyMemory<byte>> second = session.SendAsync("ATI"u8, AnswerTimeout);
            SpinWait.SpinUntil(() => adapter.Commands.Contains("0100"));
            Thread.Sleep(50);
            adapter.Send("41 00\r\r>");

            Assert.AreEqual("41 00\r\r", Encoding.ASCII.GetString(first.GetAwaiter().GetResult().Span));
            Assert.AreEqual("ELM327 v2.2\r\r", Encoding.ASCII.GetString(second.GetAwaiter().GetResult().Span));

            // Interrupts the command that is still active.
            Assert.ThrowsExactly<ObdException>(() => session.SendAsync("0100"u8, TimeSpan.FromMilliseconds(20)).GetAwaiter().GetResult());
            Assert.AreEqual("ELM327 v2.2\r\r", Encoding.ASCII.GetString(session.SendAsync("ATI"u8, AnswerTimeout).GetAwaiter().GetResult().Span));
            Assert.AreEqual("ELM327 v2.2\r\r", Encoding.ASCII.GetString(session.Send("ATI"u8, AnswerTimeout).Span));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.AreEqual(0, context.PostCount);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_zeros_in_the_answer()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("010D", "\041 0D\0 32");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", true));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_when_the_connection_is_lost(bool isAsync)
    {
        SimulatedAdapter adapter = new();
        adapter.Hold("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Task<string> request = Task.Run(() => Send(session, "0100", isAsync));
        await WaitForCommand(adapter, "0100");
        IOException cause = new("Unplugged");
        adapter.Disconnect(cause);

        Assert.AreSame(cause, (await AssertFails(ObdError.ConnectionLost, () => request)).InnerException);
        await AssertFails(ObdError.ConnectionLost, () => Send(session, "ATI", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_when_disposed(bool isAsync)
    {
        SimulatedAdapter adapter = new();
        adapter.Hold("0100");
        AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Task<string> active = Task.Run(() => Send(session, "0100", isAsync));
        await WaitForCommand(adapter, "0100");
        Task<string> waiting = Send(session, "ATI", true);

        if (isAsync)
            await session.DisposeAsync();
        else
            session.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => active);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => Send(session, "ATI", isAsync));
        Assert.IsFalse(adapter.IsOpen);
        Assert.AreEqual("ATI 0100", string.Join(' ', adapter.Commands));

        session.Dispose();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("010D\r")]
    [DataRow("010D\r04")]
    [DataRow("010D\n")]
    [DataRow("010D\0")]
    [DataRow("010Dä")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Rejects_commands_with_control_characters(string command)
    {
        SimulatedAdapter adapter = new();
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Send(session, command, false));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Send(session, command, true));
        Assert.IsEmpty(adapter.Commands);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Listens_until_the_next_command(bool isAsync)
    {
        SimulatedAdapter adapter = new();
        adapter.Monitor("7E8 01");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        // As always, the first command is only sent if the adapter is idle.
        LineQueue lines = isAsync ? await session.ListenAsync("ATMA"u8.ToArray()) : session.Listen("ATMA"u8);
        Assert.AreEqual("ATI ATMA", string.Join(' ', adapter.Commands));
        for (int i = 0; i < 2; i++)
            Assert.IsNotNull(await lines.ReadAsync(true, CancellationToken.None));

        Assert.AreEqual("OK\r\r", await Send(session, "ATE0", isAsync));
        Assert.IsNull(await lines.ReadAsync(true, CancellationToken.None));

        // Also if the adapter doesn't react.
        lines = isAsync ? await session.ListenAsync("ATMA"u8.ToArray()) : session.Listen("ATMA"u8);
        adapter.IsSilent = true;
        Task<string> answer = Task.Factory.StartNew(() => Send(session, "ATE0", isAsync), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        Assert.IsNull(await lines.ReadAsync(true, CancellationToken.None));
        Assert.IsFalse(answer.IsCompleted);

        adapter.IsSilent = false;
        Assert.AreEqual("OK\r\r", await answer);
    }

    private static async Task<string> Send(AdapterSession session, string command, bool isAsync)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(command);
        ReadOnlyMemory<byte> answer = isAsync ? await session.SendAsync(bytes, AnswerTimeout) : session.Send(bytes, AnswerTimeout);
        return Encoding.ASCII.GetString(answer.Span);
    }

    private static async Task WaitForCommand(SimulatedAdapter adapter, string command)
    {
        while (!adapter.Commands.Contains(command))
            await Task.Delay(1);
    }

    private static async Task<ObdException> AssertFails(ObdError error, Func<Task> action)
    {
        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(action);
        Assert.AreEqual(error, exception.Error);
        return exception;
    }

    #endregion
}