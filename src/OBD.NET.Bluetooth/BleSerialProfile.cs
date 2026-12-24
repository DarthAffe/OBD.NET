using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Tells how an adapter offers its serial port through Bluetooth Low Energy. There is no standard for this, so it depends on the adapter.
/// </summary>
/// <remarks>
/// This is only needed for adapters that <see cref="BleConnection"/> doesn't know. Apps such as nRF Connect show the ids of an adapter.
/// </remarks>
/// <param name="Service">The id of the service that contains the two characteristics.</param>
/// <param name="Notify">The id of the characteristic that sends the data of the adapter. It has to support notifications or indications.</param>
/// <param name="Write">The id of the characteristic that accepts data for the adapter. This can be the same one.</param>
[Experimental(BleConnection.DiagnosticId)]
public sealed record BleSerialProfile(Guid Service, Guid Notify, Guid Write)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the profiles that are tried if none was given, in this order.
    /// </summary>
    internal static IReadOnlyList<BleSerialProfile> Known { get; } =
    [
        // OBDLink CX and many others: https://support.obdlink.com/support/solutions/articles/43000746707-obdlink-cx-adapter-notes
        new(0xFFF0, 0xFFF1, 0xFFF2),

        // Vgate iCar Pro, as reported by its users.
        new(0x18F0, 0x2AF0, 0x2AF1),

        // Adapters with a HM-10 module or a copy of it.
        new(0xFFE0, 0xFFE1, 0xFFE1),

        // Nordic UART Service.
        new(new Guid("6E400001-B5A3-F393-E0A9-E50E24DCCA9E"), new Guid("6E400003-B5A3-F393-E0A9-E50E24DCCA9E"), new Guid("6E400002-B5A3-F393-E0A9-E50E24DCCA9E"))
    ];

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a profile from the short form of the ids, for example <c>0xFFF0</c>.
    /// </summary>
    /// <param name="service">The id of the service that contains the two characteristics.</param>
    /// <param name="notify">The id of the characteristic that sends the data of the adapter. It has to support notifications or indications.</param>
    /// <param name="write">The id of the characteristic that accepts data for the adapter. This can be the same one.</param>
    public BleSerialProfile(ushort service, ushort notify, ushort write)
        : this(ToGuid(service), ToGuid(notify), ToGuid(write))
    { }

    #endregion

    #region Methods

    // All short ids are part of this one, which Bluetooth defines.
    private static Guid ToGuid(ushort id) => new(id, 0x0000, 0x1000, 0x80, 0x00, 0x00, 0x80, 0x5F, 0x9B, 0x34, 0xFB);

    /// <summary>
    /// Reads an id that may be shortened, as it is on iOS and macOS.
    /// </summary>
    internal static Guid ParseId(string id) => Guid.Parse(id.Length <= 8 ? $"{id.PadLeft(8, '0')}-0000-1000-8000-00805F9B34FB" : id);

    #endregion
}