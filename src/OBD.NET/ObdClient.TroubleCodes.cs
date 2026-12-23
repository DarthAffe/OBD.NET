using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Protocol;
using OBD.NET.Values;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Methods - Trouble codes

    /// <summary>
    /// Reads the trouble codes of all ECUs and blocks until they have answered.
    /// </summary>
    /// <remarks>
    /// The result is only empty if the car has confirmed that there are no codes. If the answer of an ECU is damaged, this asks again and then fails instead of leaving out codes.
    /// Cars that don't have the list usually don't answer at all, which leads to an <see cref="ObdError.NoData"/>. This is common for <see cref="TroubleCodeKind.Permanent"/>.
    /// </remarks>
    /// <param name="kind">The list to read.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The codes, sorted by the address of the ECU. The same code can be reported by several ECUs.</returns>
    /// <exception cref="ObdException">There is no usable answer, or at least one ECU has not answered properly.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IReadOnlyList<Reading<TroubleCode>> ReadTroubleCodes(TroubleCodeKind kind = TroubleCodeKind.Stored, CancellationToken cancellationToken = default)
        => GetResult(ReadTroubleCodesAsync(kind, false, cancellationToken));

    /// <summary>
    /// Reads the trouble codes of all ECUs without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadTroubleCodes"/>
    public Task<IReadOnlyList<Reading<TroubleCode>>> ReadTroubleCodesAsync(TroubleCodeKind kind = TroubleCodeKind.Stored, CancellationToken cancellationToken = default)
        => ReadTroubleCodesAsync(kind, true, cancellationToken).AsTask();

    private ValueTask<IReadOnlyList<Reading<TroubleCode>>> ReadTroubleCodesAsync(TroubleCodeKind kind, bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadTroubleCodes), Stopwatch.GetTimestamp(), RequestTroubleCodesAsync(kind, isAsync, cancellationToken));

    private async ValueTask<IReadOnlyList<Reading<TroubleCode>>> RequestTroubleCodesAsync(TroubleCodeKind kind, bool isAsync, CancellationToken cancellationToken)
    {
        ObdCommand<TroubleCode[]> command = CreateTroubleCodeCommand(kind);

        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            for (int i = 0; ; i++)
            {
                ObdResponse response = await ExecuteAsync(command, isAsync, cancellationToken).ConfigureAwait(false);
                if ((response.Error == ObdError.NoData) && (response.Messages.Count == 0) && await IsWithoutCodesAsync(kind, isAsync, cancellationToken).ConfigureAwait(false))
                    return [];

                try
                {
                    return [.. GetAnswers(response, command, true).OrderBy(x => x.Ecu).SelectMany(GetReadings)];
                }
                catch (ObdException exception) when ((i == 0) && (exception.Error is ObdError.DataError or ObdError.UnexpectedResponse or ObdError.Rejected))
                {
                    // Could have been a bad moment, for example because an ECU was busy.
                }
            }
        }
        finally
        {
            _turn.Exit();
        }

        IEnumerable<Reading<TroubleCode>> GetReadings(EcuMessage answer)
            => Decode<TroubleCode[]>(answer, command, command, default, _logger).Value.Select(code => new Reading<TroubleCode>(code, answer.Ecu));
    }

    // Older cars may not answer if they have no codes. The same happens if the ignition was turned off, so the car has to confirm it with a PID every car supports.
    private async ValueTask<bool> IsWithoutCodesAsync(TroubleCodeKind kind, bool isAsync, CancellationToken cancellationToken)
    {
        // With CAN every ECU that has the list answers.
        if ((kind == TroubleCodeKind.Permanent) || ((kind == TroubleCodeKind.Pending) && IsCan))
            return false;

        Pid<MonitorStatus> pid = Pids.MonitorStatus;
        IReadOnlyList<EcuMessage> answers = GetAnswers(await ExecuteAsync(pid, isAsync, cancellationToken).ConfigureAwait(false), pid, true);

        // This is only the number of the stored codes.
        return (kind == TroubleCodeKind.Pending) || answers.All(x => Decode<MonitorStatus>(x, pid, pid, default, _logger).Value.TroubleCodeCount == 0);
    }

    // The protocol can still change until the car has answered, so it is only checked when the answer is read.
    private ObdCommand<TroubleCode[]> CreateTroubleCodeCommand(TroubleCodeKind kind) => kind switch
    {
        TroubleCodeKind.Stored => new(0x03, [], "Stored trouble codes", null, d => TroubleCodeDecoder.Decode(d.Bytes, IsCan)),
        TroubleCodeKind.Pending => new(0x07, [], "Pending trouble codes", null, d => TroubleCodeDecoder.Decode(d.Bytes, IsCan)),
        TroubleCodeKind.Permanent => new(0x0A, [], "Permanent trouble codes", null, d => TroubleCodeDecoder.Decode(d.Bytes, IsCan)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of trouble codes is unknown.")
    };

    #endregion
}