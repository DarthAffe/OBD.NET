using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Protocol;

/// <summary>
/// The adapter doesn't behave. After each problem, the next request has to get its own answer or a clear error.
/// </summary>
[TestClass]
public class AdapterSessionRecoveryTests
{
    #region Constants

    private const int Timeout = 20_000;

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Closing = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Interrupts_a_command_that_takes_too_long(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Task<string> request = Task.Run(() => Send(session, "0100", isAsync, TimeSpan.FromMilliseconds(500)));
        await WaitUntil(() => adapter.Commands.Contains("0100"));
        adapter.Send("SEARCHING...\r");

        ObdException exception = await AssertFails(ObdError.Timeout, () => request);
        Assert.AreEqual("SEARCHING...\r", exception.Response);
        Assert.Contains("0100", exception.Message);

        // Nothing is repeated, only the probe at the start is added.
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        Assert.AreEqual("ATI 0100 010D 010C", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_a_late_answer(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        ObdException exception = await AssertFails(ObdError.Timeout, () => Send(session, "0100", isAsync, Short));
        Assert.IsNull(exception.Response);

        // Arrives before the next request.
        adapter.Send("41 00 BE 3E B8 11\r\r>");
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));

        // Arrives while the next request tries to interrupt the adapter.
        await AssertFails(ObdError.Timeout, () => Send(session, "0100", isAsync, Short));
        int count = adapter.ReceivedCount;
        adapter.IsSilent = true;
        Task<string> next = Task.Run(() => Send(session, "010D", isAsync));
        await WaitUntil(() => adapter.ReceivedCount > count);
        adapter.IsSilent = false;
        adapter.Send("41 00 BE 3E B8 11\r\r>");

        Assert.AreEqual("41 0D 32\r\r", await next);
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        Assert.AreEqual("ATI 0100 010D 0100 010D 010C", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_an_answer_that_arrives_right_before_the_interrupt(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        TestLogger logger = new(LogLevel.Debug);
        logger.Logged = name =>
        {
            if (name != "Interrupting")
                return;

            adapter.Send("41 00 BE 3E B8 11\r\r>");
            Thread.Sleep(200);
        };
        await using AdapterSession session = new(adapter.Open(), logger);

        await AssertFails(ObdError.Timeout, () => Send(session, "0100", isAsync, Short));
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));

        // Waiting for a second prompt would end with another probe.
        Assert.AreEqual("ATI 0100 010D 010C", string.Join(' ', adapter.Commands));
        Assert.AreEqual("CommandTimedOut", logger.GetEvents(LogLevel.Warning));
        Assert.IsTrue(logger.Entries.Any(x => x.Event == "Interrupting"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_after_a_lost_command(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Lose("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        await AssertFails(ObdError.Timeout, () => Send(session, "0100", isAsync, Short));
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Continues_when_a_silent_adapter_comes_back(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));

        adapter.IsSilent = true;
        await AssertFails(ObdError.Timeout, () => Send(session, "010D", isAsync, Short));
        await AssertFails(ObdError.Timeout, () => Send(session, "010D", isAsync, Short));
        await AssertFails(ObdError.Timeout, () => Send(session, "010D", isAsync, Short));

        adapter.IsSilent = false;
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Ignores_the_startup_banner(bool isAsync)
    {
        // Was sent before the first request.
        SimulatedAdapter adapter = CreateAdapter();
        await using (AdapterSession session = new(adapter.Open(), NullLogger.Instance))
        {
            adapter.Send("\r\rELM327 v2.2\r\r>");
            Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
            Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        }

        // The adapter is still starting and doesn't notice the first request.
        adapter = CreateAdapter();
        adapter.IsSilent = true;
        await using (AdapterSession session = new(adapter.Open(), NullLogger.Instance))
        {
            Task<string> request = Task.Run(() => Send(session, "010D", isAsync));
            await WaitUntil(() => adapter.ReceivedCount > 0);
            adapter.IsSilent = false;
            adapter.Send("\r\rELM327 v2.2\r\r>");

            Assert.AreEqual("41 0D 32\r\r", await request);
            Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        }

        // The adapter sends the banner and then still answers what it received before.
        adapter = CreateAdapter();
        adapter.IsSilent = true;
        await using (AdapterSession session = new(adapter.Open(), NullLogger.Instance))
        {
            Task<string> request = Task.Run(() => Send(session, "010D", isAsync));
            await WaitUntil(() => adapter.ReceivedCount > 0);
            adapter.Send("\r\rELM327 v2.2\r\r>");
            await Task.Delay(Short);
            adapter.IsSilent = false;
            adapter.Send("ELM327 v2.2\r\r>");

            Assert.AreEqual("41 0D 32\r\r", await request);
            Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Interrupts_what_another_program_has_started(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("ATMA");
        Stream stream = adapter.Open();
        stream.Write("ATMA\r"u8);
        adapter.Send("7E8 03 41 0D 32\r");

        await using AdapterSession session = new(stream, NullLogger.Instance);
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("41 0C 1A F8\r\r", await Send(session, "010C", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_when_the_adapter_never_stops_sending(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        using CancellationTokenSource source = new();
        Thread sender = new(() =>
        {
            while (!source.IsCancellationRequested)
            {
                adapter.Send("7E8 03 41 0D 32\r");
                Thread.Sleep(20);
            }
        });
        sender.Start();

        try
        {
            await AssertFails(ObdError.Timeout, () => Send(session, "010D", isAsync));
        }
        finally
        {
            await source.CancelAsync();
            sender.Join();
        }

        Assert.DoesNotContain("010D", adapter.Commands);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        using CancellationTokenSource active = new();
        using CancellationTokenSource waiting = new();
        Task<string> first = Task.Run(() => Send(session, "0100", isAsync, cancellationToken: active.Token));
        await WaitUntil(() => adapter.Commands.Contains("0100"));
        Task<string> second = Task.Run(() => Send(session, "010B", isAsync, cancellationToken: waiting.Token));

        await waiting.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => second);
        Assert.IsFalse(first.IsCompleted);

        await active.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => first);

        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
        Assert.AreEqual("ATI 0100 010D", string.Join(' ', adapter.Commands));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled_while_the_adapter_does_not_respond(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.IsSilent = true;
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        using CancellationTokenSource source = new(Short);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Task.Run(() => Send(session, "010D", isAsync, cancellationToken: source.Token)));

        adapter.IsSilent = false;
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_when_writing_fails(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));

        IOException cause = new("Unplugged");
        adapter.WriteError = cause;
        Assert.AreSame(cause, (await AssertFails(ObdError.ConnectionLost, () => Send(session, "010C", isAsync))).InnerException);

        // The port is free, so that the app can connect again.
        Assert.IsFalse(adapter.IsOpen);
        await AssertFails(ObdError.ConnectionLost, () => Send(session, "010C", isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_when_writing_hangs(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));

        adapter.IsWriteBlocked = true;
        adapter.DisposeDelay = Closing;
        Assert.IsInstanceOfType<TimeoutException>((await AssertFails(ObdError.ConnectionLost, () => Send(session, "010C", isAsync))).InnerException);
        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_closed_before_a_waiting_request_fails(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Hold("0100");
        adapter.DisposeDelay = Closing;
        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        Task<string> request = Task.Run(() => Send(session, "0100", isAsync));
        await WaitUntil(() => adapter.Commands.Contains("0100"));
        adapter.Unplug();

        // The port is free, so that the app can connect again.
        await AssertFails(ObdError.ConnectionLost, () => request);
        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Disposing_waits_until_a_lost_connection_is_closed(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();

        // Longer than the other tests need, because the test itself has to be in time as well.
        adapter.DisposeDelay = TimeSpan.FromSeconds(1);
        Stream stream = adapter.Open();
        AdapterSession session = new(stream, NullLogger.Instance);

        // The session has noticed it and is closing the stream now.
        adapter.Unplug();
        await WaitUntil(() => !stream.CanRead);

        if (isAsync)
            await session.DisposeAsync();
        else
            session.Dispose();

        Assert.IsFalse(adapter.IsOpen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_disposed_while_writing_hangs(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        AdapterSession session = new(adapter.Open(), NullLogger.Instance);
        Assert.AreEqual("41 0D 32\r\r", await Send(session, "010D", isAsync));

        adapter.IsWriteBlocked = true;
        Task<string> request = Task.Run(() => Send(session, "010C", isAsync));
        await Task.Delay(Short);
        Assert.IsFalse(request.IsCompleted);

        if (isAsync)
            await session.DisposeAsync();
        else
            session.Dispose();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => request);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closes_without_an_error_when_the_stream_throws()
    {
        SimulatedAdapter adapter = new() { DisposeError = new IOException("Unplugged") };
        new AdapterSession(adapter.Open(), NullLogger.Instance).Dispose();
        await new AdapterSession(adapter.Open(), NullLogger.Instance).DisposeAsync();

        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);
        adapter.Disconnect();
        await AssertFails(ObdError.ConnectionLost, () => Send(session, "010D", true));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Does_not_mix_up_several_adapters()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(number => Task.Run(async () =>
        {
            SimulatedAdapter adapter = new() { MaximumReadLength = 2 };
            for (int i = 0; i < 100; i++)
                adapter.Respond($"01{i:X2}", $"{number} {i:X2}");

            await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);
            for (int i = 0; i < 100; i++)
                Assert.AreEqual($"{number} {i:X2}\r\r", await Send(session, $"01{i:X2}", number % 2 == 0));
        })));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Never_returns_the_answer_of_another_command(bool isAsync)
    {
        Random random = new(1);
        SimulatedAdapter adapter = new() { AnswerDelay = () => TimeSpan.FromMilliseconds(random.Next(0, 60)) };
        for (int i = 0; i < 100; i++)
            adapter.Respond($"01{i:X2}", $"41 {i:X2}");

        await using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        List<string> wrong = [];
        int answered = 0;
        int timedOut = 0;
        for (int i = 0; i < 100; i++)
            try
            {
                string answer = await Send(session, $"01{i:X2}", isAsync, TimeSpan.FromMilliseconds(30));
                if (answer != $"41 {i:X2}\r\r")
                    wrong.Add(answer);

                answered++;
            }
            catch (ObdException exception) when (exception.Error == ObdError.Timeout)
            {
                timedOut++;
            }

        Assert.IsEmpty(wrong);
        Assert.IsGreaterThan(5, answered);
        Assert.IsGreaterThan(5, timedOut);
    }

    [TestMethod]
    [DoNotParallelize]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Answers_synchronous_callers_without_the_thread_pool()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using AdapterSession session = new(adapter.Open(), NullLogger.Instance);

        ThreadPool.GetMinThreads(out int minimum, out int _);
        using ManualResetEventSlim release = new();
        Task[] blockers = [.. Enumerable.Range(0, ThreadPool.ThreadCount + minimum + 50).Select(_ => Task.Run(() => release.Wait()))];
        try
        {
            Assert.AreEqual("41 0D 32\r\r", Encoding.ASCII.GetString(session.Send("010D"u8, TimeSpan.FromSeconds(2)).Span));

            // The pool was blocked the whole time.
            Assert.IsGreaterThan(0, ThreadPool.PendingWorkItemCount);
        }
        finally
        {
            release.Set();
            Task.WaitAll(blockers);
        }
    }

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("010C", "41 0C 1A F8");
        adapter.Respond("010D", "41 0D 32");
        return adapter;
    }

    private static async Task<string> Send(AdapterSession session, string command, bool isAsync, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(command);
        ReadOnlyMemory<byte> answer = isAsync ? await session.SendAsync(bytes, timeout ?? Long, cancellationToken) : session.Send(bytes, timeout ?? Long, cancellationToken);
        return Encoding.ASCII.GetString(answer.Span);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        while (!condition())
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