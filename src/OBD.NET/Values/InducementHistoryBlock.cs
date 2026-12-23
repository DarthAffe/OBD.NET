using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents what the inducement system did within a block of 10000 km.
/// </summary>
/// <param name="Reasons">The reasons that occurred within the block.</param>
/// <param name="ActiveDistance">The distance traveled with an active inducement system within the block.</param>
public readonly record struct InducementHistoryBlock(InducementReasons Reasons, Distance ActiveDistance);