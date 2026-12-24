using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Protocol;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Constants

    private const string IdentificationCommand = "ATI";
    private const string FirmwareCommand = "STI";
    private const string DeviceCommand = "STDI";
    private const string VoltageCommand = "ATRV";
    private const string IgnitionCommand = "ATIGN";

    #endregion

    #region Methods - Adapter

    // The adapter answers these itself, so they also work if the car doesn't respond anymore.

    /// <summary>
    /// Reads the voltage of the car's battery and blocks until the adapter has answered.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The adapter measures it at its plug, so this also works after the ignition was turned off. <see cref="Pids.ControlModuleVoltage"/> is the voltage the car measures itself.
    /// </para>
    /// <para>
    /// The value usually has one decimal place and can be off by a few tenths of a volt, because not every adapter is calibrated.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The voltage.</returns>
    /// <exception cref="ObdException">There is no usable answer. The error is <see cref="ObdError.UnknownCommand"/> if the adapter can't measure the voltage.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public Voltage ReadBatteryVoltage(CancellationToken cancellationToken = default) => GetResult(ReadBatteryVoltageAsync(false, cancellationToken));

    /// <summary>
    /// Reads the voltage of the car's battery without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadBatteryVoltage"/>
    public Task<Voltage> ReadBatteryVoltageAsync(CancellationToken cancellationToken = default) => ReadBatteryVoltageAsync(true, cancellationToken).AsTask();

    /// <summary>
    /// Reads whether the ignition is on and blocks until the adapter has answered.
    /// </summary>
    /// <remarks>
    /// Only use this if you know that your adapter supports it. It returns the state of a pin of the adapter's chip, which has to be connected to the ignition.
    /// Many adapters don't do this and always return the same value, or use the pin for something else.
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns><c>true</c> if the adapter reports that the ignition is on; otherwise, <c>false</c>.</returns>
    /// <exception cref="ObdException">There is no usable answer. The error is <see cref="ObdError.UnknownCommand"/> if the adapter doesn't know the command.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public bool ReadIgnitionState(CancellationToken cancellationToken = default) => GetResult(ReadIgnitionStateAsync(false, cancellationToken));

    /// <summary>
    /// Reads whether the ignition is on without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadIgnitionState"/>
    public Task<bool> ReadIgnitionStateAsync(CancellationToken cancellationToken = default) => ReadIgnitionStateAsync(true, cancellationToken).AsTask();

    /// <summary>
    /// Reads the model and the firmware of the adapter and blocks until it has answered.
    /// </summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The information. It contains nothing that identifies a single adapter, such as its serial number.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public AdapterInformation ReadAdapterInformation(CancellationToken cancellationToken = default) => GetResult(ReadAdapterInformationAsync(false, cancellationToken));

    /// <summary>
    /// Reads the model and the firmware of the adapter without blocking.
    /// </summary>
    /// <inheritdoc cref="ReadAdapterInformation"/>
    public Task<AdapterInformation> ReadAdapterInformationAsync(CancellationToken cancellationToken = default) => ReadAdapterInformationAsync(true, cancellationToken).AsTask();

    private ValueTask<Voltage> ReadBatteryVoltageAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadBatteryVoltage), Stopwatch.GetTimestamp(), RequestValueAsync(VoltageCommand, ParseVoltage, isAsync, cancellationToken));

    private ValueTask<bool> ReadIgnitionStateAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadIgnitionState), Stopwatch.GetTimestamp(), RequestValueAsync(IgnitionCommand, ParseIgnitionState, isAsync, cancellationToken));

    private ValueTask<AdapterInformation> ReadAdapterInformationAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadAdapterInformation), Stopwatch.GetTimestamp(), RequestAdapterInformationAsync(isAsync, cancellationToken));

    private async ValueTask<T> RequestValueAsync<T>(string command, Func<string, T?> parse, bool isAsync, CancellationToken cancellationToken) where T : struct
    {
        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            string text = await ReadTextAsync(command, isAsync, cancellationToken).ConfigureAwait(false) ?? throw CreateUnknownCommandException(command, "?"u8.ToArray());
            if (parse(text) is T value)
                return value;

            // Could be something else the adapter has sent.
            _session.RequireSynchronization();
            throw new ObdException(ObdError.UnexpectedResponse, $"The answer to the command '{command}' can't be understood.", text);
        }
        finally
        {
            _turn.Exit();
        }
    }

    private async ValueTask<AdapterInformation> RequestAdapterInformationAsync(bool isAsync, CancellationToken cancellationToken)
    {
        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            string identification = await ReadTextAsync(IdentificationCommand, isAsync, cancellationToken).ConfigureAwait(false)
                                 ?? throw CreateUnknownCommandException(IdentificationCommand, "?"u8.ToArray());

            // Only adapters with a chip of the STN family know these. They pretend to be an ELM327 otherwise.
            string? firmware = await ReadTextAsync(FirmwareCommand, isAsync, cancellationToken).ConfigureAwait(false);
            string? device = firmware == null ? null : await ReadTextAsync(DeviceCommand, isAsync, cancellationToken).ConfigureAwait(false);
            return AdapterInformation.Create(identification, firmware, device);
        }
        finally
        {
            _turn.Exit();
        }
    }

    // Returns null if the adapter doesn't know the command. This never connects to the car, so it also works while the ignition is off.
    private async ValueTask<string?> ReadTextAsync(string command, bool isAsync, CancellationToken cancellationToken)
    {
        for (int i = 0; i < 2; i++)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            ReadOnlyMemory<byte> answer = await SendAsync(Encoding.ASCII.GetBytes(command), SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);

            // The answer doesn't depend on any settings, so it is fine. Only the next request to the car needs them again.
            if (_canDetectRestart && _session.HasEchoed && !_needsSetup)
                ReportRestart();

            string text = Encoding.Latin1.GetString(answer.Span);
            bool isIdentification = command == IdentificationCommand;
            if (isIdentification || (ResponseParser.ParseCan(answer).Error != ObdError.AdapterReset))
            {
                // The startup banner contains the same text as the identification, but starts with empty lines. In this case the real answer is still missing.
                if (isIdentification && text.StartsWith('\r'))
                    _session.RequireSynchronization();

                text = GetFirstLine(text);
                if (text.Length > 0)
                    return text == "?" ? null : text;

                throw new ObdException(ObdError.UnexpectedResponse, $"The answer to the command '{command}' is empty.");
            }

            ReportRestart();
            _session.RequireSynchronization();
        }

        throw CreateRestartException();
    }

    private static string GetFirstLine(string text)
    {
        text = text.Trim('\r', '\n', ' ');
        int end = text.AsSpan().IndexOfAny('\r', '\n');
        return end < 0 ? text : text[..end].TrimEnd();
    }

    private static Voltage? ParseVoltage(string text)
        => double.TryParse(text.AsSpan().TrimEnd("Vv "), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double volts) ? Voltage.FromVolts(volts) : null;

    private static bool? ParseIgnitionState(string text) => text switch
    {
        "ON" => true,
        "OFF" => false,
        _ => null
    };

    #endregion
}