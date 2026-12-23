using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;

namespace OBD.NET.Tests.Protocol;

/// <summary>
/// Tests the protocols that are older than CAN. The checksums are added by the tests, except where a complete message is known.
/// </summary>
[TestClass]
public class SerialResponseTests
{
    #region Constants

    // The VIN example of the ELM327 datasheet.
    private static readonly string[] Vin = ["49 02 01 00 00 00 31", "49 02 02 44 34 47 50", "49 02 03 30 30 52 35", "49 02 04 35 42 31 32", "49 02 05 33 34 35 36"];
    private const string VinMessage = "49020000003144344750303052353542313233343536";

    private const string J1850Header = "48 6B 10 ";
    private const string Iso9141Header = "48 6B 10 ";
    private const string KwpHeader = "87 F1 10 ";

    #endregion

    #region Methods

    [TestMethod]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 FA\r48 6B 18 41 00 80 10 80 00 C0\r\r", "10:4100BE3EB811 18:410080108000", DisplayName = "Datasheet")]
    [DataRow("486B104100BE3EB811FA\r486B18410080108000C0\r\r", "10:4100BE3EB811 18:410080108000", DisplayName = "Without spaces")]
    [DataRow("SEARCHING...\r486b104100be3eb811fa\r\n\r\n", "10:4100BE3EB811", DisplayName = "Lower case, line feeds")]
    [DataRow("SEARCHING...48 6B 10 41 00 BE 3E B8 11 FA\r\r", "10:4100BE3EB811", DisplayName = "In the same line")]
    [DataRow("48 6B 10 7F 22 12 22 12 45\r\r", "10:7F22122212", DisplayName = "Recorded in a car")]
    public void Reads_known_j1850_messages(string answer, string expected) => AssertParsed(expected, null, ResponseParser.ParseJ1850(GetBytes(answer)));

    [TestMethod]
    [DataRow("68 6A F1 01 00 C4\r\r", "F1:0100", DisplayName = "ISO 9141-2")]
    [DataRow("C1 33 F1 3E 23\r\r", "F1:3E", DisplayName = "KWP")]
    [DataRow("C133F13E23\r\r", "F1:3E", DisplayName = "Without spaces")]
    [DataRow("80 F1 10 03 41 0D 32 04\r\r", "10:410D32", DisplayName = "KWP with a separate length")]
    [DataRow("BUS INIT: ...OK\r48 6B 10 41 0D 32 43\r\r", "10:410D32", DisplayName = "Slow initialization")]
    [DataRow("BUS INIT: OK\r83 F1 10 41 0D 32 04\r\r", "10:410D32", DisplayName = "Fast initialization")]
    [DataRow("BUS INIT: ...OK83 F1 10 41 0D 32 04\r\r", "10:410D32", DisplayName = "In the same line")]
    public void Reads_known_k_line_messages(string answer, string expected) => AssertParsed(expected, null, ResponseParser.ParseKLine(GetBytes(answer)));

