using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class ObdCommandTests
{
    #region Methods

    [TestMethod]
    public void Keeps_the_definition()
    {
        ObdCommand<int> command = new(0x22, [0x12, 0x34], "Boost target", 2, d => d.UInt16(0));

        Assert.AreEqual(0x22, command.Service);
        CollectionAssert.AreEqual(new byte[] { 0x12, 0x34 }, command.Parameters.ToArray());
        Assert.AreEqual("Boost target", command.Name);
        Assert.AreEqual("Boost target", command.ToString());
        Assert.AreEqual(2, command.Length);
        Assert.AreEqual(0x0102, command.Decode([0x01, 0x02]));
        Assert.IsNull(command.Target);

        EcuAddress target = new(0x7E1);
        Assert.AreSame(target, new ObdCommand<int>(0x22, [], "Test", null, _ => 0, target).Target);
    }

    [TestMethod]
    public void Is_not_affected_by_later_changes_to_the_parameters()
    {
        byte[] parameters = [0x12, 0x34];
        ObdCommand<int> command = new(0x22, parameters, "Test", 1, d => d[0]);

        parameters[0] = 0xFF;

        Assert.AreEqual(0x12, command.Parameters[0]);
    }

    [TestMethod]
    public void Passes_only_the_expected_bytes_to_the_decode_function()
    {
        Assert.AreEqual(2, new ObdCommand<int>(0x01, [], "Test", 2, d => d.Length).Decode([0x01, 0x02, 0x03]));
        Assert.AreEqual(3, new ObdCommand<int>(0x01, [], "Test", null, d => d.Length).Decode([0x01, 0x02, 0x03]));
        Assert.AreEqual(0, new ObdCommand<int>(0x01, [], "Test", null, d => d.Length).Decode([]));
    }

    [TestMethod]
    public void Rejects_truncated_data()
    {
        ObdCommand<int> command = new(0x01, [], "Test", 2, d => d[0]);

        Assert.ThrowsExactly<ArgumentException>(() => command.Decode([0x01]));
        Assert.ThrowsExactly<ArgumentException>(() => command.Decode([]));
    }

    [TestMethod]
    public void Rejects_invalid_definitions()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObdCommand<int>(0x01, [], null!, 1, d => d[0]));
        Assert.ThrowsExactly<ArgumentException>(() => new ObdCommand<int>(0x01, [], " ", 1, d => d[0]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObdCommand<int>(0x01, [], "Test", -1, d => d[0]));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObdCommand<int>(0x01, [], "Test", 1, null!));
    }

    #endregion
}