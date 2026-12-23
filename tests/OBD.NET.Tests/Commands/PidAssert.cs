using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;

namespace OBD.NET.Tests.Commands;

internal static class PidAssert
{
    #region Methods

    /// <summary>
    /// Checks a PID with a range. The samples have to start with the lowest and end with the highest possible value.
    /// </summary>
    public static void HasRange<T>(Pid<T> pid, byte id, params (string Data, T Value)[] samples)
    {
        Decodes(pid, id, samples);

        Assert.AreEqual(new ValueRange<T>(samples[0].Value, samples[^1].Value), pid.Range, pid.Name);
    }

    public static void Decodes<T>(Pid<T> pid, byte id, params (string Data, T Value)[] samples)
    {
        Assert.AreEqual(id, pid.Id, pid.Name);

        foreach ((string data, T value) in samples)
        {
            byte[] bytes = Convert.FromHexString(data);

            Assert.AreEqual(bytes.Length, pid.Length, pid.Name);
            Assert.AreEqual(value, pid.Decode(bytes), $"{pid.Name}: {data}");
        }
    }

    #endregion
}