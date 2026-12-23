using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class CanResponseTests
{
    #region Constants

    // Calibration IDs of two ECUs, from the ELM327 datasheet.
    private const string TwoEcus = "7E8 10 13 49 04 01 35 36 30\r7E8 21 32 38 39 34 39 41 43\r7E9 10 13 49 04 01 35 36 30\r7E8 22 00 00 00 00 00 00 31\r"
                                 + "7E9 21 32 38 39 35 34 41 43\r7E9 22 00 00 00 00 00 00 00\r\r";

    private const string TwoEcusMessages = "7E8:49040135363032383934394143000000000000 7E9:49040135363032383935344143000000000000";

    #endregion

    #region Methods

    [TestMethod]
    [DataRow("7E8 06 41 00 BE 3F B8 13 00\r\r", "7E8:4100BE3FB813")]
    [DataRow("7E8 03 41 05 46 00 00 00 00\r\r", "7E8:410546")]
    [DataRow("7E8 03 41 05 46\r\r", "7E8:410546")]
    [DataRow("7E8064100BE3FB81300\r\r", "7E8:4100BE3FB813")]
    [DataRow("7e8 03 41 05 4f\r\n\r\n", "7E8:41054F")]
    [DataRow("18 DA F1 10 03 41 05 46 00 00 00 00\r\r", "18DAF110:410546")]
    [DataRow("18DAF1100341054600000000\r\r", "18DAF110:410546")]
    [DataRow("7E8 06 41 00 BE 3F B8 13 00\r7E9 06 41 00 80 10 80 00 00\r\r", "7E8:4100BE3FB813 7E9:410080108000")]
    [DataRow("18 DA F1 10 03 41 05 46\r18 DA F1 1D 03 41 05 47\r\r", "18DAF110:410546 18DAF11D:410547")]
    [DataRow("SEARCHING...\r7E8 03 41 05 46\r\r", "7E8:410546")]
    [DataRow("SEARCHING...7E8 03 41 05 46\r\r", "7E8:410546")]
    [DataRow("7E8 30 00 00\r7E8 03 41 05 46\r\r", "7E8:410546")]
    [DataRow("!ACT ALERT\r7E8 03 41 05 46\r\r", "7E8:410546")]
    [DataRow(TwoEcus, TwoEcusMessages)]
    public void Reads_the_messages_of_all_ecus(string answer, string expected) => AssertParsed(expected, null, answer);

    [TestMethod]
    [DataRow(8)]
    [DataRow(13)]
    [DataRow(14)]
    [DataRow(20)]
    [DataRow(130)]
    [DataRow(4095)]
    public void Joins_messages_of_any_length(int length)
    {
        byte[] data = [.. Enumerable.Range(0, length).Select(x => (byte)(x * 7))];

        AssertParsed($"7E8:{Convert.ToHexString(data)}", null, string.Join('\r', Split("7E8", data)));
        AssertParsed($"18DAF110:{Convert.ToHexString(data)}", null, string.Join('\r', Split("18DAF110", data)));
    }

    [TestMethod]
    public void Joins_frames_that_are_out_of_order_or_repeated()
    {
        byte[] data = [.. Enumerable.Range(0, 200).Select(x => (byte)x)];
        List<string> frames = Split("7E8", data);
        for (int i = 1; i < frames.Count - 3; i += 4)
            (frames[i], frames[i + 3]) = (frames[i + 3], frames[i]);

        frames.Insert(5, frames[3]);

        AssertParsed($"7E8:{Convert.ToHexString(data)}", null, string.Join('\r', frames));
    }

    [TestMethod]
    [DataRow("7E8 10 14 49 02 01 31 44 34\r7E8 21 47 50 30 30 52 35 35\r\r", DisplayName = "Last frame is missing")]
    [DataRow("7E8 10 14 49 02 01 31 44 34\r7E8 22 42 31 32 33 34 35 36\r\r", DisplayName = "Middle frame is missing")]
    [DataRow("7E8 21 47 50 30 30 52 35 35\r7E8 22 42 31 32 33 34 35 36\r\r", DisplayName = "First frame is missing")]
    [DataRow("7E8 10 14 49 02 01 31 44 34\r7E8 21 47 50 30 30 52 35 35\r7E8 22 42 31 32\r\r", DisplayName = "Last frame is too short")]
    [DataRow("7E8 10 14 49 02 01 31 44\r7E8 21 47 50 30 30 52 35 35\r7E8 22 42 31 32 33 34 35 36\r\r", DisplayName = "First frame is too short")]
    [DataRow("7E8 10 03 41 0D 32 00 00 00\r\r", DisplayName = "First frame with an impossible length")]
    [DataRow("7E8 06 41 00 BE 3F\r\r", DisplayName = "Single frame is too short")]
    [DataRow("7E8 00 41 00\r\r", DisplayName = "Single frame without data")]
    [DataRow("7E8 06 41 00 BE 3F B8 1\r\r", DisplayName = "Cut off within a byte")]
    [DataRow("18 DA F1 10 06 41 00 BE 3F B8 1\r\r", DisplayName = "Cut off within a byte, 29 bit")]
    [DataRow("7E8 46 41 00 BE 3F B8 13 00\r\r", DisplayName = "Unknown frame type")]
    [DataRow("8E8 03 41 0D 32\r\r", DisplayName = "11 bit ID is too large")]
    [DataRow("28 DA F1 10 03 41 0D 32\r\r", DisplayName = "29 bit ID is too large")]
    [DataRow("7E8 06 41 00 BE 3F B8 13 00 7E9 06 41 00 80 10 80 00 00\r\r", DisplayName = "Line end is missing")]
    [DataRow("7E8\r\r", DisplayName = "Only the ID")]
    [DataRow("014\r\r", DisplayName = "Length without headers")]
    [DataRow("7E8 03 41 0D 32 <DATA ERROR\r\r", DisplayName = "Marked by the adapter")]
    [DataRow("7E8 03 41 0D 32 <RX ERROR\r\r", DisplayName = "Marked by the adapter, CAN")]
    public void Reports_damaged_answers(string answer)
    {
        AssertParsed(string.Empty, ObdError.DataError, answer);

        // It must not get lost if another ECU has answered.
        AssertParsed("7EA:410D32", ObdError.DataError, $"7EA 03 41 0D 32\r{answer}");
        AssertParsed("7EA:410D32", ObdError.DataError, $"{answer}\r7EA 03 41 0D 32\r");
    }

    [TestMethod]
    public void Reports_a_message_that_is_replaced_by_the_next_one()
        => AssertParsed("7E8:4902013144344750303052353542313233343536", ObdError.DataError,
                        "7E8 10 14 49 02 01 31 44 34\r7E8 10 14 49 02 01 31 44 34\r7E8 21 47 50 30 30 52 35 35\r7E8 22 42 31 32 33 34 35 36\r\r");

    [TestMethod]
    [DataRow("NO DATA", ObdError.NoData)]
    [DataRow("SEARCHING...\rUNABLE TO CONNECT", ObdError.UnableToConnect)]
    [DataRow("SEARCHING...UNABLE TO CONNECT", ObdError.UnableToConnect)]
    [DataRow("CAN ERROR", ObdError.BusError)]
    [DataRow("BUS ERROR", ObdError.BusError)]
    [DataRow("BUS BUSY", ObdError.BusError)]
    [DataRow("FB ERROR", ObdError.BusError)]
    [DataRow("DATA ERROR", ObdError.DataError)]
    [DataRow("BUFFER FULL", ObdError.BufferFull)]
    [DataRow("SEARCHING...\rSTOPPED", ObdError.Interrupted)]
    [DataRow("?", ObdError.UnknownCommand)]
    [DataRow("LV RESET", ObdError.AdapterReset)]
    [DataRow("NO DATA\rLV RESET", ObdError.AdapterReset)]
    [DataRow("ERR94", ObdError.AdapterReset)]
    [DataRow("\r\rELM327 v2.2", ObdError.AdapterReset)]
    [DataRow("ERR71", ObdError.AdapterFailure)]
    [DataRow("HELLO", ObdError.UnexpectedResponse)]
    [DataRow("OK", ObdError.UnexpectedResponse)]
    [DataRow("", ObdError.UnexpectedResponse)]
    [DataRow("ACT ALERT", ObdError.UnexpectedResponse)]
    [DataRow("7E8 03 7F 01 12", ObdError.Rejected)]
    [DataRow("7E8 03 7F 01 78", ObdError.Rejected)]
    [DataRow("7E8 03 7F 02 12", ObdError.UnexpectedResponse)]
    [DataRow("7E8 02 7F 01", ObdError.UnexpectedResponse)]
    [DataRow("7E8 03 41 0C 32", ObdError.UnexpectedResponse)]
    [DataRow("7E8 01 41", ObdError.UnexpectedResponse)]
    public void Tells_the_reason_if_there_is_no_answer(string answer, ObdError expected)
    {
        ObdException exception = Assert.ThrowsExactly<ObdException>(() => Parse(answer).GetAnswers(0x01, [0x0D]));

        Assert.AreEqual(expected, exception.Error);
        Assert.AreEqual(answer.Length == 0 ? null : answer, exception.Response);
        Assert.IsFalse(string.IsNullOrWhiteSpace(exception.Message));
    }

    [TestMethod]
    public void Names_the_ecu_and_the_code_of_a_rejection()
    {
        ObdException exception = Assert.ThrowsExactly<ObdException>(() => Parse("18 DA F1 10 03 7F 01 22\r\r").GetAnswers(0x01, [0x0D]));

        Assert.Contains("18DAF110", exception.Message);
        Assert.Contains("0x22", exception.Message);
    }

    [TestMethod]
    [DataRow("7E8 03 41 0D 32\r7E9 03 41 0D 33\r\r", "7E8:32 7E9:33")]
    [DataRow("7E8 03 41 0D 32\rSTOPPED\r\r", "7E8:32")]
    [DataRow("7E8 03 41 0D 32\rSOMETHING ELSE\r\r", "7E8:32")]
    [DataRow("7E9 03 7F 01 12\r7E8 03 41 0D 32\r\r", "7E8:32")]
    [DataRow("7E8 03 41 0C 11\r7E8 03 41 0D 32\r\r", "7E8:32")]
    [DataRow("7E8 02 41 0D\r\r", "7E8:")]
    public void Returns_only_the_answers_to_the_request(string answer, string expected) => Assert.AreEqual(expected, Format(Parse(answer).GetAnswers(0x01, [0x0D])));

    [TestMethod]
    public void Returns_answers_without_parameters() => Assert.AreEqual("7E8:020301", Format(Parse("7E8 04 43 02 03 01\r\r").GetAnswers(0x03, [])));

    [TestMethod]
    [DataRow("7E8 03 7F 01 78\r7E8 03 41 0D 32\r\r", "7E8:410D32")]
    [DataRow("7E8 03 7F 01 78\r7E9 03 41 0D 33\r7E8 03 7F 01 78\r7E8 03 41 0D 32\r\r", "7E9:410D33 7E8:410D32")]
    [DataRow("7E8 03 7F 01 78\r7E8 03 7F 01 12\r\r", "7E8:7F0112")]
    [DataRow("7E8 03 7F 01 78\r7E9 03 41 0D 33\r\r", "7E8:7F0178 7E9:410D33")]
    public void Skips_the_request_for_more_time(string answer, string expected) => AssertParsed(expected, null, answer);

    [TestMethod]
    [DataRow(TwoEcus)]
    [DataRow("18 DA F1 10 10 14 49 02 01 31 44 34\r18 DA F1 10 21 47 50 30 30 52 35 35\r18 DA F1 1D 06 41 00 BE 3F B8 13 00\r18 DA F1 10 22 42 31 32 33 34 35 36\r\r")]
    [DataRow("7E8101449020131443\r7E82147503030523535\r7E9064100BE3FB81300\r7E82242313233343536\r\r")]
    public void Never_returns_a_cut_off_message(string answer)
    {
        string[] complete = Format(Parse(answer).Messages).Split(' ');

        for (int length = 0; length <= answer.Length; length++)
            foreach (string message in Format(Parse(answer[..length]).Messages).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                Assert.Contains(message, complete);
    }

    [TestMethod]
    public void Survives_random_input()
    {
        Random random = new(1);
        string[] parts = [.. TwoEcus.Split('\r'), "18 DA F1 10 03 41 05 46", "7E8 1F FF 00 00 00 00 00 00", "7E8 2F 00 00 00 00 00 00 00", "NO DATA", "SEARCHING...", "?", "<", "ERR", "7F", " ", "\n"];

        for (int i = 0; i < 100_000; i++)
        {
            byte[] answer = Encoding.Latin1.GetBytes(string.Join('\r', random.GetItems(parts, random.Next(8))));
            for (int j = random.Next(4); (j > 0) && (answer.Length > 0); j--)
                answer[random.Next(answer.Length)] = (byte)(random.Next(2) == 0 ? random.Next(256) : "0123456789ABCDEF\r"[random.Next(17)]);

            AssertConsistent(answer);

            random.NextBytes(answer);
            AssertConsistent(answer);
        }
    }

    private static void AssertConsistent(byte[] answer)
    {
        ObdResponse response = ResponseParser.ParseCan(answer);
        foreach (EcuMessage message in response.Messages)
            Assert.IsFalse(message.Data.IsEmpty);

        try
        {
            Assert.IsNotEmpty(response.GetAnswers(0x09, [0x04]));
        }
        catch (ObdException)
        {
            // The only exception that is allowed.
        }
    }

    private static void AssertParsed(string expectedMessages, ObdError? expectedError, string answer)
    {
        ObdResponse response = Parse(answer);

        Assert.AreEqual(expectedMessages, Format(response.Messages));
        Assert.AreEqual(expectedError, response.Error);
    }

    private static ObdResponse Parse(string answer) => ResponseParser.ParseCan(Encoding.Latin1.GetBytes(answer));

    private static string Format(IEnumerable<EcuMessage> messages) => string.Join(' ', messages.Select(x => $"{x.Ecu:X}:{Convert.ToHexString(x.Data.Span)}"));

    // Splits a message into frames, as an ECU does. The last frame is filled up.
    private static List<string> Split(string id, byte[] data)
    {
        List<string> frames = [$"{id}{0x1000 | data.Length:X4}{Convert.ToHexString(data[..6])}"];
        for (int offset = 6; offset < data.Length; offset += 7)
            frames.Add($"{id}2{frames.Count % 16:X}{Convert.ToHexString(data.AsSpan(offset, Math.Min(7, data.Length - offset))).PadRight(14, 'A')}");

        return frames;
    }

    #endregion
}