using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.ConsoleSample;
using OBD.NET.Serial;
using OBD.NET.Tcp;
using OBD.NET.Units;
using OBD.NET.Values;

// Reads everything the car supports once and then shows some live values.
// With --send it only sends the given commands and shows the answers. Everything else is read-only. The log contains the unchanged data of the car, so look through it before you share it.

// Not every console shows characters such as the degree sign otherwise.
Console.OutputEncoding = Encoding.UTF8;

string? portName = null;
string? wifiAddress = null;
string? bluetoothAddress = null;
string? bleName = null;
string? logFile = null;
int baudRate = 38400;
List<string> commands = [];
for (int i = 0; i < args.Length; i++)
{
    if ((args[i] == "--log") && (i + 1 < args.Length))
        logFile = args[++i];
    else if ((args[i] == "--send") && (i + 1 < args.Length))
        commands.Add(args[++i]);
    else if ((args[i] == "--wifi") && (i + 1 < args.Length))
        wifiAddress = args[++i];
    else if ((args[i] == "--bluetooth") && (i + 1 < args.Length))
        bluetoothAddress = args[++i];
    else if ((args[i] == "--ble") && (i + 1 < args.Length))
        bleName = args[++i];
    else if ((args[i] == "--baud") && (i + 1 < args.Length) && int.TryParse(args[i + 1], out baudRate) && (baudRate > 0))
        i++;
    else if ((portName == null) && !args[i].StartsWith('-'))
        portName = args[i];
    else
        return ShowUsage();
}

// Only one of them can be used.
if (new[] { portName, wifiAddress, bluetoothAddress, bleName }.Count(x => x != null) != 1)
    return ShowUsage();

ObdConnection? connection;
try
{
    if (portName != null)
        connection = new SerialConnection(portName, baudRate);
    else if (wifiAddress != null)
        connection = new TcpConnection(wifiAddress);
    else if (bluetoothAddress != null)
        connection = new BluetoothConnection(bluetoothAddress);
    else
        connection = await FindBleDevice(bleName!);

    if (connection == null)
        return 1;
}
catch (Exception exception) when (exception is SocketException or PlatformNotSupportedException)
{
    Console.WriteLine(exception.Message);
    return 1;
}
catch (ArgumentException exception)
{
    Console.WriteLine(exception.Message);
    return ShowUsage();
}

using CancellationTokenSource stop = new();
Console.CancelKeyPress += (_, e) =>
{
    // Closes the connection properly instead of ending the process.
    e.Cancel = true;
    stop.Cancel();
};

