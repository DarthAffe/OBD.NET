using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class EcuAddressTests
{
    #region Methods

    [TestMethod]
    [DataRow(0x7E0U, 0x7E8U, "7E0")]
    [DataRow(0x7E7U, 0x7EFU, "7E7")]
    [DataRow(0x18DA10F1U, 0x18DAF110U, "18DA10F1")]
    [DataRow(0x18DA00F1U, 0x18DAF100U, "18DA00F1")]
    [DataRow(0x6C10F1U, 0x10U, "6C10F1")]
    [DataRow(0xC410F1U, 0x10U, "C410F1")]
    [DataRow(0x8218F1U, 0x18U, "8218F1")]
    public void Knows_the_answer_of_standard_addresses(uint request, uint response, string text)
    {
        EcuAddress address = new(request);

        Assert.AreEqual(request, address.RequestId);
        Assert.AreEqual(response, address.ResponseId);
        Assert.AreEqual(text, address.ToString());
        Assert.AreEqual(new EcuAddress(request, response), address);
        Assert.IsFalse(address.NeedsFilter);
    }

    [TestMethod]
    [DataRow(0x700U, 0x7FFU)]
    [DataRow(0x710U, 0x77AU)]
    [DataRow(0x7FFU, 0x700U)]
    [DataRow(0x7E0U, 0x7E9U)]
    public void Supports_addresses_of_the_manufacturer(uint request, uint response)
    {
        EcuAddress address = new(request, response);

        Assert.AreEqual(request, address.RequestId);
        Assert.AreEqual(response, address.ResponseId);
        Assert.IsTrue(address.NeedsFilter);
    }

    [TestMethod]
    [DataRow(0x710U)]
    [DataRow(0x7DEU)]
    [DataRow(0x7F0U)]
    public void Does_not_guess_the_answer(uint request)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new EcuAddress(request));
        Assert.Contains("answers", exception.Message);
        Assert.AreEqual("requestId", exception.ParamName);
    }

    // Everything else could be a normal message of another ECU.
    [TestMethod]
    [DataRow(0U)]
    [DataRow(0x0A0U)]
    [DataRow(0x6FFU)]
    [DataRow(0x7DFU)]
    [DataRow(0x7E8U)]
    [DataRow(0x7EFU)]
    [DataRow(0x800U)]
    [DataRow(0x18DB33F1U)]
    [DataRow(0x18DA10F2U)]
    [DataRow(0x18DAF110U)]
    [DataRow(0x18DAF1F1U)]
    [DataRow(0x0CDA10F1U)]
    [DataRow(0x98DA10F1U)]
    [DataRow(0x1000000U)]
    [DataRow(0x686AF1U)]
    [DataRow(0x616AF1U)]
    [DataRow(0xC233F1U)]
    [DataRow(0x8010F1U)]
    [DataRow(0x6C10F0U)]
    [DataRow(0x6CF1F1U)]
    [DataRow(0x010CF1U)]
    public void Refuses_everything_that_is_not_a_request_to_a_single_ecu(uint request)
    {
        Assert.AreEqual("requestId", Assert.ThrowsExactly<ArgumentException>(() => new EcuAddress(request, 0x7E8)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new EcuAddress(request));
    }

    [TestMethod]
    [DataRow(0x710U, 0x710U)]
    [DataRow(0x710U, 0x6FFU)]
    [DataRow(0x710U, 0x800U)]
    [DataRow(0x710U, 0x7DFU)]
    [DataRow(0x18DA10F1U, 0x18DAF111U)]
    [DataRow(0x18DA10F1U, 0x7E8U)]
    [DataRow(0x6C10F1U, 0x11U)]
    public void Refuses_answers_that_do_not_fit(uint request, uint response)
        => Assert.AreEqual("responseId", Assert.ThrowsExactly<ArgumentException>(() => new EcuAddress(request, response)).ParamName);

    [TestMethod]
    [DataRow(0x7E0U, "Can11Bit500K Can11Bit250K")]
    [DataRow(0x18DA10F1U, "Can29Bit500K Can29Bit250K")]
    [DataRow(0x6C10F1U, "J1850Pwm J1850Vpw")]
    [DataRow(0x8210F1U, "KwpSlowInit KwpFastInit")]
    [DataRow(0x8410F1U, "J1850Pwm J1850Vpw KwpSlowInit KwpFastInit")]
    public void Knows_the_protocols(uint request, string expected)
    {
        EcuAddress address = new(request);
        Assert.AreEqual(expected, string.Join(' ', Array.FindAll(Enum.GetValues<ObdProtocol>(), address.IsUsableWith)));
    }

    #endregion
}