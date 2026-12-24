namespace OBD.NET.Protocol;

/// <summary>
/// Remembers which PIDs an ECU supports and how well it can combine them. This is also used for all ECUs together.
/// </summary>
internal sealed class PidSupport
{
    #region Constants

    /// <summary>
    /// The number of possible PIDs.
    /// </summary>
    public const int PidCount = 0x100;

    // After this many times in a row, a PID is no longer combined with others.
    private const int MaximumCombineFailures = 3;

    #endregion

    #region Properties & Fields

    private readonly bool[] _isSupported = new bool[PidCount];
    private readonly int[] _combineFailures = new int[PidCount];

    #endregion

    #region Methods

    /// <summary>
    /// Adds a PID that is part of the list of the ECU.
    /// </summary>
    public void Add(byte id) => _isSupported[id] = true;

    /// <summary>
    /// Checks if a PID is part of the list of the ECU.
    /// </summary>
    public bool Contains(int id) => _isSupported[id];

    /// <summary>
    /// Checks if it is worth asking for a PID together with others.
    /// </summary>
    public bool CanCombine(byte id) => _combineFailures[id] < MaximumCombineFailures;

    /// <summary>
    /// Remembers that the answer to a combined request has contained a PID.
    /// </summary>
    public void AddCombineSuccess(byte id) => _combineFailures[id] = 0;

    /// <summary>
    /// Remembers that there was only an answer when asking for a PID separately.
    /// </summary>
    public void AddCombineFailure(byte id) => _combineFailures[id]++;

    #endregion
}