try
{
    using FileLogger? logger = logFile == null ? null : new FileLogger(logFile);

    Console.WriteLine($"Connecting to {connection.Name}. This can take a while. Press Ctrl+C to stop.");
    await using ObdClient client = await ObdClient.ConnectAsync(connection, new ObdClientOptions { Logger = logger, AllowUnrestrictedCommands = commands.Count > 0 }, stop.Token);
    Console.WriteLine($"Connected. The protocol is {client.Protocol}.");
    if (commands.Count > 0)
    {
        await SendCommands(client, commands, stop.Token);
        return 0;
    }

    await ShowAdapter(client, stop.Token);

    IReadOnlyList<Pid> pids = await client.GetSupportedPidsAsync(stop.Token);
    await ShowAllValues(client, pids, stop.Token);
    await ShowVehicleInformation(client, stop.Token);
    await ShowSoftwareVersion(client, stop.Token);
    await ShowTroubleCodes(client, stop.Token);
    await ShowFreezeFrames(client, stop.Token);
    await ShowTestResults(client, stop.Token);
    await ShowCanMessages(client, stop.Token);
    await ShowLiveValues(client, pids, stop.Token);
    return 0;
}
catch (OperationCanceledException)
{
    Console.WriteLine();
    Console.WriteLine("Stopped.");
    return 0;
}
catch (Exception exception) when (exception is ObdException or IOException or SocketException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
{
    Console.WriteLine();
    Console.WriteLine($"Failed: {exception.Message}");
    return 1;
}

static int ShowUsage()
{
    Console.WriteLine("Usage: OBD.NET.ConsoleSample <port> [--baud <speed>] [--log <file>] [--send <command>]...");
    Console.WriteLine("       OBD.NET.ConsoleSample --wifi <address> [--log <file>] [--send <command>]...");
    Console.WriteLine("       OBD.NET.ConsoleSample --bluetooth <address> [--log <file>] [--send <command>]...");
    Console.WriteLine("       OBD.NET.ConsoleSample --ble <name or address> [--log <file>] [--send <command>]...");
    Console.WriteLine("  --wifi       Uses a WiFi adapter. Its address usually is 192.168.0.10.");
    Console.WriteLine("  --bluetooth  Uses a paired Bluetooth adapter without a serial port. Only on Windows and Linux.");
    Console.WriteLine("  --ble        Uses an adapter with Bluetooth Low Energy. A part of its name is enough. Only on Windows, and experimental.");
    Console.WriteLine("  --send       Sends a raw command, for example ATRV or 0105, without any protection. Can be used several times.");
    Console.WriteLine();

    string[] ports = [.. SerialPort.GetPortNames().Distinct().Order()];
    Console.WriteLine(ports.Length == 0 ? "This computer has no serial ports." : $"Ports of this computer: {string.Join(", ", ports)}");

    if (OperatingSystem.IsWindows())
    {
        IReadOnlyList<BluetoothConnection> devices = BluetoothConnection.GetPairedDevices();
        Console.WriteLine(devices.Count == 0 ? "No Bluetooth devices are paired, or Bluetooth is turned off." : "Paired Bluetooth devices:");
        foreach (BluetoothConnection device in devices)
            Console.WriteLine($"  {device.Address}  {device.Name}");
    }
    else if (OperatingSystem.IsLinux())
    {
        Console.WriteLine("The command 'bluetoothctl devices' lists the Bluetooth devices.");
    }

    return 1;
}

// Shows what is there if nothing fits.
static async Task<BleConnection?> FindBleDevice(string name)
{
    Console.WriteLine("Searching for Bluetooth devices.");
    IReadOnlyList<BleConnection> devices = await BleConnection.FindDevicesAsync(TimeSpan.FromSeconds(5));
    BleConnection? found = devices.FirstOrDefault(x => x.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || x.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
    if (found != null)
        return found;

    Console.WriteLine(devices.Count == 0 ? "No devices were found." : $"'{name}' was not found. These devices are nearby:");
    foreach (BleConnection device in devices)
        Console.WriteLine($"  {device.Id}  {device.Name}");

    return null;
}

// Nothing checks what these commands do, so the client has to be created with AllowUnrestrictedCommands.
static async Task SendCommands(ObdClient client, IReadOnlyList<string> commands, CancellationToken cancellationToken)
{
    foreach (string command in commands)
    {
        Console.WriteLine($"> {command}");
        Console.WriteLine(await client.SendRawCommandAsync(command, cancellationToken: cancellationToken));
    }
}

// The adapter answers these itself. Many adapters don't really know the state of the ignition.
static async Task ShowAdapter(ObdClient client, CancellationToken cancellationToken)
{
    await ShowIfAvailable("Adapter", async () => FormatAdapter(await client.ReadAdapterInformationAsync(cancellationToken)));
    await ShowIfAvailable("Battery voltage", async () => $"{await client.ReadBatteryVoltageAsync(cancellationToken)}");
    await ShowIfAvailable("Ignition", async () => await client.ReadIgnitionStateAsync(cancellationToken) ? "on" : "off");
    Console.WriteLine();
}

static string FormatAdapter(AdapterInformation adapter)
    => $"{adapter.Model} {adapter.HardwareVersion ?? "(unknown hardware version)"}, chip {adapter.Chip}, firmware {adapter.FirmwareVersion ?? "unknown"}, compatible with {adapter.CompatibleWith}";

static async Task ShowIfAvailable(string name, Func<Task<string>> read)
{
    string text;
    try
    {
        text = await read();
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        text = exception.Error == ObdError.UnknownCommand ? "not supported" : $"failed ({exception.Error})";
    }

    Console.WriteLine($"{name}: {text}");
}

// The PIDs are only known at runtime here, so the values are objects.
static async Task ShowAllValues(ObdClient client, IReadOnlyList<Pid> pids, CancellationToken cancellationToken)
{
    Console.WriteLine($"The car supports {pids.Count} PIDs:");
    foreach (Pid pid in pids)
        Console.WriteLine($"  {pid.Id:X2}  {pid.Name}: {await ReadValue(client, pid, cancellationToken)}");

    Console.WriteLine();
}

// The vehicle identification number is left out on purpose, so that it doesn't end up in the log. An app can read it with client.ReadVinAsync().
static async Task ShowVehicleInformation(ObdClient client, CancellationToken cancellationToken)
{
    await ShowForAllEcus(client, VehicleInformation.EcuName, x => x, cancellationToken);
    await ShowForAllEcus(client, VehicleInformation.CalibrationIds, x => string.Join(", ", x), cancellationToken);
    await ShowForAllEcus(client, VehicleInformation.CalibrationVerificationNumbers, x => string.Join(", ", x.Select(y => $"{y:X8}")), cancellationToken);
    await ShowForAllEcus(client, VehicleInformation.GasolineInUsePerformance, FormatPerformance, cancellationToken);
    await ShowForAllEcus(client, VehicleInformation.DieselInUsePerformance, FormatPerformance, cancellationToken);
    Console.WriteLine();
}

static async Task ShowForAllEcus<T>(ObdClient client, ObdCommand<T> command, Func<T, string> format, CancellationToken cancellationToken)
{
    string text;
    try
    {
        IReadOnlyList<Reading<T>> readings = await client.QueryAllAsync(command, cancellationToken);
        text = string.Join("; ", readings.Select(x => $"{format(x.Value)} (ECU {x.Ecu:X})"));
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        text = exception.Error is ObdError.NoData or ObdError.Rejected ? "not supported" : $"failed ({exception.Error})";
    }

    Console.WriteLine($"{command.Name}: {text}");
}

static string FormatPerformance(InUsePerformance performance)
    => $"{performance.IgnitionCount} starts, {string.Join(", ", performance.Monitors.Where(x => x.ConditionsCount > 0).Select(x => $"{x.Monitor} {x.CompletionCount}/{x.ConditionsCount}"))}";

// An example for data the manufacturer defines. Most of it needs the documentation of the car, but many cars use the number F189 for the software version.
// Here only the engine is asked. Its address depends on the protocol.
static async Task ShowSoftwareVersion(ObdClient client, CancellationToken cancellationToken)
{
    EcuAddress engine = new(client.Protocol is ObdProtocol.Can29Bit500K or ObdProtocol.Can29Bit250K ? 0x18DA10F1U : 0x7E0U);
    ObdCommand<string> softwareVersion = new(0x22, [0xF1, 0x89], "Software version of the engine", null, d => FormatText(d.Bytes), engine);
    await ShowForAllEcus(client, softwareVersion, x => x, cancellationToken);
    Console.WriteLine();
}

// Usually this is text, but nobody guarantees it.
static string FormatText(ReadOnlySpan<byte> bytes)
{
    ReadOnlySpan<byte> text = bytes.TrimEnd((byte)0).TrimEnd((byte)' ');
    return text.ContainsAnyExceptInRange((byte)' ', (byte)'~') ? Convert.ToHexString(bytes) : Encoding.ASCII.GetString(text);
}

static async Task ShowTroubleCodes(ObdClient client, CancellationToken cancellationToken)
{
    foreach (TroubleCodeKind kind in Enum.GetValues<TroubleCodeKind>())
    {
        string text;
        try
        {
            IReadOnlyList<Reading<TroubleCode>> codes = await client.ReadTroubleCodesAsync(kind, cancellationToken);
            text = codes.Count == 0 ? "none" : string.Join(", ", codes.Select(x => $"{x.Value} (ECU {x.Ecu:X})"));
        }
        catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
        {
            text = exception.Error == ObdError.NoData ? "no answer" : $"failed ({exception.Error})";
        }

        Console.WriteLine($"{kind} trouble codes: {text}");
    }

    Console.WriteLine();
}

// The values the car has saved when it has detected a problem.
static async Task ShowFreezeFrames(ObdClient client, CancellationToken cancellationToken)
{
    try
    {
        IReadOnlyList<FreezeFrame> frames = await client.ReadFreezeFramesAsync(cancellationToken);
        if (frames.Count == 0)
            Console.WriteLine("Freeze frames: none");

        foreach (FreezeFrame frame in frames)
        {
            Console.WriteLine($"Freeze frame of {frame.TroubleCode} (ECU {frame.Ecu:X}):");
            foreach (Pid pid in frame.Pids)
                Console.WriteLine($"  {pid.Id:X2}  {pid.Name}: {ReadSavedValue(frame, pid)}");
        }
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        Console.WriteLine($"Freeze frames: {(exception.Error is ObdError.NoData or ObdError.Rejected ? "not supported" : $"failed ({exception.Error})")}");
    }

    Console.WriteLine();
}

static string ReadSavedValue(FreezeFrame frame, Pid pid)
{
    try
    {
        return frame.TryGet(pid, out object? value) ? Format(value) : "no answer";
    }
    catch (ObdException exception)
    {
        return $"failed ({exception.Error})";
    }
}

// The latest results of the tests the car uses to check its own emission control.
static async Task ShowTestResults(ObdClient client, CancellationToken cancellationToken)
{
    try
    {
        IReadOnlyList<Reading<OnBoardTestResult>> results = await client.ReadTestResultsAsync(cancellationToken);
        Console.WriteLine($"On-board tests: {results.Count}");
        foreach (Reading<OnBoardTestResult> result in results)
            Console.WriteLine($"  {result.Value} (ECU {result.Ecu:X})");
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        Console.WriteLine($"On-board tests: {(exception.Error is ObdError.NoData or ObdError.Rejected ? "not supported" : $"failed ({exception.Error})")}");
    }

    Console.WriteLine();
}

// Listens for a moment to what the ECUs send to each other. Many cars don't show this at the diagnostic connector, and its meaning is only known to the manufacturer.
static async Task ShowCanMessages(ObdClient client, CancellationToken cancellationToken)
{
    if (client.Protocol < ObdProtocol.Can11Bit500K)
        return;

    int count = 0;
    int gapCount = 0;
    SortedDictionary<uint, CanFrame> lastFrames = [];
    using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        await foreach (CanFrame frame in client.MonitorCanAsync(cancellationToken: timeout.Token))
        {
            count++;
            gapCount += frame.FollowsGap ? 1 : 0;
            lastFrames[frame.Id] = frame;
        }
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        // The time is over.
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        Console.WriteLine($"Listening to the CAN bus failed ({exception.Error}).");
    }

    Console.WriteLine($"CAN messages in 3 seconds: {count} with {lastFrames.Count} different IDs, {gapCount} gaps");
    foreach (CanFrame frame in lastFrames.Values)
        Console.WriteLine($"  {frame}");

    Console.WriteLine();
}

// Here most of the PIDs are known, so the values have a type.
static async Task ShowLiveValues(ObdClient client, IReadOnlyList<Pid> pids, CancellationToken cancellationToken)
{
    Console.WriteLine("Live values, press Ctrl+C to stop:");

    Pid[] others = [.. new Pid[] { Pids.EngineCoolantTemperature, Pids.IntakeManifoldAbsolutePressure, Pids.MassAirFlow, Pids.TransmissionGear }.Intersect(pids)];

    // Without an interval the values are read as fast as possible.
    await foreach (ObdReadings readings in client.MonitorAsync([Pids.EngineSpeed, Pids.VehicleSpeed, .. others], cancellationToken: cancellationToken))
    {
        // The client recovers by itself, so it is fine to just continue.
        if (readings.Exception != null)
        {
            ShowLine(readings.Exception.Message);
            continue;
        }

        string engine = readings.TryGet(Pids.EngineSpeed, out Reading<RotationalSpeed> engineSpeed) ? $"{engineSpeed.Value.RevolutionsPerMinute:0} rpm" : "no answer";
        string speed = readings.TryGet(Pids.VehicleSpeed, out Reading<Speed> vehicleSpeed) ? $"{vehicleSpeed.Value.KilometersPerHour:0} km/h" : "no answer";
        string line = $"{engine} | {speed}";
        foreach (Pid pid in others)
            line += $" | {(readings.TryGet(pid, out Reading<object?> reading) ? Format(reading.Value) : "no answer")}";

        ShowLine(line);
    }
}

static async Task<string> ReadValue(ObdClient client, Pid pid, CancellationToken cancellationToken)
{
    try
    {
        Reading<object?>? reading = await client.TryQueryAsync(pid, cancellationToken);
        return reading.HasValue ? Format(reading.Value.Value) : "no answer";
    }
    catch (ObdException exception) when (exception.Error != ObdError.ConnectionLost)
    {
        return $"failed ({exception.Error})";
    }
}

static string Format(object? value) => value switch
{
    null => "not available",
    // Values the library doesn't know.
    IEnumerable<byte> bytes => Convert.ToHexString([.. bytes]),
    IEnumerable values => string.Join(", ", values.Cast<object?>().Select(Format)),
    _ => value.ToString() ?? ""
};

// Replaces the last line, except if the output goes to a file.
static void ShowLine(string text)
{
    if (Console.IsOutputRedirected)
    {
        Console.WriteLine(text);
        return;
    }

    int width = Math.Max(Console.WindowWidth - 1, 1);
    Console.Write($"\r{(text.Length > width ? text[..width] : text.PadRight(width))}");
}