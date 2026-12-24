using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Methods - PIDs

    /// <summary>
    /// Asks the car for a value and blocks until it has answered.
    /// </summary>
    /// <param name="pid">The PID.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The value. If several ECUs have answered, it is the one of the ECU with the lowest address, which is usually the engine.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="InvalidOperationException">The service of the command is not known to only read data, and <see cref="ObdClientOptions.AllowUnrestrictedCommands"/> is off.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public Reading<T> Query<T>(Pid<T> pid, CancellationToken cancellationToken = default)
        => GetResult(QueryAsync<T>(pid, pid, false, cancellationToken));

    /// <summary>
    /// Asks the car for a value without blocking.
    /// </summary>
    /// <inheritdoc cref="Query{T}(Pid{T}, CancellationToken)"/>
    public Task<Reading<T>> QueryAsync<T>(Pid<T> pid, CancellationToken cancellationToken = default)
        => QueryAsync<T>(pid, pid, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for a value it may not support, and blocks until it has answered.
    /// </summary>
    /// <param name="pid">The PID.</param>
    /// <param name="reading">The value, if there is one.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns><c>true</c> if there is a value, <c>false</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query{T}(Pid{T}, CancellationToken)"/>
    public bool TryQuery<T>(Pid<T> pid, out Reading<T> reading, CancellationToken cancellationToken = default)
    {
        Reading<T>? result = GetResult(TryQueryAsync<T>(pid, pid, false, cancellationToken));
        reading = result.GetValueOrDefault();
        return result.HasValue;
    }

    /// <summary>
    /// Asks the car for a value it may not support, without blocking.
    /// </summary>
    /// <returns>The value, or <c>null</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query{T}(Pid{T}, CancellationToken)"/>
    public Task<Reading<T>?> TryQueryAsync<T>(Pid<T> pid, CancellationToken cancellationToken = default)
        => TryQueryAsync<T>(pid, pid, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for the values of all ECUs and blocks until they have answered.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query{T}(Pid{T}, CancellationToken)"/>
    public IReadOnlyList<Reading<T>> QueryAll<T>(Pid<T> pid, CancellationToken cancellationToken = default)
        => GetResult(QueryAllAsync<T>(pid, pid, false, cancellationToken));

    /// <summary>
    /// Asks the car for the values of all ECUs without blocking.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query{T}(Pid{T}, CancellationToken)"/>
    public Task<IReadOnlyList<Reading<T>>> QueryAllAsync<T>(Pid<T> pid, CancellationToken cancellationToken = default)
        => QueryAllAsync<T>(pid, pid, true, cancellationToken).AsTask();

    #endregion

    #region Methods - Commands

    /// <summary>
    /// Asks the car for a value and blocks until it has answered.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The value. If several ECUs have answered, it is the one of the ECU with the lowest address, which is usually the engine.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="InvalidOperationException">The service of the command is not known to only read data, and <see cref="ObdClientOptions.AllowUnrestrictedCommands"/> is off.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public Reading<T> Query<T>(ObdCommand<T> command, CancellationToken cancellationToken = default)
        => GetResult(QueryAsync<T>(command, command, false, cancellationToken));

    /// <summary>
    /// Asks the car for a value without blocking.
    /// </summary>
    /// <inheritdoc cref="Query{T}(ObdCommand{T}, CancellationToken)"/>
    public Task<Reading<T>> QueryAsync<T>(ObdCommand<T> command, CancellationToken cancellationToken = default)
        => QueryAsync<T>(command, command, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for a value it may not support, and blocks until it has answered.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="reading">The value, if there is one.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns><c>true</c> if there is a value, <c>false</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query{T}(ObdCommand{T}, CancellationToken)"/>
    public bool TryQuery<T>(ObdCommand<T> command, out Reading<T> reading, CancellationToken cancellationToken = default)
    {
        Reading<T>? result = GetResult(TryQueryAsync<T>(command, command, false, cancellationToken));
        reading = result.GetValueOrDefault();
        return result.HasValue;
    }

    /// <summary>
    /// Asks the car for a value it may not support, without blocking.
    /// </summary>
    /// <returns>The value, or <c>null</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query{T}(ObdCommand{T}, CancellationToken)"/>
    public Task<Reading<T>?> TryQueryAsync<T>(ObdCommand<T> command, CancellationToken cancellationToken = default)
        => TryQueryAsync<T>(command, command, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for the values of all ECUs and blocks until they have answered.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query{T}(ObdCommand{T}, CancellationToken)"/>
    public IReadOnlyList<Reading<T>> QueryAll<T>(ObdCommand<T> command, CancellationToken cancellationToken = default)
        => GetResult(QueryAllAsync<T>(command, command, false, cancellationToken));

    /// <summary>
    /// Asks the car for the values of all ECUs without blocking.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query{T}(ObdCommand{T}, CancellationToken)"/>
    public Task<IReadOnlyList<Reading<T>>> QueryAllAsync<T>(ObdCommand<T> command, CancellationToken cancellationToken = default)
        => QueryAllAsync<T>(command, command, true, cancellationToken).AsTask();

    #endregion

    #region Methods - Commands chosen at runtime

    /// <summary>
    /// Asks the car for a value and blocks until it has answered.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The value. If several ECUs have answered, it is the one of the ECU with the lowest address, which is usually the engine.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="InvalidOperationException">The service of the command is not known to only read data, and <see cref="ObdClientOptions.AllowUnrestrictedCommands"/> is off.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public Reading<object?> Query(ObdCommand command, CancellationToken cancellationToken = default)
        => GetResult(QueryAsync<object?>(command, command, false, cancellationToken));

    /// <summary>
    /// Asks the car for a value without blocking.
    /// </summary>
    /// <inheritdoc cref="Query(ObdCommand, CancellationToken)"/>
    public Task<Reading<object?>> QueryAsync(ObdCommand command, CancellationToken cancellationToken = default)
        => QueryAsync<object?>(command, command, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for a value it may not support, and blocks until it has answered.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="reading">The value, if there is one.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns><c>true</c> if there is a value, <c>false</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query(ObdCommand, CancellationToken)"/>
    public bool TryQuery(ObdCommand command, out Reading<object?> reading, CancellationToken cancellationToken = default)
    {
        Reading<object?>? result = GetResult(TryQueryAsync<object?>(command, command, false, cancellationToken));
        reading = result.GetValueOrDefault();
        return result.HasValue;
    }

    /// <summary>
    /// Asks the car for a value it may not support, without blocking.
    /// </summary>
    /// <returns>The value, or <c>null</c> if the car has not answered or has rejected the request. All other problems still throw an exception.</returns>
    /// <inheritdoc cref="Query(ObdCommand, CancellationToken)"/>
    public Task<Reading<object?>?> TryQueryAsync(ObdCommand command, CancellationToken cancellationToken = default)
        => TryQueryAsync<object?>(command, command, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks the car for the values of all ECUs and blocks until they have answered.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query(ObdCommand, CancellationToken)"/>
    public IReadOnlyList<Reading<object?>> QueryAll(ObdCommand command, CancellationToken cancellationToken = default)
        => GetResult(QueryAllAsync<object?>(command, command, false, cancellationToken));

    /// <summary>
    /// Asks the car for the values of all ECUs without blocking.
    /// </summary>
    /// <returns>At least one value, sorted by the address of the ECU.</returns>
    /// <inheritdoc cref="Query(ObdCommand, CancellationToken)"/>
    public Task<IReadOnlyList<Reading<object?>>> QueryAllAsync(ObdCommand command, CancellationToken cancellationToken = default)
        => QueryAllAsync<object?>(command, command, true, cancellationToken).AsTask();

    #endregion

    #region Methods - Shared

    private ValueTask<Reading<T>> QueryAsync<T>(ObdCommand command, IObdDecoder<T> decoder, bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(Query), Stopwatch.GetTimestamp(), ReadAsync(command, decoder, isAsync, cancellationToken));

    private async ValueTask<Reading<T>> ReadAsync<T>(ObdCommand command, IObdDecoder<T> decoder, bool isAsync, CancellationToken cancellationToken)
        => Decode(GetMainAnswer(await RequestAsync(command, isAsync, cancellationToken).ConfigureAwait(false)), command, decoder, _scale, _logger);

    private async ValueTask<Reading<T>?> TryQueryAsync<T>(ObdCommand command, IObdDecoder<T> decoder, bool isAsync, CancellationToken cancellationToken)
    {
        try
        {
            return await QueryAsync(command, decoder, isAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (ObdException exception) when (IsNotAvailable(exception))
        {
            return null;
        }
    }

    private ValueTask<IReadOnlyList<Reading<T>>> QueryAllAsync<T>(ObdCommand command, IObdDecoder<T> decoder, bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(QueryAll), Stopwatch.GetTimestamp(), ReadAllAsync(command, decoder, isAsync, cancellationToken));

    private async ValueTask<IReadOnlyList<Reading<T>>> ReadAllAsync<T>(ObdCommand command, IObdDecoder<T> decoder, bool isAsync, CancellationToken cancellationToken)
    {
        IReadOnlyList<EcuMessage> answers = await RequestAsync(command, isAsync, cancellationToken).ConfigureAwait(false);
        return [.. answers.OrderBy(x => x.Ecu).Select(x => Decode(x, command, decoder, _scale, _logger))];
    }

    #endregion
}