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
    #region Constants

    private const byte FreezeFrameService = 0x02;

    // The standard allows several frames, but normally there is only this one.
    private const byte FreezeFrameNumber = 0x00;

    // This PID only exists here and not in the live data.
    private const byte FreezeFrameTroubleCodeId = 0x02;

    private static readonly ObdCommand<TroubleCode> FreezeFrameTroubleCodeCommand
        = new(FreezeFrameService, [FreezeFrameTroubleCodeId, FreezeFrameNumber], "Trouble code of the freeze frame", 2, d => new TroubleCode(d.UInt16(0)));

    #endregion

    #region Methods - Freeze frames

    /// <summary>
    /// Reads the values the ECUs have saved when they have detected a problem, and blocks until everything is read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The result is only empty if the car has confirmed that nothing is saved. Cars that don't support this may not answer at all, which leads to an <see cref="ObdError.NoData"/>.
    /// Clearing the trouble codes also erases the freeze frames.
    /// </para>
    /// <para>
    /// Every value needs a separate request, so this can take several seconds. Other queries don't have to wait for the end.
    /// If the car replaces a freeze frame in the meantime, this starts again, so that the values always belong together.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The freeze frames, sorted by the address of the ECU. There is one per ECU at most, because additional ones some manufacturers use are not read.</returns>
    /// <exception cref="ObdException">There is no usable answer, or it is not certain which values are saved.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IReadOnlyList<FreezeFrame> ReadFreezeFrames(CancellationToken cancellationToken = default) => GetResult(ReadFreezeFramesAsync(false, cancellationToken));

    /// <summary>
    /// Reads the values the ECUs have saved when they have detected a problem, without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadFreezeFrames"/>
    public Task<IReadOnlyList<FreezeFrame>> ReadFreezeFramesAsync(CancellationToken cancellationToken = default) => ReadFreezeFramesAsync(true, cancellationToken).AsTask();

    private ValueTask<IReadOnlyList<FreezeFrame>> ReadFreezeFramesAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadFreezeFrames), Stopwatch.GetTimestamp(), RequestFreezeFramesAsync(isAsync, cancellationToken));

    private async ValueTask<IReadOnlyList<FreezeFrame>> RequestFreezeFramesAsync(bool isAsync, CancellationToken cancellationToken)
    {
        Reading<TroubleCode>[] codes = await ReadFreezeFrameTroubleCodesAsync(isAsync, cancellationToken).ConfigureAwait(false);
        for (int i = 0; codes.Length > 0; i++)
        {
            FreezeFrame[] frames = await ReadFreezeFrameValuesAsync(codes, isAsync, cancellationToken).ConfigureAwait(false);

            // This also fails if the ignition was turned off, instead of returning only a part of the values.
            Reading<TroubleCode>[] currentCodes = await ReadFreezeFrameTroubleCodesAsync(isAsync, cancellationToken).ConfigureAwait(false);
            if (currentCodes.SequenceEqual(codes))
                return Array.AsReadOnly(frames);

            if (i > 0)
                throw new ObdException(ObdError.DataError, "The car has replaced the freeze frame several times while it was read.");

            codes = currentCodes;
        }

        return [];
    }

    // Returns only the ECUs that have saved something.
    private async ValueTask<Reading<TroubleCode>[]> ReadFreezeFrameTroubleCodesAsync(bool isAsync, CancellationToken cancellationToken)
    {
        ObdCommand<TroubleCode> command = FreezeFrameTroubleCodeCommand;
        for (int i = 0; ; i++)
        {
            try
            {
                IReadOnlyList<EcuMessage> answers = await RequestAsync(command, isAsync, cancellationToken, true).ConfigureAwait(false);
                return [.. answers.DistinctBy(x => x.Ecu).OrderBy(x => x.Ecu).Select(x => Decode<TroubleCode>(x, command, command, default, _logger)).Where(x => x.Value.RawValue != 0)];
            }
            catch (ObdException exception) when ((i == 0) && (exception.Error is ObdError.DataError or ObdError.UnexpectedResponse or ObdError.Rejected))
            {
                // Could have been a bad moment, for example because an ECU was busy.
            }
        }
    }

    private async ValueTask<FreezeFrame[]> ReadFreezeFrameValuesAsync(Reading<TroubleCode>[] codes, bool isAsync, CancellationToken cancellationToken)
    {
        // Each ECU saves other PIDs.
        Dictionary<uint, HashSet<byte>> ids = codes.ToDictionary(x => x.Ecu, _ => new HashSet<byte>());
        for (int i = 0; i < PidCount; i += PidsPerBlock)
        {
            // Each list tells if there is another one.
            uint[] ecus = [.. ids.Where(x => (i == 0) || x.Value.Contains((byte)i)).Select(x => x.Key)];
            if (ecus.Length == 0)
                break;

            Pid<IReadOnlyList<byte>> block = GetSupportedPidsBlock(i);
            foreach (EcuMessage answer in await ReadFromFreezeFrameAsync(block, ecus, true, isAsync, cancellationToken).ConfigureAwait(false))
                ids[answer.Ecu].UnionWith(Decode<IReadOnlyList<byte>>(answer, block, block, default, _logger).Value);
        }

        foreach (HashSet<byte> ecuIds in ids.Values)
            ecuIds.RemoveWhere(x => (x % PidsPerBlock == 0) || (x == FreezeFrameTroubleCodeId));

        Dictionary<uint, Dictionary<byte, EcuMessage>> answers = codes.ToDictionary(x => x.Ecu, _ => new Dictionary<byte, EcuMessage>());
        foreach (Pid pid in GetPids(ids.Values.SelectMany(x => x).Distinct()))
        {
            uint[] ecus = [.. ids.Where(x => x.Value.Contains(pid.Id)).Select(x => x.Key)];
            foreach (EcuMessage answer in await ReadFromFreezeFrameAsync(pid, ecus, false, isAsync, cancellationToken).ConfigureAwait(false))
                answers[answer.Ecu].Add(pid.Id, answer);
        }

        return [.. codes.Select(x => new FreezeFrame(x, Array.AsReadOnly(GetPids(ids[x.Ecu])), answers[x.Ecu], _scale, _logger))];
    }

    // All ECUs answer at the same time. Tries twice if one of the given ones is missing.
    private async ValueTask<IReadOnlyCollection<EcuMessage>> ReadFromFreezeFrameAsync(Pid pid, uint[] ecus, bool isList, bool isAsync, CancellationToken cancellationToken)
    {
        ObdCommand<byte[]> command = new(FreezeFrameService, [pid.Id, FreezeFrameNumber], $"{pid.Name} (freeze frame)", null, d => d.Bytes.ToArray());
        Dictionary<uint, EcuMessage> result = [];
        for (int i = 0; (i < 2) && (result.Count < ecus.Length); i++)
        {
            // Nobody would notice if a list is damaged, because its PIDs would just not be there. If a single value is missing, the PID is still part of the freeze frame.
            bool hasToBeComplete = isList && (i > 0);
            try
            {
                foreach (EcuMessage answer in await RequestAsync(command, isAsync, cancellationToken, hasToBeComplete).ConfigureAwait(false))
                    if (ecus.Contains(answer.Ecu))
                        result.TryAdd(answer.Ecu, answer);
            }
            catch (ObdException exception) when (IsNotAvailable(exception)
                                              || (!hasToBeComplete && (exception.Error is ObdError.DataError or ObdError.BufferFull or ObdError.UnknownCommand or ObdError.UnexpectedResponse)))
            {
                // This is only about a single request, so the others can still work.
            }
        }

        return result.Values;
    }

    #endregion
}