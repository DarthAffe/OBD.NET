using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class TroubleCodeTests
{
    #region Methods

    // The examples of the ELM327 datasheet and Wikipedia, and the first and last code of each category.
    [TestMethod]
    [DataRow(0x0133, "P0133", TroubleCodeCategory.Powertrain)]
    [DataRow(0x1131, "P1131", TroubleCodeCategory.Powertrain)]
    [DataRow(0xD016, "U1016", TroubleCodeCategory.Network)]
    [DataRow(0xC158, "U0158", TroubleCodeCategory.Network)]
    [DataRow(0x0000, "P0000", TroubleCodeCategory.Powertrain)]
    [DataRow(0x3FFF, "P3FFF", TroubleCodeCategory.Powertrain)]
    [DataRow(0x4000, "C0000", TroubleCodeCategory.Chassis)]
    [DataRow(0x7FFF, "C3FFF", TroubleCodeCategory.Chassis)]
    [DataRow(0x8000, "B0000", TroubleCodeCategory.Body)]
    [DataRow(0xBFFF, "B3FFF", TroubleCodeCategory.Body)]
    [DataRow(0xC000, "U0000", TroubleCodeCategory.Network)]
    [DataRow(0xFFFF, "U3FFF", TroubleCodeCategory.Network)]
    public void Shows_the_usual_text(int rawValue, string text, TroubleCodeCategory category)
    {
        TroubleCode code = new((ushort)rawValue);

        Assert.AreEqual(text, code.ToString());
        Assert.AreEqual(category, code.Category);
    }

    [TestMethod]
    [DataRow("00", "")]
    [DataRow("010133", "P0133")]
    [DataRow("0301331131D016", "P0133 P1131 U1016")]
    [DataRow("0101330000", "P0133")]
    [DataRow("0201330000", "P0133")]
    [DataRow("000000", "")]
    public void Reads_codes_with_a_number(string data, string expected) => AssertDecodes(expected, data, true);

    [TestMethod]
    [DataRow("013300000000", "P0133")]
    [DataRow("01331131D016", "P0133 P1131 U1016")]
    [DataRow("000000000000", "")]
    [DataRow("0133", "P0133")]
    public void Reads_codes_without_a_number(string data, string expected) => AssertDecodes(expected, data, false);

    [TestMethod]
    [DataRow("", true)]
    [DataRow("01", true)]
    [DataRow("0101", true)]
    [DataRow("020133", true)]
    [DataRow("000133", true)]
    [DataRow("0101331131", true)]
    [DataRow("013300000000", true, DisplayName = "The number is missing")]
    [DataRow("01", false)]
    [DataRow("0133000000", false)]
    public void Refuses_damaged_data(string data, bool isCan)
        => Assert.Throws<ArgumentException>(() => TroubleCodeDecoder.Decode(Convert.FromHexString(data), isCan));

    private static void AssertDecodes(string expected, string data, bool isCan)
        => Assert.AreEqual(expected, string.Join(' ', TroubleCodeDecoder.Decode(Convert.FromHexString(data), isCan).Select(x => x.ToString())));

    #endregion
}