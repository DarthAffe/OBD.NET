# OBD.NET
A .NET library to read OBD-II data from a car through an ELM327- or STN-based adapter.

> Version 2.0 is a complete rewrite and still in development. It was not tested with a real car yet, and its packages are not published. The latest release is [1.3.0](https://www.nuget.org/packages/OBD.NET/1.3.0).

- **Live data:** about 160 values such as speed, engine speed and temperatures, as types with units
- **Diagnostics:** trouble codes, check-engine light, readiness, freeze frames, on-board test results and VIN
- **Sync and async:** every method exists in both ways
- **Connections:** USB and other serial ports, WiFi, Bluetooth and Bluetooth Low Energy, or your own
- **Read-only by default:** everything that could change something in the car has to be turned on first
- **Few dependencies:** nothing apart from packages by Microsoft

## Packages
All packages need .NET 10 or newer. Install the ones for your kind of adapter, they include `OBD.NET`.

| Package | Connection | Systems |
| --- | --- | --- |
| `OBD.NET` | None, only the library itself | All |
| `OBD.NET.Serial` | `SerialConnection`: USB adapters, and paired Bluetooth adapters that have a serial port | Windows, Linux, macOS |
| `OBD.NET.Tcp` | `TcpConnection`: WiFi adapters | All |
| `OBD.NET.Bluetooth` | `BluetoothConnection`: paired adapters with classic Bluetooth | Windows, Linux, Android |
| | `BleConnection`: adapters with Bluetooth Low Energy (experimental) | Windows, Android, iOS, macOS |
| `OBD.NET.Simulation` | `SimulatedAdapter` and `NetworkAdapter`: no hardware, to [try your app without a car](#testing-without-a-car) | All |

## Quick start
Plug in the adapter and turn on the ignition. This reads the speed through a serial port:

```csharp
using OBD.NET;
using OBD.NET.Commands;
using OBD.NET.Serial;
using OBD.NET.Units;

using ObdClient client = ObdClient.Connect(new SerialConnection("COM3"));

Speed speed = client.Query(Pids.VehicleSpeed).Value;
Console.WriteLine($"{speed.KilometersPerHour:0} km/h or {speed.MilesPerHour:0} mph");
```

The same without blocking:

```csharp
await using ObdClient client = await ObdClient.ConnectAsync(new SerialConnection("COM3"));

Speed speed = (await client.QueryAsync(Pids.VehicleSpeed)).Value;
Console.WriteLine(speed);
```

The other examples only show one of the two. For the other one, add or remove `Async`.

The [console sample](samples/OBD.NET.ConsoleSample/Program.cs) reads everything a car offers, and the [Android sample](samples/OBD.NET.AndroidSample/MainActivity.cs) shows live values on a phone.

```
dotnet run --project samples/OBD.NET.ConsoleSample -- COM3
```

## Connections
```csharp
ObdConnection usb = new SerialConnection("/dev/ttyUSB0", 115200);          // the default speed is 38400
ObdConnection wifi = new TcpConnection("192.168.0.10");                    // the default port is 35000
ObdConnection bluetooth = new BluetoothConnection("00:04:3E:12:34:56");
```

- **Serial:** `SerialPort.GetPortNames()` lists the ports. If the adapter doesn't answer, the speed may be wrong. Common ones are 38400 and 115200.
- **WiFi:** the device has to be in the network of the adapter.
- **Bluetooth:** pair the adapter first. `BluetoothConnection.GetPairedDevices()` lists the paired ones on Windows and Android.
- **Android, iOS and macOS:** the app has to declare why it needs Bluetooth, and on Android also ask for the permission. The docs of `BluetoothConnection` and `BleConnection` list everything.

Bluetooth Low Energy was never tried with a real adapter. The compiler therefore reports `OBDNET001` until you turn it off:

```csharp
#pragma warning disable OBDNET001
IReadOnlyList<BleConnection> devices = await BleConnection.FindDevicesAsync(TimeSpan.FromSeconds(5));
await using ObdClient client = await ObdClient.ConnectAsync(devices.First(x => x.Name.Contains("OBD")));
```

On Windows this needs an app that targets `net10.0-windows10.0.19041.0` or newer.

## Reading values
Not every car supports every value. `Query` throws an exception if there is no answer, `TryQuery` returns `false`:

```csharp
if (client.TryQuery(Pids.EngineOilTemperature, out Reading<Temperature> oil))
    Console.WriteLine($"{oil.Value.Celsius} °C");
```

Several values at once are much faster with `QueryMany`, because newer cars (CAN) answer up to six of them together:

```csharp
ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature]);
if (readings.TryGet(Pids.EngineSpeed, out Reading<RotationalSpeed> engineSpeed))
    Console.WriteLine($"{engineSpeed.Value.RevolutionsPerMinute} rpm");
```

You can also choose the values while the app is running. This shows everything the car supports:

```csharp
foreach (Pid pid in client.GetSupportedPids())
    if (client.TryQuery(pid, out Reading<object?> reading))
        Console.WriteLine($"{pid.Name}: {reading.Value}");
```

This includes PIDs the library doesn't know. Their value is a list of the received bytes.

A car has several ECUs, for example for the engine and the transmission. `Query` returns the answer of the first one, which usually is the engine. `QueryAll` returns the answers of all of them, and `Reading.Ecu` tells which one it was.

`QueryMany` can also ask a single ECU. This is faster if you also read [own commands](#own-pids-and-commands) from the same ECU, because the adapter doesn't have to change the address each time:

```csharp
EcuAddress engine = new(0x7E0);                                                 // depends on the car
ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.VehicleSpeed], engine);
```

Some ECUs only answer standard requests to all ECUs. The library notices this and asks everyone instead, so you still get the values, but not faster.

## Live values
`MonitorAsync` reads values again and again:

```csharp
await foreach (ObdReadings readings in client.MonitorAsync([Pids.EngineSpeed, Pids.VehicleSpeed], TimeSpan.FromMilliseconds(500), cancellationToken))
    if (readings.TryGet(Pids.VehicleSpeed, out Reading<Speed> speed))
        Console.WriteLine(speed.Value);
```

`ObdMonitor` does the same with an event, for apps that are not asynchronous:

```csharp
using ObdMonitor monitor = new(client, [Pids.EngineSpeed, Pids.VehicleSpeed], TimeSpan.FromMilliseconds(500));
monitor.Updated += (_, readings) =>
{
    if (readings.TryGet(Pids.VehicleSpeed, out Reading<Speed> speed))
        Console.WriteLine(speed.Value);
};
monitor.Start();
```

The event is raised on a thread of the monitor, so apps with a user interface have to switch to the UI thread. Without an interval, both read as fast as possible. Other queries still work in the meantime. As with `QueryMany`, both can also ask a single ECU.

Not everything changes at the same speed. Use one monitor for each interval, they share the client:

```csharp
using ObdMonitor fast = new(client, [Pids.EngineSpeed, Pids.VehicleSpeed]);
using ObdMonitor slow = new(client, [Pids.EngineCoolantTemperature, Pids.IntakeAirTemperature], TimeSpan.FromSeconds(5));
```

## Diagnostics
```csharp
foreach (Reading<MonitorStatus> ecu in client.QueryAll(Pids.MonitorStatus))
    Console.WriteLine($"Check-engine light: {ecu.Value.MilOn}, not ready: {ecu.Value.Incomplete}");

foreach (Reading<TroubleCode> code in client.ReadTroubleCodes())                // also Pending and Permanent
    Console.WriteLine(code.Value);                                              // for example P0301

foreach (FreezeFrame frame in client.ReadFreezeFrames())                        // saved when the problem was detected
    if (frame.TryGet(Pids.EngineSpeed, out RotationalSpeed engineSpeed))
        Console.WriteLine($"{frame.TroubleCode} at {engineSpeed}");

foreach (Reading<OnBoardTestResult> test in client.ReadTestResults())
    Console.WriteLine(test.Value);

string vin = client.ReadVin();
Voltage battery = client.ReadBatteryVoltage();
AdapterInformation adapter = client.ReadAdapterInformation();
```

- `VehicleInformation` contains more commands for `Query` and `QueryAll`, for example the names of the ECUs.
- `MonitorCan` listens to the messages on the CAN bus without sending anything.
- The library has no descriptions for trouble codes, because the official list is protected by copyright.

## Changing something in the car
By default the client refuses everything that is not known to only read data. Two options turn that off:

| Option | Allows |
| --- | --- |
| `AllowClearTroubleCodes` | `ClearTroubleCodes`. This also erases the freeze frames and resets the readiness, and it can't be undone. |
| `AllowUnrestrictedCommands` | `SendRawCommand` and own commands with any service. **Nothing checks what they do.** They can move parts of the car, stop an ECU from working or change the adapter permanently. |

```csharp
ObdClientOptions options = new() { AllowClearTroubleCodes = true };
using ObdClient client = ObdClient.Connect(connection, options);

client.ClearTroubleCodes();
```

Ask the user first, and never do this while driving.

`ObdCommand.OnlyReads` tells if a command works without `AllowUnrestrictedCommands`. It needs no connection, so an app can check own commands while loading them from a file.

## Own PIDs and commands
A PID is a number, a name, the length of the answer and a function that reads the value. It works right away and doesn't have to be registered:

```csharp
public static class MyPids
{
    public static readonly Pid<Pressure> Sensor = new(0xE1, "My sensor", 2, d => Pressure.FromKilopascals(d.UInt16(0) / 10.0));
}
```

```csharp
Pressure pressure = client.Query(MyPids.Sensor).Value;
```

`GetSupportedPids` only knows it if it is part of the options. An own PID replaces the built-in one with the same number:

```csharp
ObdClientOptions options = new() { Pids = [.. Pids.All, MyPids.Sensor] };
```

Data that is defined by the manufacturer usually needs the service 22 (21 on some older cars) and the address of an ECU. Numbers, formulas and addresses are different for each car, these are only an example:

```csharp
ObdCommand<Temperature> transmission = new(0x22, [0x19, 0x40], "Transmission temperature", 1, d => Temperature.FromCelsius(d[0] - 40), new EcuAddress(0x7E1));
Temperature temperature = client.Query(transmission).Value;
```

## Own connections
Derive from `ObdConnection` and return a stream. The docs of `Open` describe what it has to do.

```csharp
public sealed class NetworkConnection(string host, int port) : ObdConnection
{
    public override string Name => $"{host}:{port}";

    protected override Stream Open() => new TcpClient(host, port).GetStream();
}
```

## Testing without a car
The package `OBD.NET.Simulation` contains an adapter and a car without hardware. You decide which PIDs the car supports, and which bytes it answers with:

```csharp
SimulatedAdapter adapter = new();
adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0C] = [0x1A, 0xF8], [0x0D] = [50] } });
adapter.Respond("03", "7E8 04 43 01 03 01");                                    // everything else: the lines of the adapter

using ObdClient client = ObdClient.Connect(adapter);
Console.WriteLine(client.Query(Pids.VehicleSpeed).Value);                       // 50 km/h
```

The values can change while the client is connected. An ECU can also have data of the manufacturer (service 22):

```csharp
adapter.Ecus[0].Values[0x0D] = [60];
adapter.Ecus[0].ManufacturerValues[0x1940] = [0x5A];
```

Without further settings everything is answered right away. To see how fast your app would be in a car, set `CommandDelay` and `WaitingTime` of the adapter, and `AnswerDelay` of the ECUs.

To try a whole app without changing it, make the adapter reachable through the network. Only programs on the same computer can connect:

```csharp
using NetworkAdapter network = new(adapter);

ObdConnection connection = new TcpConnection("127.0.0.1");                      // in the app
```

You can also see how your app handles problems:

```csharp
adapter.IsIgnitionOn = false;                                                   // every request fails with ObdError.UnableToConnect
adapter.Restart();                                                              // as if the engine was started, the client continues by itself
adapter.Disconnect();                                                           // the connection is lost, the app has to connect again
```

`Commands` tells what was sent to the adapter.

## Errors
If the adapter can't be reached, connecting fails with the exception of the system, for example an `IOException` or a `SocketException`. Everything else is an `ObdException` with the reason:

```csharp
try
{
    Console.WriteLine(client.Query(Pids.VehicleSpeed).Value);
}
catch (ObdException exception) when (exception.Error == ObdError.ConnectionLost)
{
    // This client can't be used anymore. Dispose it and connect again.
}
catch (ObdException exception)
{
    Console.WriteLine($"{exception.Error}: {exception.Message}");
}
```

The client recovers from everything except a lost connection by itself, so you can just try again. This includes an adapter that restarts because the engine was started.

If connecting fails with `UnableToConnect`, check the ignition. If the adapter doesn't find the protocol of the car, you can choose it with `ObdClientOptions.Protocol`.

## Logging and metrics
The client writes to any `ILogger`. This example needs the package `Microsoft.Extensions.Logging.Console`:

```csharp
using ILoggerFactory loggers = LoggerFactory.Create(x => x.AddConsole().SetMinimumLevel(LogLevel.Debug));
ObdClientOptions options = new() { Logger = loggers.CreateLogger("OBD.NET") };
```

`LogLevel.Trace` shows everything that is sent and received. This can include the VIN, so be careful with sharing it.

Tools such as `dotnet-counters` and OpenTelemetry can read how many operations there were, how long they took and which errors have occurred. The name of the meter is `OBD.NET`.

## Moving from 1.x
Nearly everything has a new name, but most of it has a direct replacement:

| 1.x | 2.0 |
| --- | --- |
| Package `OBD.NET` | `OBD.NET.Serial` |
| .NET 5, .NET 6 and .NET Framework 4.8 | .NET 10 or newer |
| `new ELM327(connection)` or `new STN1170(connection)`, then `Initialize()` | `ObdClient.Connect(connection)` |
| `SerialConnection.GetAvailablePorts()` | `SerialPort.GetPortNames()` |
| `RequestDataAsync<EngineRPM>()` | `QueryAsync(Pids.EngineSpeed)` |
| `RequestDataAsync(0x0C)` | `QueryAsync(pid)` with a PID from `GetSupportedPids()` or `Pids.All` |
| `RequestData<T>()` and `SubscribeDataReceived<T>(...)` | `MonitorAsync` or `ObdMonitor` |
| `DegreeCelsius`, `KilometrePerHour`, ... | `Temperature`, `Speed`, ... |
| Own classes for PIDs, `AddToPidCache<T>()` | `new Pid<T>(...)` |
| `ISerialConnection` | `ObdConnection` |
| `SendCommand(ATCommand)` | `SendRawCommand`, which has to be [allowed](#changing-something-in-the-car) |
| `IOBDLogger`, `RawDataReceived` | `ObdClientOptions.Logger` |

Please also note:

- **Missing values:** `RequestDataAsync` returned `null` if the car didn't answer. `QueryAsync` throws an `ObdException`, and `TryQueryAsync` returns `null`.
- **Units:** values are no longer converted to numbers automatically. Choose the unit instead, for example `speed.KilometersPerHour`.
- **Different results:** 1.x calculated some values wrong, for example those of the wide-range oxygen sensors (PIDs 24 to 2B and 34 to 3B) and the vapor pressure of the evaporative system (PIDs 32 and 54). Remove corrections your app has made for them.
- **License:** see below.

## License
OBD.NET is licensed under the [MIT License](LICENSE) starting with version 2.0. Versions up to 1.3.0 are licensed under GPL-2.0-only.
