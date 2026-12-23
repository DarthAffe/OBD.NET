using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class ObdDataTests
{
    #region Methods

    [TestMethod]
    public void Gives_access_to_the_bytes()
    {
        Assert.AreEqual(3, Read([0x01, 0x02, 0xFF], d => d.Length));
        Assert.AreEqual(0xFF, Read([0x01, 0x02, 0xFF], d => d[2]));
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0xFF }, Read([0x01, 0x02, 0xFF], d => d.Bytes.ToArray()));
    }

    [TestMethod]
    public void Reads_unsigned_numbers()
    {
        Assert.AreEqual((ushort)0x1AF8, Read([0x00, 0x1A, 0xF8], d => d.UInt16(1)));
        Assert.AreEqual(ushort.MaxValue, Read([0xFF, 0xFF], d => d.UInt16(0)));
        Assert.AreEqual(0x01020304u, Read([0x00, 0x01, 0x02, 0x03, 0x04], d => d.UInt32(1)));
        Assert.AreEqual(uint.MaxValue, Read([0xFF, 0xFF, 0xFF, 0xFF], d => d.UInt32(0)));
    }

    [TestMethod]
    public void Reads_signed_numbers()
    {
        Assert.AreEqual((sbyte)-1, Read([0x00, 0xFF], d => d.Int8(1)));
        Assert.AreEqual(sbyte.MinValue, Read([0x80], d => d.Int8(0)));
        Assert.AreEqual((short)-1, Read([0x00, 0xFF, 0xFF], d => d.Int16(1)));
        Assert.AreEqual(short.MinValue, Read([0x80, 0x00], d => d.Int16(0)));
        Assert.AreEqual(-2, Read([0x00, 0xFF, 0xFF, 0xFF, 0xFE], d => d.Int32(1)));
        Assert.AreEqual(int.MinValue, Read([0x80, 0x00, 0x00, 0x00], d => d.Int32(0)));
    }

    [TestMethod]
    public void Reads_single_bits()
    {
        for (int bit = 0; bit < 8; bit++)
            Assert.AreEqual(bit is 0 or 7, Read([0x00, 0b1000_0001], d => d.Bit(1, bit)), $"Bit {bit}");
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(8)]
    public void Rejects_bits_outside_of_a_byte(int bit)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Read([0xFF, 0xFF], d => d.Bit(0, bit)));

    [TestMethod]
    public void Rejects_reading_past_the_end()
    {
        Assert.ThrowsExactly<IndexOutOfRangeException>(() => Read([0x01], d => d[1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Read([0x01], d => d.UInt16(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Read([0x01, 0x02, 0x03], d => d.UInt32(0)));
    }

    private static T Read<T>(byte[] data, Func<ObdData, T> read) => new ObdCommand<T>(0x01, [], "Test", null, read).Decode(data);

    #endregion
}