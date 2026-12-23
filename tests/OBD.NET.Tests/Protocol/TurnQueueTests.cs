using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class TurnQueueTests
{
    #region Constants

    private const int Timeout = 20_000;

    private static readonly TimeSpan Forever = System.Threading.Timeout.InfiniteTimeSpan;

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Keeps_the_order()
    {
        TurnQueue queue = new();
        Assert.IsTrue(queue.Enter(TimeSpan.Zero));

        List<int> order = [];
        List<Task> waiting = [];
        for (int i = 0; i < 6; i++)
        {
            int number = i;
            Task<bool> turn = i % 2 == 0 ? queue.EnterAsync(Forever).AsTask() : StartEnter(queue);
            waiting.Add(turn.ContinueWith(_ =>
            {
                order.Add(number);
                queue.Exit();
            }, TaskScheduler.Default));

            // Blocking callers need a moment to get in line.
            await Task.Delay(50);
        }

        // Whoever comes back has to wait for the others.
        queue.Exit();
        Assert.IsTrue(await queue.EnterAsync(Forever));
        Assert.AreEqual("0 1 2 3 4 5", string.Join(' ', order));

        await Task.WhenAll(waiting);
        queue.Exit();
        Assert.IsTrue(queue.Enter(TimeSpan.Zero));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_stop_waiting(bool isAsync)
    {
        TurnQueue queue = new();
        Assert.IsTrue(await Enter(queue, isAsync, Forever));
        Assert.IsFalse(await Enter(queue, isAsync, TimeSpan.Zero));
        Assert.IsFalse(await Enter(queue, isAsync, TimeSpan.FromMilliseconds(20)));

        using CancellationTokenSource source = new(50);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Enter(queue, isAsync, Forever, source.Token));

        // Nobody is left who could get the turn.
        queue.Exit();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Enter(queue, isAsync, Forever, source.Token));
        Assert.IsTrue(await Enter(queue, isAsync, TimeSpan.Zero));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Never_loses_or_duplicates_a_turn()
    {
        TurnQueue queue = new();
        int active = 0;
        int count = 0;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(seed => Task.Run(async () =>
        {
            Random random = new(seed);
            for (int i = 0; i < 500; i++)
            {
                using CancellationTokenSource source = new();
                if (random.Next(3) == 0)
                    source.CancelAfter(TimeSpan.FromMilliseconds(random.Next(3)));

                try
                {
                    if (!await queue.EnterAsync(random.Next(3) == 0 ? TimeSpan.FromMilliseconds(random.Next(3)) : Forever, source.Token))
                        continue;
                }
                catch (OperationCanceledException)
                {
                    continue;
                }

                Assert.AreEqual(1, Interlocked.Increment(ref active));
                count++;
                await Task.Yield();
                Interlocked.Decrement(ref active);
                queue.Exit();
            }
        })));

        Assert.IsGreaterThan(1000, count);
        Assert.IsTrue(queue.Enter(TimeSpan.Zero));
    }

    private static async Task<bool> Enter(TurnQueue queue, bool isAsync, TimeSpan timeout, CancellationToken cancellationToken = default)
        => isAsync ? await queue.EnterAsync(timeout, cancellationToken) : queue.Enter(timeout, cancellationToken);

    // Blocks its own thread instead of one of the thread pool.
    private static Task<bool> StartEnter(TurnQueue queue)
        => Task.Factory.StartNew(() => queue.Enter(Forever), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    #endregion
}