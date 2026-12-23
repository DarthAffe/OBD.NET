using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class MonitorScheduleTests
{
    #region Methods

    [TestMethod]
    public void Keeps_the_interval_from_start_to_start()
    {
        ManualTimeProvider time = new() { Elapsed = TimeSpan.FromSeconds(100) };
        MonitorSchedule schedule = new(TimeSpan.FromMilliseconds(500), time);

        AssertDelay(300, schedule, time, 200, true);

        // Waiting took a bit too long, which doesn't move the following rounds.
        AssertDelay(240, schedule, time, 300 + 10 + 250, true);

        // Too slow, so the missed rounds are left out.
        AssertDelay(0, schedule, time, 240 + 1700, true);
        AssertDelay(400, schedule, time, 100, true);
    }

    [TestMethod]
    public void Has_no_breaks_without_an_interval()
    {
        ManualTimeProvider time = new();
        MonitorSchedule schedule = new(TimeSpan.Zero, time);

        for (int i = 0; i < 5; i++)
            AssertDelay(0, schedule, time, i * 50, true);
    }

    [TestMethod]
    public void Waits_if_there_are_no_values()
    {
        ManualTimeProvider time = new();
        MonitorSchedule fast = new(TimeSpan.Zero, time);
        AssertDelay(1000, fast, time, 0, false);
        AssertDelay(950, fast, time, 1000 + 50, false);
        AssertDelay(0, fast, time, 950 + 20, true);
        AssertDelay(0, fast, time, 10_000, false);

        MonitorSchedule slow = new(TimeSpan.FromSeconds(3), time);
        AssertDelay(2900, slow, time, 100, false);
    }

    private static void AssertDelay(int expected, MonitorSchedule schedule, ManualTimeProvider time, int elapsed, bool hasValues)
    {
        time.Elapsed += TimeSpan.FromMilliseconds(elapsed);
        Assert.AreEqual(expected, schedule.GetDelay(hasValues).TotalMilliseconds);
    }

    #endregion
}