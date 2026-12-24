using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// The messages are built from the Bluetooth core specification, volume 3, part B.
/// </summary>
[TestClass]
public class ServiceDiscoveryTests
{
    #region Constants

    private const string Lower = "35 03 19 01 00";

    #endregion

    #region Methods

    [TestMethod]
    public void Asks_for_the_channel_of_the_serial_port()
    {
        List<string> requests = [];

        byte channel = ServiceDiscovery.FindSerialPort(request =>
        {
            requests.Add(Convert.ToHexString(request));
            return Hex("07 00 01 00 18" + "00 15" + "35 13 35 11 09 00 04 35 0C 35 03 19 01 00 35 05 19 00 03 08 02" + "00");
        });

        Assert.AreEqual(2, channel);
        Assert.HasCount(1, requests);
        Assert.AreEqual("06" + "0001" + "000D" + "3503191101" + "0200" + "3503090004" + "00", requests[0]);
    }

    [TestMethod]
    [DataRow("19 00 03")]
    [DataRow("1A 00 00 00 03")]
    [DataRow("1C 00 00 00 03 00 00 10 00 80 00 00 80 5F 9B 34 FB")]
    public void Knows_all_forms_of_the_protocol_id(string id)
        => Assert.AreEqual(7, Find(CreateService(Lower, Sequence(id, "08 07"))));

    [TestMethod]
    [DataRow("19 00 04")]
    [DataRow("1A 00 01 00 03")]
    [DataRow("1C 00 00 00 03 00 00 10 00 80 00 00 80 5F 9B 34 FC")]
    [DataRow("18 03")]
    [DataRow("09 00 03")]
    public void Ignores_other_protocols(string id)
        => AssertHasNoSerialPort(CreateService(Lower, Sequence(id, "08 07")));

    [TestMethod]
    [DataRow("08 01", 1)]
    [DataRow("08 1E", 30)]
    public void Accepts_all_channels(string channel, int expected)
        => Assert.AreEqual(expected, Find(CreateService(Lower, Sequence("19 00 03", channel))));

    [TestMethod]
    [DataRow("08 00")]
    [DataRow("08 1F")]
    [DataRow("09 00 01")]
    [DataRow("09 01 00")]
    [DataRow("10 01")]
    [DataRow("")]
    public void Ignores_invalid_channels(string channel)
        => AssertHasNoSerialPort(CreateService(Lower, Sequence("19 00 03", channel)));

    [TestMethod]
    public void Uses_the_first_serial_port()
    {
        string withoutChannel = CreateService(Lower);
        string first = CreateService(Lower, Sequence("19 00 03", "08 05"));
        string second = CreateService(Lower, Sequence("19 00 03", "08 06"));

        Assert.AreEqual(5, Find(withoutChannel, first, second));
        Assert.AreEqual(6, Find(second, first));
    }

    [TestMethod]
    public void Accepts_alternatives()
    {
        string protocols = Sequence(Lower, Sequence("19 00 03", "08 09"));
        string alternative = $"3D {Hex(protocols).Length:X2} {protocols}";
        Assert.AreEqual(9, Find(Sequence("09 00 04", alternative)));
    }

    // Some devices may ignore which attribute was requested. The elements use every way to write a size.
    [TestMethod]
    public void Skips_other_attributes()
    {
        string other = "09 00 00 0A 00 01 00 02" + "09 01 00 25 03 61 62 63" + "09 01 01 26 00 02 61 62" + "09 01 02 27 00 00 00 01 61" + "09 01 03 00" + "09 01 04 28 01" + "09 01 05 0B 01 02 03 04 05 06 07 08";
        string protocols = "09 00 04" + Sequence(Lower, Sequence("19 00 03", "08 03"));

        Assert.AreEqual(3, Find($"36 {Hex(other + protocols).Length:X4} {other}{protocols}"));
    }

    [TestMethod]
    [DataRow("00")]
    [DataRow("0C 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10")]
    [DataRow("25 01 61")]
    [DataRow("26 00 01 61")]
    [DataRow("27 00 00 00 01 61")]
    public void Knows_the_size_of_the_element_before(string element)
        => Assert.AreEqual(4, Find(CreateService(element, Sequence("19 00 03", "08 04"))));

    [TestMethod]
    public void Reports_a_device_without_serial_port()
        => AssertHasNoSerialPort();

