using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Protocol;
using OBD.NET.Values;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Constants

    private const byte OxygenSensorTestService = 0x05;
    private const byte TestResultService = 0x06;

    #endregion

    #region Methods - Test results

    /// <summary>
    /// Reads the latest results of the tests the car uses to check its own emission control, and blocks until everything is read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This can show that a part is about to fail before there is a trouble code. The car keeps the results until the test runs again, also while the ignition is off. Clearing the trouble codes erases them.
    /// Results of tests that were not completed since then may be invalid, which <see cref="Pids.MonitorStatus"/> shows.
    /// </para>
    /// <para>
    /// The result is only empty if the car has confirmed that there are no tests. Cars that don't support this usually don't answer at all, which leads to an <see cref="ObdError.NoData"/>.
    /// This also happens for older cars that have results, but can't list them. If a car lists a test and then has no result for it, the test is left out.
    /// </para>
    /// <para>
    /// This needs many requests, so it can take several seconds. Other queries don't have to wait for the end.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The results, sorted by the address of the ECU.</returns>
    /// <exception cref="ObdException">There is no usable answer, or at least one is damaged.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <example>
    /// <code>
    /// foreach (Reading&lt;OnBoardTestResult&gt; test in client.ReadTestResults())
    ///     if (test.Value.Status == OnBoardTestStatus.Failed)
    ///         Console.WriteLine(test.Value);
    /// </code>
    /// </example>
    public IReadOnlyList<Reading<OnBoardTestResult>> ReadTestResults(CancellationToken cancellationToken = default) => GetResult(ReadTestResultsAsync(false, cancellationToken));

    /// <summary>
    /// Reads the latest results of the tests the car uses to check its own emission control, without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadTestResults"/>
    public Task<IReadOnlyList<Reading<OnBoardTestResult>>> ReadTestResultsAsync(CancellationToken cancellationToken = default) => ReadTestResultsAsync(true, cancellationToken).AsTask();

    private ValueTask<IReadOnlyList<Reading<OnBoardTestResult>>> ReadTestResultsAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadTestResults), Stopwatch.GetTimestamp(), RequestTestResultsAsync(isAsync, cancellationToken));

    private async ValueTask<IReadOnlyList<Reading<OnBoardTestResult>>> RequestTestResultsAsync(bool isAsync, CancellationToken cancellationToken)
    {
        List<Reading<OnBoardTestResult>> results = [];
        ObdException? notAvailable = null;
        bool isComplete = true;

        try
        {
            isComplete = await AddTestResultsAsync(results, TestResultService, [], CreateCommand, isAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (ObdException exception) when (IsNotAvailable(exception))
        {
            // Many cars without CAN only have the tests of the oxygen sensors.
            notAvailable = exception;
        }

        // With CAN they are part of the other results.
        foreach ((byte sensor, byte monitorId) in IsCan ? [] : await ReadOxygenSensorsAsync(isAsync, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                isComplete &= await AddTestResultsAsync(results, OxygenSensorTestService, [sensor], id => CreateOxygenSensorCommand(id, sensor, monitorId), isAsync, cancellationToken).ConfigureAwait(false);
                notAvailable = null;
            }
            catch (ObdException exception) when (IsNotAvailable(exception))
            {
                // Not every sensor is tested.
                isComplete = false;
            }
        }

        if (notAvailable != null)
            ExceptionDispatchInfo.Throw(notAvailable);

        // Fails if the reason is that the ignition was turned off, instead of returning only a part of the results.
        if (!isComplete)
            await RequestAsync(Pids.SupportedPids01To20, isAsync, cancellationToken).ConfigureAwait(false);

        return Array.AsReadOnly([.. results.OrderBy(x => x.Ecu)]);

        ObdCommand<OnBoardTestResult[]> CreateCommand(byte id)
            => new(TestResultService, [id], $"Test results {id:X2}", null, d => IsCan ? OnBoardTestDecoder.DecodeCan(id, d.Bytes) : [OnBoardTestDecoder.DecodeSerial(id, d.Bytes)]);

        static ObdCommand<OnBoardTestResult[]> CreateOxygenSensorCommand(byte id, byte sensor, byte monitorId)
            => new(OxygenSensorTestService, [id, sensor], $"Oxygen sensor test results {id:X2}", null, d => [OnBoardTestDecoder.DecodeOxygenSensor(monitorId, id, d.Bytes)]);
    }

    // Returns the bit that selects a sensor in a request, and the number cars with CAN use for the same sensor.
    private async ValueTask<List<(byte Sensor, byte MonitorId)>> ReadOxygenSensorsAsync(bool isAsync, CancellationToken cancellationToken)
    {
        bool hasTwoBanks = _pidSupport.Contains(Pids.OxygenSensorsPresent2Banks.Id);
        if (!hasTwoBanks && !_pidSupport.Contains(Pids.OxygenSensorsPresent4Banks.Id))
            return [];

        Pid pid = hasTwoBanks ? Pids.OxygenSensorsPresent2Banks : Pids.OxygenSensorsPresent4Banks;
        ObdCommand<byte> command = new(pid.Service, pid.Parameters, pid.Name, pid.Length, d => d[0]);

        int sensors = 0;
        foreach (EcuMessage answer in (await ReadTestAnswersAsync(command, null, isAsync, cancellationToken).ConfigureAwait(false)).Values.SelectMany(x => x))
            sensors |= Decode<byte>(answer, command, command, default, _logger).Value;

        const int MaximumSensorsPerBank = 4;
        int sensorsPerBank = hasTwoBanks ? 4 : 2;
        List<(byte Sensor, byte MonitorId)> result = [];
        for (int i = 0; i < 8; i++)
            if ((sensors & (1 << i)) != 0)
                result.Add(((byte)(1 << i), (byte)(1 + (i / sensorsPerBank * MaximumSensorsPerBank) + (i % sensorsPerBank))));

        return result;
    }

    // Returns false if something the car has listed is missing.
    private async ValueTask<bool> AddTestResultsAsync(
        List<Reading<OnBoardTestResult>> results,
        byte service,
        byte[] additionalParameters,
        Func<byte, ObdCommand<OnBoardTestResult[]>> createCommand,
        bool isAsync,
        CancellationToken cancellationToken)
    {
        bool isComplete = true;

        // Each ECU has other tests.
        Dictionary<uint, HashSet<byte>> ids = [];
        for (int i = 0; i < PidCount; i += PidsPerBlock)
        {
            // Each list tells if there is another one.
            byte start = (byte)i;
            uint[]? ecus = i == 0 ? null : GetEcus(start);
            if (ecus is [])
                break;

            ObdCommand<List<byte>> command = new(service, [start, .. additionalParameters], $"List of the tests from {start:X2}", null, d => OnBoardTestDecoder.DecodeList(start, d.Bytes));
            Dictionary<uint, EcuMessage[]> lists = await ReadTestAnswersAsync(command, ecus, isAsync, cancellationToken).ConfigureAwait(false);
            isComplete &= (ecus == null) || (lists.Count == ecus.Length);

            foreach ((uint ecu, EcuMessage[] answers) in lists)
            {
                ids.TryAdd(ecu, []);
                foreach (EcuMessage answer in answers)
                    ids[ecu].UnionWith(Decode<List<byte>>(answer, command, command, default, _logger).Value);
            }
        }

        foreach (byte id in ids.Values.SelectMany(x => x).Where(x => x % PidsPerBlock != 0).Distinct().Order())
        {
            uint[] ecus = GetEcus(id);
            ObdCommand<OnBoardTestResult[]> command = createCommand(id);
            Dictionary<uint, EcuMessage[]> tests = await ReadTestAnswersAsync(command, ecus, isAsync, cancellationToken).ConfigureAwait(false);
            isComplete &= tests.Count == ecus.Length;

            foreach ((uint ecu, EcuMessage[] answers) in tests)
                results.AddRange(OnBoardTestDecoder.Merge(answers.SelectMany(x => Decode<OnBoardTestResult[]>(x, command, command, default, _logger).Value))
                                                   .Select(x => new Reading<OnBoardTestResult>(x, ecu)));
        }

        return isComplete;

        uint[] GetEcus(byte id) => [.. ids.Where(x => x.Value.Contains(id)).Select(x => x.Key)];
    }

    // Tries twice if an answer is damaged, or if one of the given ECUs is missing. Without them, every ECU that answers is accepted, but at least one has to.
    // Older cars can send several messages for one request.
    private async ValueTask<Dictionary<uint, EcuMessage[]>> ReadTestAnswersAsync(ObdCommand command, uint[]? ecus, bool isAsync, CancellationToken cancellationToken)
    {
        Dictionary<uint, EcuMessage[]> result = [];
        for (int i = 0; (i < 2) && (ecus == null ? result.Count == 0 : result.Count < ecus.Length); i++)
        {
            await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
            try
            {
                ObdResponse response = await ExecuteAsync(command, isAsync, cancellationToken).ConfigureAwait(false);

                // If it is known which ECUs have to answer, one that refuses can't be overlooked.
                bool hasToBeComplete = (ecus == null) || (response.Error != null);
                foreach (IGrouping<uint, EcuMessage> answers in GetAnswers(response, command, hasToBeComplete).GroupBy(x => x.Ecu))
                    if (ecus?.Contains(answers.Key) != false)
                        result.TryAdd(answers.Key, [.. answers]);
            }
            catch (ObdException exception) when (((ecus != null) && IsNotAvailable(exception))
                                              || ((i == 0) && (exception.Error is ObdError.DataError or ObdError.BufferFull or ObdError.UnknownCommand or ObdError.UnexpectedResponse or ObdError.Rejected)))
            {
                // Could have been a bad moment, for example because an ECU was busy.
            }
            finally
            {
                _turn.Exit();
            }
        }

        return result;
    }

    #endregion
}