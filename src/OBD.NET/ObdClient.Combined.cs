using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Methods - Several PIDs

    /// <summary>
    /// Asks the car for several values and blocks until it has answered. This is much faster than asking for each value, because CAN allows up to six PIDs per request.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Older protocols don't support this, so the values are read one after the other. The same happens if an ECU doesn't answer combined requests correctly.
    /// </para>
    /// <para>
    /// PIDs that are not part of the list of the car are not asked for and have no value. Use <see cref="TryQuery{T}(Pid{T}, out Reading{T}, CancellationToken)"/> to ask anyway.
    /// </para>
    /// </remarks>
    /// <param name="pids">The PIDs. There can be more than six. The <see cref="ObdCommand.Length"/> of own ones has to be exact, or <c>null</c> to read them separately.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The values. Some of them can be missing, for example if the car doesn't support the PID.</returns>
    /// <exception cref="ObdException">There was a problem that is not about a single value, for example a lost connection.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public ObdReadings QueryMany(IEnumerable<Pid> pids, CancellationToken cancellationToken = default)
        => GetResult(QueryManyAsync(pids, null, false, cancellationToken));

    /// <summary>
    /// Asks the car for several values without blocking. This is much faster than asking for each value, because CAN allows up to six PIDs per request.
    /// </summary>
    /// <inheritdoc cref="QueryMany(IEnumerable{Pid}, CancellationToken)"/>
    public Task<ObdReadings> QueryManyAsync(IEnumerable<Pid> pids, CancellationToken cancellationToken = default)
        => QueryManyAsync(pids, null, true, cancellationToken).AsTask();

    /// <summary>
    /// Asks a single ECU for several values and blocks until it has answered.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is useful if the app also reads own commands from the same ECU. The adapter needs additional time each time it has to change between this ECU and all of them.
    /// </para>
    /// <para>
    /// Only PIDs that are part of the list of this ECU have a value. It is read together with the lists of the other ECUs, so ECUs that are not part of the OBD standard have none.
    /// </para>
    /// </remarks>
    /// <param name="pids">The PIDs. There can be more than six. The <see cref="ObdCommand.Length"/> of own ones has to be exact, or <c>null</c> to read them separately.</param>
    /// <param name="target">The ECU, or <c>null</c> to ask all of them.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The values. Some of them can be missing, for example if the ECU doesn't support the PID.</returns>
    /// <exception cref="ObdException">There was a problem that is not about a single value, for example a lost connection. It is <see cref="ObdError.NoData"/> if the address doesn't fit to the protocol of the car.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public ObdReadings QueryMany(IEnumerable<Pid> pids, EcuAddress? target, CancellationToken cancellationToken = default)
        => GetResult(QueryManyAsync(pids, target, false, cancellationToken));

    /// <summary>
    /// Asks a single ECU for several values without blocking.
    /// </summary>
    /// <inheritdoc cref="QueryMany(IEnumerable{Pid}, EcuAddress, CancellationToken)"/>
    public Task<ObdReadings> QueryManyAsync(IEnumerable<Pid> pids, EcuAddress? target, CancellationToken cancellationToken = default)
        => QueryManyAsync(pids, target, true, cancellationToken).AsTask();

    private ValueTask<ObdReadings> QueryManyAsync(IEnumerable<Pid> pids, EcuAddress? target, bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(QueryMany), Stopwatch.GetTimestamp(), ReadManyAsync(pids, target, isAsync, cancellationToken));

    private async ValueTask<ObdReadings> ReadManyAsync(IEnumerable<Pid> pids, EcuAddress? target, bool isAsync, CancellationToken cancellationToken)
    {
        Pid[] requested = CheckPids(pids);
        Dictionary<byte, EcuMessage> answers = [];
        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            CheckTarget(target);
            if (requested.Length > 0)
                await ReadSupportedPidsAsync(requested.Max(x => x.Id), isAsync, cancellationToken).ConfigureAwait(false);

            PidSupport support = target == null ? _pidSupport : GetPidSupport(target.ResponseId);
            Dictionary<byte, int> combined = [];
            List<Pid> separate = [];
            foreach (IGrouping<byte, Pid> group in requested.Where(x => (x.Id == 0) || support.Contains(x.Id)).GroupBy(x => x.Id).OrderBy(x => x.Key))
                if (GetCombinedLength(group, support) is int length)
                    combined.Add(group.Key, length);
                else
                    separate.Add(group.First());

            foreach (KeyValuePair<byte, int>[] group in combined.Chunk(CombinedRequest.MaximumCount))
            {
                Pid[] groupPids = [.. group.Select(x => requested.First(y => y.Id == x.Key))];
                if (groupPids.Length > 1)
                    await ReadCombinedAsync(new CombinedRequest(new Dictionary<byte, int>(group), target), groupPids, support, answers, isAsync, cancellationToken).ConfigureAwait(false);
                else
                    separate.Add(groupPids[0]);
            }

            foreach (Pid pid in separate)
                await ReadSeparatelyAsync(pid, target, answers, isAsync, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Exit();
        }

        return new ObdReadings(Array.AsReadOnly(requested), answers, _scale, _logger);
    }

    private static Pid[] CheckPids(IEnumerable<Pid> pids)
    {
        ArgumentNullException.ThrowIfNull(pids);

        Pid[] result = [.. pids];
        return result.Contains(null) ? throw new ArgumentException("There is a PID that is null.", nameof(pids)) : result;
    }

    // Returns null if the PID can't be combined with others.
    private int? GetCombinedLength(IEnumerable<Pid> definitions, PidSupport support)
    {
        int?[] lengths = [.. definitions.Select(x => x.Length).Distinct()];
        byte id = definitions.First().Id;

        if (!IsCan || (lengths is not [> 0]) || !support.CanCombine(id))
            return null;

        // The fuel trims have a second byte if the engine has more than two banks, which is the case if the car describes its oxygen sensors with the PID 1D.
        if ((id is >= 0x06 and <= 0x09) && _pidSupport.Contains(Pids.OxygenSensorsPresent4Banks.Id))
            return null;

        return lengths[0];
    }

    private async ValueTask ReadCombinedAsync(CombinedRequest request, Pid[] pids, PidSupport support, Dictionary<byte, EcuMessage> answers, bool isAsync, CancellationToken cancellationToken)
    {
        ObdResponse response = await ExecuteAsync(request.Command, isAsync, cancellationToken).ConfigureAwait(false);

        // Asking separately only helps if the reason could be that the car or the adapter doesn't support this.
        if (response.Error is not (null or ObdError.NoData or ObdError.DataError or ObdError.BufferFull or ObdError.UnknownCommand or ObdError.UnexpectedResponse))
            GetAnswers(response, request.Command);

        // Could be the answer to something else, so the right one could still arrive.
        if (!request.TryRead(response, answers) || (response.Error == ObdError.UnexpectedResponse))
            _session.RequireSynchronization();

        Pid[] missing = [.. pids.Where(x => !answers.ContainsKey(x.Id))];
        foreach (Pid pid in pids.Except(missing))
            support.AddCombineSuccess(pid.Id);

        if (missing.Length == 0)
            return;

        ObdLog.CombinedAnswerIncomplete(_logger, request.Command.Name, missing.Length);
        foreach (Pid pid in missing)
            if (await ReadSeparatelyAsync(pid, request.Command.Target, answers, isAsync, cancellationToken).ConfigureAwait(false))
                support.AddCombineFailure(pid.Id);
            else if (response.Error == ObdError.NoData)
                return; // The car doesn't answer at all, so there is no point in waiting for each of the others.
    }

    private async ValueTask<bool> ReadSeparatelyAsync(Pid pid, EcuAddress? target, Dictionary<byte, EcuMessage> answers, bool isAsync, CancellationToken cancellationToken)
    {
        ObdCommand command = target == null ? pid : new ObdCommand<object?>(pid.Service, pid.Parameters, pid.Name, null, _ => null, target);
        ObdResponse response = await ExecuteAsync(command, isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            answers[pid.Id] = GetMainAnswer(GetAnswers(response, command));
            return true;
        }
        catch (ObdException exception) when (IsNotAvailable(exception))
        {
            return false;
        }
    }

    #endregion
}