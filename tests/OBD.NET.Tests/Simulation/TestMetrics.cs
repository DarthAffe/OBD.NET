using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using OBD.NET.Logging;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// Remembers everything that is measured by the clients that use these <see cref="Metrics"/>.
/// </summary>
internal sealed class TestMetrics : IDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<Measurement> _measurements = [];
    private readonly Meter _meter = new(ObdClient.MeterName);
    private readonly MeterListener _listener = new();

    /// <summary>
    /// Gets the metrics for the client.
    /// </summary>
    public ObdMetrics Metrics { get; }

    /// <summary>
    /// Gets or sets an exception that is thrown by the listener.
    /// </summary>
    public Exception? Error { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates the metrics. Without a listener nothing is measured.
    /// </summary>
    public TestMetrics(bool isListening = true)
    {
        this.Metrics = new ObdMetrics(_meter);

        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (isListening && (instrument.Meter == _meter))
                listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.Start();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the values of all tags of an instrument, one entry per measurement.
    /// </summary>
    public string GetTags(string instrument) => string.Join('|', Get(instrument).Select(x => string.Join(' ', x.Tags.Select(y => $"{y.Key}={y.Value}"))));

    /// <summary>
    /// Gets the measured values of an instrument.
    /// </summary>
    public double[] GetValues(string instrument) => [.. Get(instrument).Select(x => x.Value)];

    public void Clear()
    {
        lock (_lock)
            _measurements.Clear();
    }

    private Measurement[] Get(string instrument)
    {
        lock (_lock)
            return [.. _measurements.Where(x => x.Instrument == instrument)];
    }

    private void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        lock (_lock)
            _measurements.Add(new Measurement(instrument.Name, value, tags.ToArray()));

        if (Error != null)
            throw Error;
    }

    public void Dispose()
    {
        _listener.Dispose();
        _meter.Dispose();
    }

    #endregion

    #region Classes

    private sealed record Measurement(string Instrument, double Value, KeyValuePair<string, object?>[] Tags);

    #endregion
}