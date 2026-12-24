using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class LineQueueTests
{
    #region Constants

    private const int Timeout = 20_000;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Returns_the_lines_in_order(bool isAsync)
    {
        LineQueue lines = new();
        Add(lines, "\r\nA\r\n\r\nBC\rD");

        Assert.AreEqual("A", await Read(lines, isAsync));
        Assert.AreEqual("BC", await Read(lines, isAsync));

        // The last one doesn't need an end.
        lines.Complete();
        Assert.AreEqual("D", await Read(lines, isAsync));
        Assert.IsNull(await Read(lines, isAsync));
        Assert.IsNull(await Read(lines, isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Waits_for_lines(bool isAsync)
    {
        LineQueue lines = new();
        for (int i = 0; i < 3; i++)
        {
            Task<string?> read = Task.Factory.StartNew(() => Read(lines, isAsync), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
            await Task.Delay(20);
            Add(lines, "A");
            Assert.IsFalse(read.IsCompleted);

            if (i < 2)
                Add(lines, "\r");
            else
                lines.Fail(new IOException());

            Assert.AreEqual("A", await read);
        }

        await Assert.ThrowsExactlyAsync<IOException>(() => Read(lines, isAsync));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled(bool isAsync)
    {
        LineQueue lines = new();
        using CancellationTokenSource source = new(50);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Read(lines, isAsync, source.Token));

        // Also if there is something to read.
        Add(lines, "A\r");
        await Assert.ThrowsAsync<OperationCanceledException>(() => Read(lines, isAsync, source.Token));
        Assert.AreEqual("A", await Read(lines, isAsync));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Drops_lines_if_the_reader_is_too_slow()
    {
        LineQueue lines = new();
        for (int i = 0; i < LineQueue.MaximumCount + 5; i++)
            Add(lines, $"{i}\r");

        // There is space again, but the lines before are gone.
        Assert.AreEqual("0", await Read(lines, false));
        Assert.AreEqual("1", await Read(lines, false));
        Add(lines, "A\rB\r");

        for (int i = 2; i < LineQueue.MaximumCount; i++)
            Assert.AreEqual(i.ToString(CultureInfo.InvariantCulture), await Read(lines, false));

        Assert.AreEqual("A after a gap", await Read(lines, false));
        Assert.AreEqual("B", await Read(lines, false));
    }

    private static void Add(LineQueue lines, string text)
    {
        foreach (byte value in Encoding.ASCII.GetBytes(text))
            lines.Add(value);
    }

    private static async Task<string?> Read(LineQueue lines, bool isAsync, CancellationToken cancellationToken = default)
    {
        ValueTask<LineQueue.Line?> read = lines.ReadAsync(isAsync, cancellationToken);
        if (!isAsync)
            Assert.IsTrue(read.IsCompleted);

        return await read is { } line ? $"{Encoding.ASCII.GetString(line.Text)}{(line.FollowsGap ? " after a gap" : "")}" : null;
    }

    #endregion
}