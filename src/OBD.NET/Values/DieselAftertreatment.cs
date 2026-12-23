using System;
using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the diesel particulate filter (DPF) and the NOx adsorber.
/// </summary>
/// <param name="ParticulateFilterRegenerating">Whether the particulate filter is regenerating, or <c>null</c> if the car does not report it.</param>
/// <param name="RegenerationType">How the particulate filter regenerates, or <c>null</c> if the car does not report it.</param>
/// <param name="NoxAdsorberRegenerating">Whether the NOx adsorber is regenerating, or <c>null</c> if the car does not report it.</param>
/// <param name="NoxAdsorberDesulfurizing">Whether sulfur is being removed from the NOx adsorber, or <c>null</c> if the car does not report it.</param>
/// <param name="RegenerationTrigger">How close the particulate filter is to the next regeneration, or <c>null</c> if the car does not report it. 100 % starts it.</param>
/// <param name="AverageRegenerationInterval">The average time between two regenerations of the particulate filter, or <c>null</c> if the car does not report it.</param>
/// <param name="AverageRegenerationDistance">The average distance between two regenerations of the particulate filter, or <c>null</c> if the car does not report it.</param>
public readonly record struct DieselAftertreatment(bool? ParticulateFilterRegenerating, ParticulateFilterRegenerationType? RegenerationType, bool? NoxAdsorberRegenerating, bool? NoxAdsorberDesulfurizing, Percentage? RegenerationTrigger, TimeSpan? AverageRegenerationInterval, Distance? AverageRegenerationDistance);