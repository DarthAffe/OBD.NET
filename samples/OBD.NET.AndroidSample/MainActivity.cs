using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Microsoft.Extensions.Logging;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.ConsoleSample;

namespace OBD.NET.AndroidSample;

/// <summary>
/// Lists the paired Bluetooth devices, or the ones nearby that use Bluetooth Low Energy. Shows live values of the car after one of them was selected. This is read-only.
/// </summary>
/// <remarks>
/// Android may pause the app as soon as it is not visible anymore. An app that has to continue in the background needs a foreground service.
/// </remarks>
[Activity(MainLauncher = true, Exported = true, Theme = "@android:style/Theme.Material.NoActionBar", ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
public sealed partial class MainActivity : Activity
{
    #region Constants

    private const int PermissionRequest = 1;
    private const int SaveLogRequest = 2;
    private const int SearchPermissionRequest = 3;

    private const long MaximumLogLength = 5 * 1024 * 1024;

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan SearchDuration = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    // Shared, because Android can create the activity again while the old one is still closing its connection.
    private static FileLogger? _logger;

    private IReadOnlyList<ObdConnection> _devices = [];
    private bool _hasSearched;

    // Only set while the app is searching or connected.
    private CancellationTokenSource? _stop;

    private TextView _status = null!;
    private TextView _values = null!;
    private ListView _deviceList = null!;
    private Button _search = null!;
    private Button _disconnect = null!;

    private string LogPath => Path.Combine(FilesDir!.AbsolutePath, "obd.log");

    #endregion

    #region Methods

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        CreateView();
        _logger ??= CreateLogger(LogPath);

        // Without this permission not even the names of the devices are available.
        if (OperatingSystem.IsAndroidVersionAtLeast(31) && !HasPermission())
            RequestPermissions([Manifest.Permission.BluetoothConnect, Manifest.Permission.BluetoothScan], PermissionRequest);
    }

    // Also called when the user returns from the settings or has answered the question for the permission.
    protected override void OnResume()
    {
        base.OnResume();

        // The devices that were found stay in the list.
        if ((_stop == null) && !_hasSearched)
            ShowDevices();
    }

    protected override void OnDestroy()
    {
        _stop?.Cancel();
        base.OnDestroy();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);

        if ((requestCode == SaveLogRequest) && (resultCode == Result.Ok) && (data?.Data is { } target))
            SaveLog(target);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);

        // If the user has refused it, searching fails and shows the reason.
        if (requestCode == SearchPermissionRequest)
            Search();
    }

    private static bool HasPermission()
        => !OperatingSystem.IsAndroidVersionAtLeast(31) || (Application.Context.CheckSelfPermission(Manifest.Permission.BluetoothConnect) == Permission.Granted);

    private void ShowDevices()
    {
        _devices = [];
        try
        {
            if (HasPermission())
            {
                _devices = BluetoothConnection.GetPairedDevices();
                _status.Text = _devices.Count == 0 ? "No Bluetooth devices are paired, or Bluetooth is turned off." : "Select the adapter:";
            }
            else
            {
                _status.Text = "This app needs the permission to use Bluetooth (\"Nearby devices\"). If Android doesn't ask for it anymore, allow it in the settings of the app.";
            }
        }
        catch (SocketException exception)
        {
            ShowError(exception);
        }

        ShowList();
    }

    private void ShowList()
        => _deviceList.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleListItem1, [.. _devices.Select(x => x switch
        {
            BluetoothConnection classic => $"{classic.Name}\n{classic.Address}",
            BleConnection ble => $"{ble.Name}\n{ble.Id} (Low Energy)",
            _ => x.Name
        })]);

    // Android 11 and older only ask for one of these permissions, and only if it is needed.
    private void StartSearch()
    {
        string[] permissions = OperatingSystem.IsAndroidVersionAtLeast(31)
                                   ? [Manifest.Permission.BluetoothConnect, Manifest.Permission.BluetoothScan]
                                   : [Manifest.Permission.AccessFineLocation, Manifest.Permission.AccessCoarseLocation];
        if (permissions.All(x => CheckSelfPermission(x) == Permission.Granted))
            Search();
        else
            RequestPermissions(permissions, SearchPermissionRequest);
    }

    private void Search()
        => Run(async cancellationToken =>
        {
            _status.Text = "Searching for devices with Bluetooth Low Energy.";
            IReadOnlyList<BleConnection> found = await BleConnection.FindDevicesAsync(SearchDuration, cancellationToken);

            // The paired devices stay at the end of the list.
            _devices = [.. found, .. _devices.OfType<BluetoothConnection>()];
            _hasSearched = true;
            _status.Text = found.Count == 0 ? "No devices with Bluetooth Low Energy were found." : "Select the adapter. The list can contain any other kind of device, too:";
            ShowList();
        });

    private void Connect(ObdConnection connection)
        => Run(async cancellationToken =>
        {
            _status.Text = $"Connecting to {connection.Name}. This can take a while.";
            await ShowCar(connection, cancellationToken);
        });

    private async void Run(Func<CancellationToken, Task> action)
    {
        // The last connection has to be closed completely, because an adapter only accepts one at a time.
        if (_stop != null)
            return;

        using CancellationTokenSource stop = new();
        _stop = stop;
        _deviceList.Enabled = false;
        _search.Enabled = false;
        _disconnect.Enabled = true;
        _values.Text = "";
        try
        {
            await action(stop.Token);
        }
        catch (System.OperationCanceledException)
        {
            _status.Text = "Stopped. Select an adapter to connect to it:";
        }
        catch (Exception exception)
        {
            // A real app would only catch the expected ones. This one is for testing, so it shows everything.
            ShowError(exception);
        }
        finally
        {
            _stop = null;
            _deviceList.Enabled = true;
            _search.Enabled = true;
            _disconnect.Enabled = false;
        }
    }

    // All of this runs on the main thread, but nothing blocks it.
    private async Task ShowCar(ObdConnection connection, CancellationToken cancellationToken)
    {
        await using ObdClient client = await ObdClient.ConnectAsync(connection, new ObdClientOptions { Logger = _logger }, cancellationToken);

        _status.Text = $"Connected to {connection.Name}. The protocol is {client.Protocol}.";

        IReadOnlyList<Pid> supported = await client.GetSupportedPidsAsync(cancellationToken);
        Pid[] pids = [.. new Pid[] { Pids.EngineSpeed, Pids.VehicleSpeed, Pids.EngineCoolantTemperature, Pids.IntakeManifoldAbsolutePressure, Pids.MassAirFlow, Pids.ControlModuleVoltage }.Intersect(supported)];
        if (pids.Length == 0)
        {
            _status.Text = $"The car supports {supported.Count} PIDs, but none of the ones this app shows.";
            return;
        }

        int count = 0;
        await foreach (ObdReadings readings in client.MonitorAsync(pids, Interval, cancellationToken))
        {
            count++;

            // The client recovers by itself, so it is fine to just continue.
            _values.Text = readings.Exception?.Message ?? string.Join('\n', pids.Select(x => $"{x.Name}: {Format(readings, x)}").Append($"\nUpdate {count}"));
        }
    }

    private static string Format(ObdReadings readings, Pid pid)
        => readings.TryGet(pid, out Reading<object?> reading) ? $"{reading.Value}" : "no answer";

    private void ShowError(Exception exception)
    {
        _status.Text = exception is SocketException socketException ? $"Failed ({socketException.SocketErrorCode}): {exception.Message}" : $"Failed: {exception.Message}";

        if (_logger != null)
            LogError(_logger, exception);
    }

    [LoggerMessage(LogLevel.Error, "The sample has failed.")]
    private static partial void LogError(ILogger logger, Exception exception);

    // The log contains the unchanged data of the car, so look through it before you share it.
    private static FileLogger CreateLogger(string path)
    {
        // The earlier runs are kept, in case the app has crashed.
        if (File.Exists(path) && (new FileInfo(path).Length > MaximumLogLength))
            File.Delete(path);

        return new FileLogger(path);
    }

    // The user selects where to save it, so this needs no permission.
    private void SelectLogTarget()
    {
        using Intent intent = new(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("text/plain");
        intent.PutExtra(Intent.ExtraTitle, "obd-log.txt");
        StartActivityForResult(intent, SaveLogRequest);
    }

    private void SaveLog(Android.Net.Uri target)
    {
        try
        {
            // The logger still has the file open.
            using FileStream log = new(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using Stream file = ContentResolver!.OpenOutputStream(target, "wt") ?? throw new IOException("The file can't be opened.");
            log.CopyTo(file);
            Toast.MakeText(this, "The log was saved.", ToastLength.Short)!.Show();
        }
        catch (Exception exception) when (exception is IOException or Java.IO.IOException)
        {
            Toast.MakeText(this, $"The log can't be saved: {exception.Message}", ToastLength.Long)!.Show();
        }
    }

    private void CreateView()
    {
        int margin = (int)(16 * Resources!.DisplayMetrics!.Density);

        _status = new TextView(this) { TextSize = 16 };
        _values = new TextView(this) { TextSize = 20 };

        _deviceList = new ListView(this);
        _deviceList.ItemClick += (_, e) => Connect(_devices[e.Position]);

        _search = new Button(this) { Text = "Search (Low Energy)" };
        _search.Click += (_, _) => StartSearch();

        _disconnect = new Button(this) { Text = "Stop", Enabled = false };
        _disconnect.Click += (_, _) => _stop?.Cancel();

        Button saveLog = new(this) { Text = "Save log" };
        saveLog.Click += (_, _) => SelectLogTarget();

        LinearLayout content = new(this) { Orientation = Orientation.Vertical };
        content.SetPadding(margin, margin, margin, margin);
        content.AddView(_status);
        content.AddView(_deviceList, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        content.AddView(_values, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        content.AddView(_search);
        content.AddView(_disconnect);
        content.AddView(saveLog);

        // Keeps the content away from the system bars. This replaces the padding, so it needs a view of its own.
        FrameLayout root = new(this);
        root.SetFitsSystemWindows(true);
        root.AddView(content);
        SetContentView(root);
    }

    #endregion
}