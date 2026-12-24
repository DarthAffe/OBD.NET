using System;
using System.Collections.Generic;
using System.Threading;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Protocol;

namespace OBD.NET;

/// <summary>
/// Reads values again and again in the background and raises an event each time. Use <see cref="ObdClient.MonitorAsync(IEnumerable{Pid}, TimeSpan, CancellationToken)"/> if your app is asynchronous.
/// </summary>
/// <remarks>
/// <para>
/// The values are read like with <see cref="ObdClient.QueryMany(IEnumerable{Pid}, CancellationToken)"/>. Other queries can be used at the same time and get their turn in between.
/// </para>
/// <para>
/// Temporary problems, for example if the car doesn't answer while the engine starts, don't stop the monitor. The readings are empty then and <see cref="ObdReadings.Exception"/> tells the reason.
/// If the connection is lost, the monitor raises a last event with <see cref="ObdError.ConnectionLost"/> and stops.
/// </para>
/// <para>
/// Values that don't change as fast can have their own monitor with a longer interval. Several monitors can use the same client at the same time.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using ObdMonitor monitor = new(client, [Pids.EngineSpeed, Pids.VehicleSpeed], TimeSpan.FromMilliseconds(500));
/// monitor.Updated += (_, readings) =>
/// {
///     if (readings.TryGet(Pids.EngineSpeed, out Reading&lt;RotationalSpeed&gt; speed))
///         Console.WriteLine(speed.Value.RevolutionsPerMinute);
/// };
///
/// monitor.Start();
/// </code>
/// </example>
public sealed class ObdMonitor : IDisposable
{
    #region Properties & Fields

    private readonly ObdClient _client;
    private readonly Pid[] _pids;
    private readonly EcuAddress? _target;
    private readonly TimeSpan _interval;

    // Protects everything below. A thread stops as soon as it is no longer the current one.
    private readonly object _lock = new();
    private Thread? _currentThread;
    private Thread? _lastThread;
    private bool _isDisposed;

    /// <summary>
    /// Gets a value indicating whether the monitor is started. This is <c>false</c> after the connection was lost or the client was disposed.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_lock)
                return _currentThread != null;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a monitor. It does nothing until <see cref="Start"/> is called.
    /// </summary>
    /// <param name="client">The connected client. It is not disposed by the monitor.</param>
    /// <param name="pids">The PIDs. There can be more than six.</param>
    /// <param name="interval">
    /// The time from one reading to the next one. By default the values are read as fast as possible. If a round returns no values at all, the next one starts at the earliest after one second.
    /// </param>
    public ObdMonitor(ObdClient client, IEnumerable<Pid> pids, TimeSpan interval = default)
        : this(client, pids, null, interval)
    { }

    /// <summary>
    /// Creates a monitor for a single ECU. It does nothing until <see cref="Start"/> is called.
    /// </summary>
    /// <remarks>
    /// The values are read like with <see cref="ObdClient.QueryMany(IEnumerable{Pid}, EcuAddress, CancellationToken)"/>.
    /// If the address doesn't fit to the protocol of the car, the monitor doesn't stop. <see cref="ObdReadings.Exception"/> is <see cref="ObdError.NoData"/> then.
    /// </remarks>
    /// <param name="client">The connected client. It is not disposed by the monitor.</param>
    /// <param name="pids">The PIDs. There can be more than six.</param>
    /// <param name="target">The ECU, or <c>null</c> to ask all of them.</param>
    /// <param name="interval">
    /// The time from one reading to the next one. By default the values are read as fast as possible. If a round returns no values at all, the next one starts at the earliest after one second.
    /// </param>
    public ObdMonitor(ObdClient client, IEnumerable<Pid> pids, EcuAddress? target, TimeSpan interval = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        this._client = client;
        this._pids = ObdClient.CheckMonitoring(pids, interval);
        this._target = target;
        this._interval = interval;
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs each time the values were read, also if there was a problem.
    /// </summary>
    /// <remarks>
    /// The event is raised by a thread of the monitor, one after the other. The next values are only read when all handlers are done.
    /// Apps with a user interface have to switch to the UI thread themselves. Exceptions of a handler are logged and otherwise ignored.
    /// </remarks>
    public event EventHandler<ObdReadings>? Updated;

    #endregion

    #region Methods

    /// <summary>
    /// Starts reading. Nothing happens if the monitor is already running. It can be started again after it was stopped.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The monitor is disposed.</exception>
    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (_currentThread != null)
                return;

            Thread? previous = _lastThread;
            _currentThread = _lastThread = new Thread(() => Run(previous)) { IsBackground = true, Name = "OBD.NET monitor" };
            _currentThread.Start();
        }
    }

    /// <summary>
    /// Stops reading. This doesn't wait, so it can be called from everywhere, including the event. An event that is just being raised is not interrupted.
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            _currentThread = null;
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>
    /// Stops reading for good. The client stays connected.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
            _isDisposed = true;

        Stop();
    }

    private void Run(Thread? previous)
    {
        // It could still be busy with an event, and there should never be two at the same time.
        previous?.Join();

        MonitorSchedule schedule = _client.CreateSchedule(_interval);
        TimeSpan delay = TimeSpan.Zero;
        while (Wait(delay))
        {
            ObdReadings readings;
            try
            {
                readings = _client.ReadRound(_pids, _target);
            }
            catch (ObdException exception)
            {
                if (End())
                    Raise(new ObdReadings(_pids, exception, _client.Logger));

                return;
            }
            catch (ObjectDisposedException)
            {
                End();
                return;
            }

            // Could have been stopped in the meantime.
            if (!Wait(TimeSpan.Zero))
                return;

            Raise(readings);
            delay = schedule.GetDelay(readings.HasValues);
        }
    }

    // Returns false if the monitor was stopped.
    private bool Wait(TimeSpan delay)
    {
        lock (_lock)
        {
            // Only Stop ends this early.
            if ((_currentThread == Thread.CurrentThread) && (delay > TimeSpan.Zero))
                Monitor.Wait(_lock, delay);

            return _currentThread == Thread.CurrentThread;
        }
    }

    // Returns false if the monitor was already stopped.
    private bool End()
    {
        lock (_lock)
        {
            if (_currentThread != Thread.CurrentThread)
                return false;

            _currentThread = null;
            return true;
        }
    }

    private void Raise(ObdReadings readings)
    {
        foreach (EventHandler<ObdReadings> handler in Delegate.EnumerateInvocationList(Updated))
            try
            {
                handler(this, readings);
            }
            catch (Exception exception)
            {
                // Would end the whole app, for example because a value is missing.
                ObdLog.HandlerFailed(_client.Logger, exception);
            }
    }

    #endregion
}