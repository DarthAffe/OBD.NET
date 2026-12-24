using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Constants

    private static readonly TimeSpan MaximumInterval = TimeSpan.FromDays(1);

    #endregion

    #region Properties & Fields

    internal ILogger Logger => _logger;

    #endregion

    #region Methods - Monitoring

    /// <summary>
    /// Reads values again and again until you stop. Use <see cref="ObdMonitor"/> if your app is not asynchronous.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The values are read like with <see cref="QueryMany(IEnumerable{Pid}, CancellationToken)"/>. The next ones are only read when the loop asks for them, so they are always up to date, even if the loop is slow.
    /// Other queries can be used at the same time and get their turn in between.
    /// </para>
    /// <para>
    /// Temporary problems, for example if the car doesn't answer while the engine starts, don't end the loop. The readings are empty then and <see cref="ObdReadings.Exception"/> tells the reason.
    /// </para>
    /// <para>
    /// Values that don't change as fast can have their own loop with a longer interval, which can run at the same time. Changing the PIDs from round to round would be slower,
    /// because the client has to learn for each combination how many lines the car answers with.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// await foreach (ObdReadings readings in client.MonitorAsync([Pids.EngineSpeed, Pids.VehicleSpeed], TimeSpan.FromMilliseconds(500), cancellationToken))
    ///     if (readings.TryGet(Pids.EngineSpeed, out Reading&lt;RotationalSpeed&gt; speed))
    ///         Console.WriteLine(speed.Value.RevolutionsPerMinute);
    /// </code>
    /// </example>
    /// <param name="pids">The PIDs. There can be more than six.</param>
    /// <param name="interval">
    /// The time from one reading to the next one. By default the values are read as fast as possible. If a round returns no values at all, the next one starts at the earliest after one second.
    /// </param>
    /// <param name="cancellationToken">Ends the loop with an <see cref="OperationCanceledException"/>. Leaving the loop with <c>break</c> also works.</param>
    /// <returns>The readings, without an end.</returns>
    /// <exception cref="ObdException">The connection is lost.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IAsyncEnumerable<ObdReadings> MonitorAsync(IEnumerable<Pid> pids, TimeSpan interval = default, CancellationToken cancellationToken = default)
    {
        Pid[] requested = CheckMonitoring(pids, interval);
        return ReadRepeatedlyAsync(requested, null, interval, cancellationToken);
    }

    /// <summary>
    /// Reads values of a single ECU again and again until you stop. Use <see cref="ObdMonitor"/> if your app is not asynchronous.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The values are read like with <see cref="QueryMany(IEnumerable{Pid}, EcuAddress, CancellationToken)"/>. Everything else is the same as without an ECU.
    /// </para>
    /// <para>
    /// If the address doesn't fit to the protocol of the car, the loop doesn't end. <see cref="ObdReadings.Exception"/> is <see cref="ObdError.NoData"/> then.
    /// </para>
    /// </remarks>
    /// <param name="pids">The PIDs. There can be more than six.</param>
    /// <param name="target">The ECU, or <c>null</c> to ask all of them.</param>
    /// <param name="interval">
    /// The time from one reading to the next one. By default the values are read as fast as possible. If a round returns no values at all, the next one starts at the earliest after one second.
    /// </param>
    /// <param name="cancellationToken">Ends the loop with an <see cref="OperationCanceledException"/>. Leaving the loop with <c>break</c> also works.</param>
    /// <returns>The readings, without an end.</returns>
    /// <exception cref="ObdException">The connection is lost.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IAsyncEnumerable<ObdReadings> MonitorAsync(IEnumerable<Pid> pids, EcuAddress? target, TimeSpan interval = default, CancellationToken cancellationToken = default)
    {
        Pid[] requested = CheckMonitoring(pids, interval);
        return ReadRepeatedlyAsync(requested, target, interval, cancellationToken);
    }

    private async IAsyncEnumerable<ObdReadings> ReadRepeatedlyAsync(Pid[] pids, EcuAddress? target, TimeSpan interval, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        MonitorSchedule schedule = CreateSchedule(interval);
        while (true)
        {
            ObdReadings readings = await ReadRoundAsync(pids, target, true, cancellationToken).ConfigureAwait(false);
            yield return readings;

            TimeSpan delay = schedule.GetDelay(readings.HasValues);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static Pid[] CheckMonitoring(IEnumerable<Pid> pids, TimeSpan interval)
    {
        Pid[] result = CheckPids(pids);
        if (result.Length == 0)
            throw new ArgumentException("There has to be at least one PID.", nameof(pids));

        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(interval, MaximumInterval);
        return result;
    }

    internal MonitorSchedule CreateSchedule(TimeSpan interval) => new(interval, _options.TimeProvider);

    /// <summary>
    /// Reads the values once. Temporary problems are part of the result, everything else is thrown.
    /// </summary>
    internal ObdReadings ReadRound(Pid[] pids, EcuAddress? target) => GetResult(ReadRoundAsync(pids, target, false, CancellationToken.None));

    private async ValueTask<ObdReadings> ReadRoundAsync(Pid[] pids, EcuAddress? target, bool isAsync, CancellationToken cancellationToken)
    {
        try
        {
            return await QueryManyAsync(pids, target, isAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
        {
            return new ObdReadings(pids, exception, _logger);
        }
    }

    #endregion
}