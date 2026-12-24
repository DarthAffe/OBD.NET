using System;
using System.Collections.Generic;
using System.Linq;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Collects what the devices nearby send about themselves. This part is the same on all systems.
/// </summary>
internal sealed class BleScan
{
    #region Properties & Fields

    private readonly Dictionary<string, FoundDevice> _devices = [];

    #endregion

    #region Methods

    /// <summary>
    /// Adds something that was received. A device sends its data again and again, and often not all of it at once.
    /// </summary>
    public void Add(string id, string? name, IEnumerable<Guid> services, int signalStrength)
    {
        bool isAdapter = services.Any(x => BleSerialProfile.Known.Any(y => y.Service == x));

        lock (_devices)
        {
            if (!_devices.TryGetValue(id, out FoundDevice? device))
                _devices.Add(id, device = new FoundDevice());

            if (!string.IsNullOrWhiteSpace(name))
                device.Name = name;

            device.IsAdapter |= isAdapter;
            device.SignalStrength = signalStrength;
        }
    }

    /// <summary>
    /// Gets the devices, the most likely adapters first. The ones that say nothing about themselves are left out, because nobody could tell them apart.
    /// </summary>
    public IReadOnlyList<BleConnection> GetConnections()
    {
        lock (_devices)
        {
            return
            [
                .. _devices.Where(x => x.Value.IsAdapter || (x.Value.Name != null))
                           .OrderByDescending(x => x.Value.IsAdapter)
                           .ThenByDescending(x => x.Value.SignalStrength)
                           .Select(x => new BleConnection(x.Key, x.Value.Name))
            ];
        }
    }

    #endregion

    #region Data

    private sealed class FoundDevice
    {
        public string? Name { get; set; }
        public bool IsAdapter { get; set; }
        public int SignalStrength { get; set; }
    }

    #endregion
}