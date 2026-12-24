using System;

namespace OBD.NET.Values;

/// <summary>
/// Describes the adapter. It is read with <see cref="ObdClient.ReadAdapterInformation"/>.
/// </summary>
/// <remarks>
/// This is what the adapter says about itself. Many cheap ones call themselves ELM327, but contain another chip and don't know all commands of the version they claim to be.
/// </remarks>
/// <param name="Model">The name of the adapter, for example "OBDLink MX+". Most adapters only tell the one of their chip, which is "ELM327" or something compatible.</param>
/// <param name="HardwareVersion">The version of the hardware, for example "3.2.1", or <c>null</c> if the adapter doesn't tell it.</param>
/// <param name="Chip">The name of the chip, for example "ELM327" or "STN2232".</param>
/// <param name="FirmwareVersion">The version of the firmware, for example "2.2" or "5.10.3", or <c>null</c> if the adapter doesn't tell it.</param>
/// <param name="CompatibleWith">The unchanged text the adapter identifies itself with to all apps, for example "ELM327 v1.3a". It tells which commands the adapter should know.</param>
public sealed record AdapterInformation(string Model, string? HardwareVersion, string Chip, string? FirmwareVersion, string CompatibleWith)
{
    #region Methods

    /// <summary>
    /// Creates the information from the texts the adapter has sent.
    /// </summary>
    /// <param name="identification">The answer to ATI, for example "ELM327 v1.3a".</param>
    /// <param name="firmware">The answer to STI, for example "STN1130 v3.3.0", or <c>null</c> if the adapter doesn't know this command.</param>
    /// <param name="device">The answer to STDI, for example "OBDLink SX r2.2", or <c>null</c> if the adapter doesn't know this command.</param>
    /// <returns>The information.</returns>
    internal static AdapterInformation Create(string identification, string? firmware, string? device)
    {
        (string chip, string? firmwareVersion) = Split(firmware ?? identification, " v");
        (string model, string? hardwareVersion) = device == null ? (chip, null) : Split(device, " r");
        return new AdapterInformation(model, hardwareVersion, chip, firmwareVersion, identification);
    }

    // Separates the version from the name in front of it.
    private static (string Name, string? Version) Split(string text, string separator)
    {
        int index = text.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
        int start = index + separator.Length;
        return (index > 0) && (start < text.Length) && char.IsAsciiDigit(text[start]) ? (text[..index].TrimEnd(), text[start..]) : (text, null);
    }

    #endregion
}