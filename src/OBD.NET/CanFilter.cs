using System;

namespace OBD.NET;

/// <summary>
/// Selects the CAN messages an app wants to receive by their ID.
/// </summary>
/// <example>
/// <code>
/// CanFilter single = new(0x1A0);          // only 1A0
/// CanFilter range = new(0x7E8, 0x7F8);    // 7E8 to 7EF, because the last three bits don't matter
/// </code>
/// </example>
public readonly record struct CanFilter
{
    #region Constants

    private const uint MaximumId = 0x1FFFFFFF;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the ID.
    /// </summary>
    public uint Id { get; }

    /// <summary>
    /// Gets the bits of the ID that have to match.
    /// </summary>
    public uint Mask { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a filter.
    /// </summary>
    /// <param name="id">The ID with 11 or 29 bits.</param>
    /// <param name="mask">The bits of the ID that have to match. By default these are all, so only messages with exactly this ID are received.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value has more than 29 bits.</exception>
    public CanFilter(uint id, uint mask = MaximumId)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(id, MaximumId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mask, MaximumId);

        this.Id = id;
        this.Mask = mask;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Returns whether messages with the given ID pass the filter.
    /// </summary>
    public bool Matches(uint id) => ((id ^ Id) & Mask) == 0;

    #endregion
}