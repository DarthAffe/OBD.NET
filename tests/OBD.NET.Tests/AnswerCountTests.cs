using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Tests.Simulation;
using OBD.NET.Units;

namespace OBD.NET.Tests;

/// <summary>
/// The adapter returns earlier if it knows how many lines to expect.
/// </summary>
[TestClass]
public class AnswerCountTests
{
    #region Constants

    private const int Timeout = 20_000;

    // A bit more than measured, so that it only fails if something is really wrong.
    private const int MaximumBytesPerQuery = 1_000;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Is_used_once_it_is_certain_and_checked_again_later(bool isAsync)
    {
        ManualTimeProvider time = new();
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter, new ObdClientOptions { TimeProvider = time });
        int count = adapter.Commands.Count;

        for (int i = 0; i < 8; i++)
        {
            if (i == 5)
                time.Elapsed += TimeSpan.FromSeconds(4);

            Assert.AreEqual(50, (isAsync ? await client.QueryAsync(Pids.VehicleSpeed) : client.Query(Pids.VehicleSpeed)).Value.KilometersPerHour);
            time.Elapsed += TimeSpan.FromSeconds(2);
        }

        // A single check is enough if nothing has changed.
        Assert.AreEqual("010D 010D 010D1 010D1 010D1 010D 010D1 010D1", string.Join(' ', adapter.Commands.Skip(count)));

        // Rare requests always wait for all ECUs.
        for (int i = 0; i < 3; i++)
        {
            time.Elapsed += TimeSpan.FromSeconds(10);
            client.Query(Pids.VehicleSpeed);
        }

        Assert.AreEqual("010D 010D 010D", string.Join(' ', adapter.Commands.TakeLast(3)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Contains_the_lines_of_all_ecus()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0100", "7E8 06 41 00 00 18 00 00");
        adapter.Respond("010C0D", "7E9 03 41 0D 33", "7E8 06 41 0C 1A F8 0D 32");
        adapter.Respond("0178", [.. Enumerable.Range(0, 16).Select(x => $"{0x7E0 + x:X3} 03 41 78 01")]);
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 3; i++)
            Assert.AreEqual(0x7E8U, client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed]).Get(Pids.VehicleSpeed).Ecu);

        Assert.AreEqual("010C0D2", adapter.Commands[^1]);

        // The adapter only takes a single digit.
        Pid<byte> pid = new(0x78, "Many ECUs", 1, d => d[0]);
        for (int i = 0; i < 4; i++)
            Assert.HasCount(16, client.QueryAll(pid));

        Assert.AreEqual("0178", adapter.Commands[^1]);
    }

    [TestMethod]
    [DataRow("7E9 03 41 0D 33", "7E8 03 41 0D 32")]
    [DataRow("7E9 04 41 0C 1A F8", "7E8 03 41 0D 32")]
    [DataRow("7E8 04 41 0C 1A F8", "7E8 03 41 0D 32")]
    [DataRow("7E8 03 7F 01 78", "7E8 03 41 0D 32")]
    [DataRow("7E8 03 41", "7E8 03 41 0D 32")]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_hide_other_ecus_or_late_answers(params string[] answer)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        client.Query(Pids.VehicleSpeed);
        client.Query(Pids.VehicleSpeed);
        int count = adapter.Commands.Count;

        // Only the first line belongs to the limited request.
        adapter.Respond("010D", answer);
        adapter.RespondOnce("010D", answer);
        Assert.AreEqual(new Reading<Speed>(Speed.FromKilometersPerHour(50), 0x7E8), client.Query(Pids.VehicleSpeed));
        Assert.AreEqual("010D1 ATI 010D", string.Join(' ', adapter.Commands.Skip(count)));

        // It has to be learned again.
        client.TryQuery(Pids.VehicleSpeed, out _);
        Assert.AreEqual("010D", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_ask_again_if_the_car_is_gone()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        client.Query(Pids.VehicleSpeed);
        client.Query(Pids.VehicleSpeed);

        adapter.Respond("010D", "NO DATA");
        int count = adapter.Commands.Count;
        Assert.IsFalse(client.TryQuery(Pids.VehicleSpeed, out _));
        Assert.IsFalse(client.TryQuery(Pids.VehicleSpeed, out _));
        Assert.AreEqual("010D1 010D", string.Join(' ', adapter.Commands.Skip(count)));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Is_not_used_if_the_adapter_does_not_know_it()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.CanLimitAnswers = false;
        using ObdClient client = ObdClient.Connect(adapter);

        for (int i = 0; i < 6; i++)
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);

        Assert.AreEqual(1, adapter.Commands.Count(x => x == "010D1"));
        Assert.AreEqual(6, adapter.Commands.Count(x => x == "010D"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Is_only_used_for_pids()
    {
        SimulatedAdapter adapter = CreateAdapter();
        adapter.Respond("0902", "7E8 04 49 02 01 02");
        using ObdClient client = ObdClient.Connect(adapter);

        ObdCommand<byte> command = new(0x09, [0x02], "Test", null, d => d[0]);
        for (int i = 0; i < 4; i++)
            client.Query(command);

        Assert.AreEqual(4, adapter.Commands.Count(x => x == "0902"));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Is_forgotten_after_a_restart()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using ObdClient client = ObdClient.Connect(adapter);
        for (int i = 0; i < 3; i++)
            client.Query(Pids.VehicleSpeed);

        adapter.Restart(null);
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        Assert.AreEqual("010D", adapter.Commands[^1]);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Queries_need_little_memory()
    {
        using ObdClient client = ObdClient.Connect(new RecordedConnection());
        for (int i = 0; i < 200; i++)
            client.Query(Pids.VehicleSpeed);

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
            client.Query(Pids.VehicleSpeed);

        long bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / 1_000;
        Assert.IsLessThan(MaximumBytesPerQuery, bytes);
    }

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 00 18 00 00");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    #endregion

    #region Classes

    private sealed class ManualTimeProvider : TimeProvider
    {
        public TimeSpan Elapsed { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
    }

    // Needs no memory itself, unlike the simulated adapter.
    private sealed class RecordedConnection : ObdConnection
    {
        public override string Name => "Recording";
        protected internal override Stream Open() => new RecordedStream();
    }

    private sealed class RecordedStream : Stream
    {
        private static readonly byte[] Ok = [.. "OK\r\r>"u8];
        private static readonly byte[] Protocol = [.. "A6\r\r>"u8];
        private static readonly byte[] Supported = [.. "7E806410000180000\r\r>"u8];
        private static readonly byte[] Speed = [.. "7E803410D32\r\r>"u8];

        private readonly SemaphoreSlim _available = new(0);
        private byte[] _answer = [];

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _available.Wait();
            _answer.CopyTo(buffer, offset);
            return _answer.Length;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ReadOnlySpan<byte> command = buffer.AsSpan(offset, count);
            _answer = command.StartsWith("0100"u8) ? Supported : command.StartsWith("01"u8) ? Speed : command.StartsWith("ATDPN"u8) ? Protocol : Ok;
            _available.Release();
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _answer = [];
            _available.Release();
            base.Dispose(disposing);
        }
    }

    #endregion
}