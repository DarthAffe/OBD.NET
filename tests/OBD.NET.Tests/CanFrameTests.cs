using System;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OBD.NET.Tests;

/// <summary>
/// The types for messages from the CAN bus.
/// </summary>
[TestClass]
public class CanFrameTests
{
    #region Methods

    [TestMethod]
    [DataRow("1A0003CFF", "1A0 00 3C FF")]
    [DataRow("1A0 00 3C FF", "1A0 00 3C FF")]
    [DataRow("1a0003cff ", "1A0 00 3C FF")]
    [DataRow("7FF0102030405060708", "7FF 01 02 03 04 05 06 07 08")]
    [DataRow("000", "000")]
    [DataRow("18FEF500FEFFFFFF190023FF", "18FEF500 FE FF FF FF 19 00 23 FF")]
    [DataRow("18 FE F5 00 FE", "18FEF500 FE")]
    [DataRow("1FFFFFFF", "1FFFFFFF")]
    [DataRow("00000001AA", "00000001 AA")]
    public void Reads_messages(string line, string expected)
    {
        CanFrame? frame = CanFrame.Parse(Encoding.ASCII.GetBytes(line), true);

        Assert.IsNotNull(frame);
        Assert.AreEqual(expected, frame.ToString());
        Assert.AreEqual(expected.Split(' ')[0].Length == 8, frame.HasExtendedId);
        Assert.AreEqual(Convert.ToUInt32(expected.Split(' ')[0], 16), frame.Id);
        Assert.IsTrue(frame.FollowsGap);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1")]
    [DataRow("1A")]
    [DataRow("1A00")]
    [DataRow("1A000")]
    [DataRow("1A00G", DisplayName = "No hexadecimal digit")]
    [DataRow("80001", DisplayName = "ID with 12 bits")]
    [DataRow("200000000102", DisplayName = "ID with 30 bits")]
    [DataRow("1A0010203040506070809", DisplayName = "Nine bytes")]
    [DataRow("18FEF500010203040506070809", DisplayName = "Nine bytes with a long ID")]
    [DataRow("1A0010203040506070809101112131415161718192021", DisplayName = "Far too long")]
    [DataRow("1A001<DATA ERROR")]
    public void Refuses_everything_else(string line) => Assert.AreEqual(line == "1A000" ? "1A0 00" : null, CanFrame.Parse(Encoding.ASCII.GetBytes(line), false)?.ToString());

    [TestMethod]
    public void Can_be_created_by_apps()
    {
        CanFrame frame = new(0x7FF, false, new byte[8]);
        Assert.AreEqual(8, frame.Data.Length);
        Assert.IsFalse(frame.FollowsGap);

        Assert.AreEqual("1FFFFFFF", new CanFrame(0x1FFFFFFF, true, default).ToString());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CanFrame(0x800, false, default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CanFrame(0x20000000, true, default));
        Assert.ThrowsExactly<ArgumentException>(() => new CanFrame(1, false, new byte[9]));
    }

    [TestMethod]
    public void Filters_compare_only_the_selected_bits()
    {
        CanFilter single = new(0x1A0);
        Assert.IsTrue(single.Matches(0x1A0));
        Assert.IsFalse(single.Matches(0x1A1));
        Assert.IsFalse(single.Matches(0x100001A0));

        // The other bits of the ID don't matter.
        CanFilter range = new(0x7EF, 0x7F8);
        Assert.AreEqual("7E8 7E9 7EA 7EB 7EC 7ED 7EE 7EF", string.Join(' ', Enumerable.Range(0, 0x800).Where(x => range.Matches((uint)x)).Select(x => $"{x:X3}")));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CanFilter(0x20000000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CanFilter(0, 0x20000000));
    }

    #endregion
}