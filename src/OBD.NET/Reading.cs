namespace OBD.NET;

/// <summary>
/// A value that was read from the car.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="Value">The value.</param>
/// <param name="Ecu">Tells which ECU has sent the value. For CAN this is the ID, for example 0x7E8 or 0x18DAF110. For older protocols it is the address, for example 0x10.</param>
public readonly record struct Reading<T>(T Value, uint Ecu);