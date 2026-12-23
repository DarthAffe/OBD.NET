namespace OBD.NET.Values;

/// <summary>
/// Defines the OBD standards a car can conform to.
/// </summary>
public enum ObdStandard
{
    /// <summary>
    /// The car did not report a standard.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// OBD-II as defined by the CARB (California).
    /// </summary>
    ObdII = 1,

    /// <summary>
    /// OBD as defined by the EPA (USA).
    /// </summary>
    Obd = 2,

    /// <summary>
    /// OBD and OBD-II.
    /// </summary>
    ObdAndObdII = 3,

    /// <summary>
    /// OBD-I.
    /// </summary>
    ObdI = 4,

    /// <summary>
    /// Not compliant with any OBD standard.
    /// </summary>
    NotCompliant = 5,

    /// <summary>
    /// EOBD (Europe).
    /// </summary>
    Eobd = 6,

    /// <summary>
    /// EOBD and OBD-II.
    /// </summary>
    EobdAndObdII = 7,

    /// <summary>
    /// EOBD and OBD.
    /// </summary>
    EobdAndObd = 8,

    /// <summary>
    /// EOBD, OBD and OBD-II.
    /// </summary>
    EobdObdAndObdII = 9,

    /// <summary>
    /// JOBD (Japan).
    /// </summary>
    Jobd = 10,

    /// <summary>
    /// JOBD and OBD-II.
    /// </summary>
    JobdAndObdII = 11,

    /// <summary>
    /// JOBD and EOBD.
    /// </summary>
    JobdAndEobd = 12,

    /// <summary>
    /// JOBD, EOBD and OBD-II.
    /// </summary>
    JobdEobdAndObdII = 13,

    /// <summary>
    /// OBD, EOBD and KOBD.
    /// </summary>
    ObdEobdAndKobd = 14,

    /// <summary>
    /// OBD, OBD-II, EOBD and KOBD.
    /// </summary>
    ObdObdIIEobdAndKobd = 15,

    /// <summary>
    /// Engine Manufacturer Diagnostics (EMD).
    /// </summary>
    Emd = 17,

    /// <summary>
    /// Engine Manufacturer Diagnostics Enhanced (EMD+).
    /// </summary>
    EmdPlus = 18,

    /// <summary>
    /// Heavy Duty On-Board Diagnostics, partial (HD OBD-C).
    /// </summary>
    HdObdC = 19,

    /// <summary>
    /// Heavy Duty On-Board Diagnostics (HD OBD).
    /// </summary>
    HdObd = 20,

    /// <summary>
    /// World Wide Harmonized OBD (WWH OBD).
    /// </summary>
    WwhObd = 21,

    /// <summary>
    /// Heavy Duty Euro OBD Stage I without NOx control (HD EOBD-I).
    /// </summary>
    HdEobdI = 23,

    /// <summary>
    /// Heavy Duty Euro OBD Stage I with NOx control (HD EOBD-I N).
    /// </summary>
    HdEobdIN = 24,

    /// <summary>
    /// Heavy Duty Euro OBD Stage II without NOx control (HD EOBD-II).
    /// </summary>
    HdEobdII = 25,

    /// <summary>
    /// Heavy Duty Euro OBD Stage II with NOx control (HD EOBD-II N).
    /// </summary>
    HdEobdIIN = 26,

    /// <summary>
    /// Heavy Duty Zero Emission Vehicle (HD ZEV).
    /// </summary>
    HdZev = 27,

    /// <summary>
    /// Brazil OBD Phase 1 (OBDBr-1).
    /// </summary>
    ObdBr1 = 28,

    /// <summary>
    /// Brazil OBD Phase 2 (OBDBr-2).
    /// </summary>
    ObdBr2 = 29,

    /// <summary>
    /// KOBD (Korea).
    /// </summary>
    Kobd = 30,

    /// <summary>
    /// India OBD I (IOBD I).
    /// </summary>
    IobdI = 31,

    /// <summary>
    /// India OBD II (IOBD II).
    /// </summary>
    IobdII = 32,

    /// <summary>
    /// Heavy Duty Euro OBD Stage VI (HD EOBD-VI).
    /// </summary>
    HdEobdVI = 33,

    /// <summary>
    /// OBD, OBD-II and HD OBD.
    /// </summary>
    ObdObdIIAndHdObd = 34,

    /// <summary>
    /// Brazil OBD Phase 3 (OBDBr-3).
    /// </summary>
    ObdBr3 = 35
}