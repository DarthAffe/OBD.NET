using System;

namespace OBD.NET.Values;

/// <summary>
/// Defines the oxygen sensors of a car by their location. Bank 1 is the side of the engine with cylinder 1, sensor 1 is the one closest to the engine.
/// </summary>
[Flags]
public enum OxygenSensors
{
    /// <summary>
    /// No sensors.
    /// </summary>
    None = 0,

    /// <summary>
    /// Bank 1, sensor 1.
    /// </summary>
    Bank1Sensor1 = 1 << 0,

    /// <summary>
    /// Bank 1, sensor 2.
    /// </summary>
    Bank1Sensor2 = 1 << 1,

    /// <summary>
    /// Bank 1, sensor 3.
    /// </summary>
    Bank1Sensor3 = 1 << 2,

    /// <summary>
    /// Bank 1, sensor 4.
    /// </summary>
    Bank1Sensor4 = 1 << 3,

    /// <summary>
    /// Bank 2, sensor 1.
    /// </summary>
    Bank2Sensor1 = 1 << 4,

    /// <summary>
    /// Bank 2, sensor 2.
    /// </summary>
    Bank2Sensor2 = 1 << 5,

    /// <summary>
    /// Bank 2, sensor 3.
    /// </summary>
    Bank2Sensor3 = 1 << 6,

    /// <summary>
    /// Bank 2, sensor 4.
    /// </summary>
    Bank2Sensor4 = 1 << 7,

    /// <summary>
    /// Bank 3, sensor 1.
    /// </summary>
    Bank3Sensor1 = 1 << 8,

    /// <summary>
    /// Bank 3, sensor 2.
    /// </summary>
    Bank3Sensor2 = 1 << 9,

    /// <summary>
    /// Bank 4, sensor 1.
    /// </summary>
    Bank4Sensor1 = 1 << 10,

    /// <summary>
    /// Bank 4, sensor 2.
    /// </summary>
    Bank4Sensor2 = 1 << 11
}