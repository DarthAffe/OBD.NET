using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the system that asks the driver to act if the selective catalytic reduction (SCR) does not work, for example by limiting the engine torque.
/// </summary>
/// <param name="IsActive">Whether the inducement system is active.</param>
/// <param name="Reasons">The current reasons.</param>
/// <param name="CurrentBlockDistance">The distance traveled so far within the current block of 10000 km.</param>
/// <param name="CurrentBlock">The current block, which is 0 to 10000 km ago.</param>
/// <param name="PreviousBlock1">The block 10000 to 20000 km ago.</param>
/// <param name="PreviousBlock2">The block 20000 to 30000 km ago.</param>
/// <param name="PreviousBlock3">The block 30000 to 40000 km ago.</param>
public readonly record struct InducementSystem(bool IsActive, InducementReasons Reasons, Distance CurrentBlockDistance, InducementHistoryBlock CurrentBlock, InducementHistoryBlock PreviousBlock1, InducementHistoryBlock PreviousBlock2, InducementHistoryBlock PreviousBlock3);