    [TestMethod]
    public void Puts_long_answers_together()
    {
        byte[] services = Hex(Sequence(CreateService(Lower, Sequence("19 00 03", "08 0B"))));
        byte[] state = [.. Enumerable.Range(0xA0, 16).Select(x => (byte)x)];
        List<byte[]> requests = [];

        byte channel = ServiceDiscovery.FindSerialPort(request =>
        {
            requests.Add(request);
            int part = requests.Count - 1;
            return part < services.Length - 1
                ? CreateAnswer(request, [services[part]], state)
                : CreateAnswer(request, [services[part]], []);
        });

        Assert.AreEqual(11, channel);
        Assert.HasCount(services.Length, requests);
        Assert.AreEqual("06" + "0002" + "001D" + "3503191101" + "0200" + "3503090004" + "10" + "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF", Convert.ToHexString(requests[1]));
        Assert.AreEqual(3, requests[2][2]);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("07 00 01 00")]
    [DataRow("07 00 01 00 00")]
    [DataRow("01 00 01 00 02 00 03", DisplayName = "Error of the device")]
    [DataRow("05 00 01 00 05 00 02 35 00 00", DisplayName = "Wrong kind of message")]
    [DataRow("07 00 02 00 05 00 02 35 00 00", DisplayName = "Wrong transaction")]
    [DataRow("07 00 01 00 06 00 02 35 00 00", DisplayName = "Too short")]
    [DataRow("07 00 01 00 04 00 02 35 00 00", DisplayName = "Too long")]
    [DataRow("07 00 01 00 04 00 02 35 00", DisplayName = "Without continuation")]
    [DataRow("07 00 01 00 05 00 04 35 00 00", DisplayName = "Wrong count")]
    [DataRow("07 00 01 00 05 00 02 35 00 01", DisplayName = "Continuation is missing")]
    [DataRow("07 00 01 00 06 00 02 35 00 00 01", DisplayName = "Continuation is too long")]
    [DataRow("07 00 01 00 16 00 02 35 00 11 00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10", DisplayName = "Continuation is not allowed to be so long")]
    [DataRow("07 00 01 00 04 00 00 01 AA", DisplayName = "Empty part")]
    public void Refuses_invalid_answers(string answer)
    {
        int requests = 0;
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => ServiceDiscovery.FindSerialPort(_ =>
        {
            requests++;
            return Hex(answer);
        }));

        Assert.AreEqual(SocketError.SocketError, exception.SocketErrorCode);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public void Gives_up_if_an_answer_never_ends()
    {
        int requests = 0;
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => ServiceDiscovery.FindSerialPort(request =>
        {
            requests++;
            return CreateAnswer(request, new byte[512], [1]);
        }));

        Assert.AreEqual(SocketError.SocketError, exception.SocketErrorCode);
        Assert.AreEqual(128, requests);
    }

    [TestMethod]
    public void Survives_lists_in_lists_without_end()
    {
        // Each list says that it contains everything that follows.
        byte[] services = [.. Enumerable.Range(1, 20_000).Reverse().SelectMany(x => new byte[] { 0x36, (byte)((x - 1) * 3 >> 8), (byte)((x - 1) * 3) })];
        int position = 0;

        SocketException exception = Assert.ThrowsExactly<SocketException>(() => ServiceDiscovery.FindSerialPort(request =>
        {
            byte[] part = [.. services.Skip(position).Take(512)];
            position += part.Length;
            return CreateAnswer(request, part, position < services.Length ? [1] : []);
        }));

        Assert.AreEqual(SocketError.ConnectionRefused, exception.SocketErrorCode);
    }

    [TestMethod]
    public void Survives_damaged_answers()
    {
        byte[] original = CreateAnswer([0, 0, 1], Hex(Sequence(CreateService(Lower, Sequence("19 00 03", "08 0B")))), []);
        Random random = new(1);

        for (int i = 0; i < 100_000; i++)
        {
            byte[] answer = [.. original];
            for (int j = random.Next(1, 4); j > 0; j--)
                answer[random.Next(answer.Length)] = (byte)random.Next(256);

            if (random.Next(4) == 0)
                answer = answer[..random.Next(answer.Length)];

            int requests = 0;
            try
            {
                // The second request gets nothing, so a continuation always ends here.
                Assert.IsInRange(1, 30, ServiceDiscovery.FindSerialPort(_ => requests++ == 0 ? answer : []));
            }
            catch (SocketException)
            {
                // Every other exception is a bug.
            }
        }
    }

    private static byte Find(params string[] services)
        => ServiceDiscovery.FindSerialPort(request => CreateAnswer(request, Hex(Sequence(services)), []));

    private static void AssertHasNoSerialPort(params string[] services)
    {
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => Find(services));
        Assert.AreEqual(SocketError.ConnectionRefused, exception.SocketErrorCode);
    }

    private static string CreateService(params string[] protocols) => Sequence("09 00 04", Sequence(protocols));

    private static string Sequence(params string[] elements)
    {
        string content = string.Concat(elements);
        return $"35 {Hex(content).Length:X2} {content}";
    }

    private static byte[] CreateAnswer(byte[] request, byte[] part, byte[] continuation)
    {
        int length = 2 + part.Length + 1 + continuation.Length;
        return [0x07, request[1], request[2], (byte)(length >> 8), (byte)length, (byte)(part.Length >> 8), (byte)part.Length, .. part, (byte)continuation.Length, .. continuation];
    }

    private static byte[] Hex(string text) => Convert.FromHexString(text.Replace(" ", ""));

    #endregion
}