    [TestMethod]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(255)]
    public void Reads_long_kwp_messages(int length)
    {
        byte[] data = [.. Enumerable.Range(0x61, length).Select(x => (byte)x)];
        string header = length < 64 ? $"{0x80 | length:X2}F110" : $"80F110{length:X2}";

        AssertParsed($"10:{Convert.ToHexString(data)}", null, ParseKLine(header + Convert.ToHexString(data)));
    }

    [TestMethod]
    [DataRow(true, J1850Header)]
    [DataRow(false, Iso9141Header)]
    [DataRow(false, KwpHeader)]
    public void Joins_numbered_messages(bool isJ1850, string header)
    {
        string[] lines = [.. Vin.Select(x => header + x)];

        AssertParsed($"10:{VinMessage}", null, Parse(isJ1850, lines));
        AssertParsed($"10:{VinMessage}", null, Parse(isJ1850, [.. lines.Reverse()]));
        AssertParsed($"10:{VinMessage}", null, Parse(isJ1850, [.. lines, lines[2]]));
    }

    [TestMethod]
    public void Joins_numbered_messages_of_every_ecu()
    {
        string[] lines = [.. Vin.SelectMany(x => new[] { "48 6B 10 " + x, "48 6B 18 " + x })];

        AssertParsed($"10:{VinMessage} 18:{VinMessage}", null, ParseJ1850(lines));
    }

    [TestMethod]
    public void Joins_the_largest_possible_answer()
    {
        string[] lines = [.. Enumerable.Range(1, 255).Select(x => $"48 6B 10 49 04 {x:X2} {x:X2} 00 00 01")];

        AssertParsed($"10:4904{string.Concat(Enumerable.Range(1, 255).Select(x => $"{x:X2}000001"))}", null, ParseJ1850(lines));
    }

    [TestMethod]
    public void Does_not_mix_different_types()
        => AssertParsed("10:490401020304 10:490605060708", null, ParseJ1850("48 6B 10 49 04 01 01 02 03 04", "48 6B 10 49 06 01 05 06 07 08"));

    [TestMethod]
    public void Removes_the_number_of_the_supported_types()
        => Assert.AreEqual("10:54000000", Format(ParseJ1850("48 6B 10 49 00 01 54 00 00 00").GetAnswers(0x09, [0x00])));

    [TestMethod]
    public void Keeps_messages_without_numbers()
    {
        AssertParsed("10:490105", null, ParseJ1850("48 6B 10 49 01 05"));
        AssertParsed("10:43010301040105 10:43010600000000", null, ParseJ1850("48 6B 10 43 01 03 01 04 01 05", "48 6B 10 43 01 06 00 00 00 00"));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Reports_a_missing_message(int index)
    {
        List<string> lines = [.. Vin.Select(x => J1850Header + x)];
        lines.RemoveAt(index);

        AssertParsed(string.Empty, ObdError.DataError, ParseJ1850([.. lines]));
        AssertParsed("18:410D32", ObdError.DataError, ParseJ1850([.. lines, "48 6B 18 41 0D 32"]));
    }

    [TestMethod]
    public void Reports_contradicting_messages()
        => Assert.AreEqual(ObdError.DataError, ParseJ1850("48 6B 10 49 04 01 01 02 03 04", "48 6B 10 49 04 01 01 02 03 05").Error);

    [TestMethod]
    public void Reports_a_message_with_the_number_zero()
    {
        AssertParsed(string.Empty, ObdError.DataError, ParseJ1850("48 6B 10 49 04 00 01 02 03 04"));
        AssertParsed(string.Empty, ObdError.DataError, ParseJ1850("48 6B 10 49 04 00 01 02 03 04", "48 6B 10 49 04 02 01 02 03 04"));
    }

    [TestMethod]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 FA", true)]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 C9", false)]
    [DataRow("86 F1 10 41 00 BE 3E B8 11 8D", false)]
    public void Reports_every_changed_or_missing_digit(string line, bool isJ1850)
    {
        AssertParsed("10:4100BE3EB811", null, ParseRaw(isJ1850, line));

        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == ' ')
                continue;

            AssertParsed(string.Empty, ObdError.DataError, ParseRaw(isJ1850, line.Remove(i, 1)));
            foreach (char digit in "0123456789ABCDEF".Where(x => x != line[i]))
                AssertParsed(string.Empty, ObdError.DataError, ParseRaw(isJ1850, $"{line[..i]}{digit}{line[(i + 1)..]}"));
        }
    }

    [TestMethod]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 FA48 6B 18 41 00 80 10 80 00 C0", true, DisplayName = "Line end is missing")]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 C9", true, DisplayName = "Checksum of another protocol")]
    [DataRow("48 6B 10 41 00 BE 3E B8 11 FA", false, DisplayName = "Checksum of J1850")]
    [DataRow("48 6B 10 C3", false, DisplayName = "Without data")]
    [DataRow("80 F1 10 00 81", false, DisplayName = "Length of 0")]
    [DataRow("84 F1 10 41 0D 32 05", false, DisplayName = "Length is too large")]
    [DataRow("82 F1 10 41 0D 32 03", false, DisplayName = "Length is too small")]
    [DataRow("03 F1 10 41 0D 32 84", false, DisplayName = "Header without addresses")]
    [DataRow("48 6B 10 01 01 01 01 01 01 01 01 01 CC", false, DisplayName = "Too long")]
    [DataRow("41 0D 32", false, DisplayName = "Without headers")]
    [DataRow("48", false, DisplayName = "Only one byte")]
    [DataRow("48 6B 10 41 0D 32 43 <DATA ERROR", false, DisplayName = "Marked by the adapter")]
    public void Reports_damaged_messages(string line, bool isJ1850) => AssertParsed(string.Empty, ObdError.DataError, ParseRaw(isJ1850, line));

    [TestMethod]
    public void Reports_a_line_that_is_longer_than_any_message()
        => AssertParsed(string.Empty, ObdError.DataError, ParseRaw(false, new string('0', 10_000)));

    [TestMethod]
    [DataRow("BUS INIT: ...ERROR", ObdError.UnableToConnect)]
    [DataRow("BUS INIT: ERROR", ObdError.UnableToConnect)]
    [DataRow("BUS INIT: ...OK\rNO DATA", ObdError.NoData)]
    [DataRow("BUS INIT: ...STOPPED", ObdError.Interrupted)]
    [DataRow("BUS INIT: ...\rSTOPPED", ObdError.Interrupted)]
    [DataRow("BUS INIT: ...OK", ObdError.UnexpectedResponse)]
    [DataRow("BUS BUSY", ObdError.BusError)]
    [DataRow("NO DATA", ObdError.NoData)]
    [DataRow("83 F1 10 7F 01 12 16", ObdError.Rejected)]
    [DataRow("83 F1 10 7F 01 78 7C", ObdError.Rejected)]
    [DataRow("83 F1 10 41 0C 32 03", ObdError.UnexpectedResponse)]
    public void Tells_the_reason_if_there_is_no_answer(string answer, ObdError expected)
    {
        ObdException exception = Assert.ThrowsExactly<ObdException>(() => ParseRaw(false, answer).GetAnswers(0x01, [0x0D]));

        Assert.AreEqual(expected, exception.Error);
    }

    [TestMethod]
    public void Finds_the_code_of_a_j1850_rejection()
    {
        ObdException exception = Assert.ThrowsExactly<ObdException>(() => ParseJ1850("48 6B 10 7F 22 11 22 12").GetAnswers(0x22, [0x11, 0x22]));

        Assert.AreEqual(ObdError.Rejected, exception.Error);
        Assert.Contains("0x12", exception.Message);
    }

    [TestMethod]
    public void Skips_the_request_for_more_time()
    {
        AssertParsed("10:410D32", null, ParseKLine("83 F1 10 7F 01 78", "83 F1 10 41 0D 32"));
        AssertParsed("10:490401020304", null, ParseKLine("83 F1 10 7F 09 78", "87 F1 10 49 04 01 01 02 03 04"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Survives_random_input(bool isJ1850)
    {
        Random random = new(1);
        string[] parts = [.. Vin.Select(x => AddChecksum(isJ1850, J1850Header + x)), .. Vin.Select(x => AddChecksum(isJ1850, KwpHeader + x)),
                          "BUS INIT: ...OK", "BUS INIT", "BUS INIT: ", "SEARCHING...BUS INIT: ...", "NO DATA", "80 F1 10", "80 F1 10 00", "<", " ", "\n"];

        for (int i = 0; i < 100_000; i++)
        {
            byte[] answer = GetBytes(string.Join('\r', random.GetItems(parts, random.Next(8))));
            for (int j = random.Next(4); (j > 0) && (answer.Length > 0); j--)
                answer[random.Next(answer.Length)] = (byte)(random.Next(2) == 0 ? random.Next(256) : "0123456789ABCDEF\r"[random.Next(17)]);

            AssertConsistent(isJ1850, answer);

            random.NextBytes(answer);
            AssertConsistent(isJ1850, answer);
        }
    }

    private static void AssertConsistent(bool isJ1850, byte[] answer)
    {
        ObdResponse response = isJ1850 ? ResponseParser.ParseJ1850(answer) : ResponseParser.ParseKLine(answer);
        foreach (EcuMessage message in response.Messages)
            Assert.IsFalse(message.Data.IsEmpty);

        try
        {
            Assert.IsNotEmpty(response.GetAnswers(0x09, [0x02]));
        }
        catch (ObdException)
        {
            // The only exception that is allowed.
        }
    }

    private static void AssertParsed(string expectedMessages, ObdError? expectedError, ObdResponse response)
    {
        Assert.AreEqual(expectedMessages, Format(response.Messages));
        Assert.AreEqual(expectedError, response.Error);
    }

    private static ObdResponse ParseJ1850(params string[] lines) => Parse(true, lines);

    private static ObdResponse ParseKLine(params string[] lines) => Parse(false, lines);

    private static ObdResponse Parse(bool isJ1850, string[] lines) => ParseRaw(isJ1850, string.Join('\r', lines.Select(x => AddChecksum(isJ1850, x))) + "\r\r");

    private static ObdResponse ParseRaw(bool isJ1850, string answer) => isJ1850 ? ResponseParser.ParseJ1850(GetBytes(answer)) : ResponseParser.ParseKLine(GetBytes(answer));

    private static byte[] GetBytes(string answer) => Encoding.Latin1.GetBytes(answer);

    private static string Format(IEnumerable<EcuMessage> messages) => string.Join(' ', messages.Select(x => $"{x.Ecu:X}:{Convert.ToHexString(x.Data.Span)}"));

    private static string AddChecksum(bool isJ1850, string message)
    {
        byte[] bytes = Convert.FromHexString(message.Replace(" ", string.Empty));
        int checksum = isJ1850 ? 0xFF : bytes.Sum(x => x) & 0xFF;
        if (isJ1850)
        {
            // Works bit by bit, to be independent of the implementation in the library.
            foreach (bool bit in bytes.SelectMany(x => Enumerable.Range(0, 8).Select(i => ((x >> (7 - i)) & 1) != 0)))
                checksum = ((checksum << 1) & 0xFF) ^ (((checksum & 0x80) != 0) != bit ? 0x1D : 0);

            checksum ^= 0xFF;
        }

        return $"{message} {checksum:X2}";
    }

    #endregion
}