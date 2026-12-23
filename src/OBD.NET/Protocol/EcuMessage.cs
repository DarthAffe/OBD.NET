using System;

namespace OBD.NET.Protocol;

/// <summary>
/// A complete message of an ECU.
/// </summary>
/// <param name="Ecu">Tells which ECU has sent the message. For CAN this is the ID, for example 0x7E8 or 0x18DAF110. For older protocols it is the address, for example 0x10.</param>
/// <param name="Data">The data, without anything that is only needed for the transport.</param>
internal readonly record struct EcuMessage(uint Ecu, ReadOnlyMemory<byte> Data);