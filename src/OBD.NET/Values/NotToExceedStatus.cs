namespace OBD.NET.Values;

/// <summary>
/// Represents whether a diesel engine currently runs in the area in which its emissions must not exceed a limit (not-to-exceed, NTE).
/// </summary>
/// <param name="InsideControlArea">Whether the engine runs inside the control area.</param>
/// <param name="OutsideControlArea">Whether the engine runs outside the control area.</param>
/// <param name="InsideCarveOutArea">Whether the engine runs in an area the manufacturer has excluded from the limit.</param>
/// <param name="InsideDeficiencyArea">Whether the engine runs in an area for which a deficiency was approved.</param>
public readonly record struct NotToExceedStatus(bool InsideControlArea, bool OutsideControlArea, bool InsideCarveOutArea, bool InsideDeficiencyArea);