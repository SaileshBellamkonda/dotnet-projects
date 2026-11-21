// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region Tolerant

	/// <summary>
	/// Verifies that tolerant mode accepts a write that differs from the recorded one in what a device does not read, and answers it: the line ending, a terminal escape sequence, a run of spaces or tabs and the spaces at the start and the end of a line, with the write
	/// in one call or cut into pieces (the pieces are joined with a vertical bar here, which is in no text), whichever side holds the difference.
	/// </summary>
	/// <param name="recorded">The recorded write.</param>
	/// <param name="written">The pieces that the session writes, joined with a vertical bar.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show version\n", "show version\r\n")]
	[InlineData("show version\n", "show version\r")]
	[InlineData("show version\r\n", "show version\n")]
	[InlineData("show version\r\n", "show version\r")]
	[InlineData("show version\r", "show version\n")]
	[InlineData("show version\n", "show version\r|\n")]
	[InlineData("show version\n", "show version|\r\n")]
	[InlineData("a\r\nb\r\n", "a\nb\n")]
	[InlineData("a\nb\n", "a\r\nb\r")]
	[InlineData("a\n\nb\n", "a\n\rb\n")]
	[InlineData("a\n\nb\n", "a\n\r|b\n")]
	[InlineData("a\n\nb\n", "a\n|\rb\n")]
	[InlineData("show version\n", "\u001b[1mshow\u001b[0m version\n")]
	[InlineData("show version\n", "show \u001b[38;5;196mversion\u001b[0m\n")]
	[InlineData("show version\n", "\u001b[2Kshow version\u001b[K\n")]
	[InlineData("show version\n", "\u001b[2 qshow version\n")]
	[InlineData("show version\n", "\u001b[3@show version\n")]
	[InlineData("show version\n", "\u001b[1;31;4mshow version\u001b[~\n")]
	[InlineData("show version\n", "\u001b[?25lshow version\n")]
	[InlineData("show version\n", "\u001b[1/mshow version\n")]
	[InlineData("show version\n", "show \u001b|[1mversion\n")]
	[InlineData("show version\n", "show \u001b[|1mversion\n")]
	[InlineData("show version\n", "show \u001b[1|mversion\n")]
	[InlineData("show version\n", "show version\u001b|[K\n")]
	[InlineData("show version\n", "show version\u001b[|K\n")]
	[InlineData("\u001b[1mshow\u001b[0m version\n", "show version\n")]
	[InlineData("show version\n", "show\u001b[0m \u001b[1m version\n")]
	[InlineData("show version\n", "show   version\n")]
	[InlineData("show version\n", "show\tversion\n")]
	[InlineData("show version\n", "show \t \t version\n")]
	[InlineData("show   version\n", "show version\n")]
	[InlineData("show\tversion\n", "show version\n")]
	[InlineData("show version\n", "  show version\n")]
	[InlineData("show version\n", "\tshow version\n")]
	[InlineData("show version\n", "show version  \n")]
	[InlineData("show version\n", "show version\t\r\n")]
	[InlineData("  show version  \n", "show version\n")]
	[InlineData("a\nb\n", "a\n  b\n")]
	[InlineData("a\nb\n", "a  \nb\n")]
	[InlineData("show version\n", "show   |version\n")]
	[InlineData("show version\n", "show|   version\n")]
	[InlineData("show version\n", "show version |\n")]
	[InlineData("show version\n", "show version  |\n")]
	[InlineData("a\nb\n", "a\n|  b\n")]
	[InlineData("show version", "show version  ")]
	[InlineData("show version ", "show version")]
	[InlineData("show\u001bE version\n", "show\u001bE  version\n")]
	[InlineData("show version\u001b\n", "show version\u001b\u001b|[K\n")]
	public async Task WriteAsync_ADifferenceThatADeviceDoesNotRead_IsStillTheRecordedWriteInTolerantMode(string recorded, string written)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(written);
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, recorded), R(20, "answer\r\n")]);

		// Act
		foreach (string piece in written.Split('|'))
		{
			await transport.WriteAsync(piece, Ct);
		}

		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.True(data);
		Assert.Equal("answer\r\n", transport.ReadAvailable());
		Assert.Equal(written.Replace("|", string.Empty, StringComparison.Ordinal), string.Concat(transport.Writes));
	}

	/// <summary>
	/// Verifies that tolerant mode is not lenient about the text itself: another letter, another case, a missing word and a space that the recording does not have are each a mismatch.
	/// </summary>
	/// <param name="written">The text that is written.</param>
	[Theory]
	[InlineData("show versions\n")]
	[InlineData("Show version\n")]
	[InlineData("show\n")]
	[InlineData("showversion\n")]
	[InlineData("show version now\n")]
	[InlineData("show v ersion\n")]
	[InlineData("show \u001b[31mversio\u001b[0mm\n")]
	[InlineData("show version\u001bO\n")]
	public async Task WriteAsync_ADifferenceInTheText_IsAMismatchInTolerantMode(string written)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, "show version\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, written);

		// Assert
		Assert.Equal(ReplayMode.Tolerant, mismatch.Mode);
		Assert.StartsWith("Replay mismatch (tolerant mode); writes accepted so far: 0.\n", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the diff of tolerant mode shows the compared text, with the line endings, the escape sequences and the spaces already normalized on both sides, so the line that differs is the line that was compared.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ADifferenceInTolerantMode_ShowsTheNormalizedTextOfBothSides()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, "  \u001b[1mshow\u001b[0m   version\r\nnext\r\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "show\t verzion  \r\n");

		// Assert
		Assert.Equal("Replay mismatch (tolerant mode); writes accepted so far: 0.\n- expected: show version\n+ actual:   show verzion\n  first difference at line 1, column 9", mismatch.Message);
	}

	/// <summary>
	/// Verifies that a difference in a line that is not finished yet is found at once, in tolerant mode, and not when its line ending arrives: the written text so far has to be a prefix of the recorded text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ADifferenceInAnUnfinishedLine_IsFoundAtOnce()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, "show version\n")]);
		await transport.WriteAsync("show ver", Ct);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "z");

		// Assert
		Assert.Equal("Replay mismatch (tolerant mode); writes accepted so far: 1.\n- expected: show version\n+ actual:   show verz\n  first difference at line 1, column 9", mismatch.Message);
	}

	/// <summary>
	/// Verifies that the diff points at the first character that differs when the written line is shorter than the recorded one, so that the line feed that the session wrote is the character that differs, in both modes that compare text.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict)]
	[InlineData(ReplayMode.Tolerant)]
	public async Task WriteAsync_ALineThatEndsBeforeTheRecordedOne_PointsAtItsLineEnding(ReplayMode mode)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, "one\nshow version\n")]);
		await transport.WriteAsync("one\n", Ct);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "show\n");

		// Assert
		Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Replay mismatch ({(mode == ReplayMode.Strict ? "strict" : "tolerant")} mode); writes accepted so far: 1.\n- expected: show version\n+ actual:   show\n  first difference at line 2, column 5"), mismatch.Message);
	}

	/// <summary>
	/// Verifies that the reads that follow a write in tolerant mode are held back until the write is complete in the normalized text: a trailing space or an unfinished line ending does not complete a line that the recording ends with a line feed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineWithoutItsEndingYet_DoesNotReleaseTheAnswerBeforeTheEnding()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, "show version\n"), R(20, "answer\r\n")]);

		// Act
		await transport.WriteAsync("show version  ", Ct);
		bool early = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(100), Ct);
		await transport.WriteAsync("\r", Ct);
		bool late = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(100), Ct);

		// Assert
		Assert.False(early);
		Assert.True(late);
	}

	private const string ESCAPES = "\u001b[1;31mshow \u001b[?25l\u001b[2 q\u001b[1/mversion\u001b[K\n";

	/// <summary>
	/// Verifies that a terminal escape sequence that is cut into two calls, at any position (after the escape character, after the bracket, among the parameters, among the intermediate characters, before the final character), is removed as one in tolerant and in fuzzy mode and does not make
	/// a difference: the incomplete end of what was written is held out of the comparison until the next call completes it.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Tolerant)]
	[InlineData(ReplayMode.Fuzzy)]
	public async Task WriteAsync_AnEscapeSequenceCutIntoTwoCallsAtAnyPosition_IsStillTheRecordedWrite(ReplayMode mode)
	{
		for (int cut = 1; cut < ESCAPES.Length; cut++)
		{
			// Arrange
			ReplayTransport transport = Open(mode, [W(10, "show version\n"), R(20, "answer\r\n")]);

			// Act
			await transport.WriteAsync(ESCAPES[..cut], Ct);
			await transport.WriteAsync(ESCAPES[cut..], Ct);
			bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

			// Assert
			Assert.True(data, "Cut at " + cut);
			Assert.Equal("answer\r\n", transport.ReadAvailable());
		}
	}

	/// <summary>
	/// Verifies that the same text written one character at a time, so that every escape sequence is cut at every position at once, is the recorded write in tolerant and in fuzzy mode.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Tolerant)]
	[InlineData(ReplayMode.Fuzzy)]
	public async Task WriteAsync_TextWrittenOneCharacterAtATime_IsStillTheRecordedWrite(ReplayMode mode)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, "show version\n"), R(20, "answer\r\n")]);

		// Act
		foreach (char character in ESCAPES)
		{
			await transport.WriteAsync(character.ToString(), Ct);
		}

		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.True(data);
		Assert.Equal("answer\r\n", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that an escape sequence that the stream ends in the middle of is dropped: it is no text, so the line before it is complete at its line ending, and a line that is not yet ended stays incomplete, in tolerant and in fuzzy mode.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="written">The text that is written.</param>
	/// <param name="complete"><see langword="true"/> when the recorded write is complete after it.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Tolerant, "show version\n\u001b", true)]
	[InlineData(ReplayMode.Tolerant, "show version\n\u001b[", true)]
	[InlineData(ReplayMode.Tolerant, "show version\n\u001b[1;3", true)]
	[InlineData(ReplayMode.Tolerant, "show version\n\u001b[2 ", true)]
	[InlineData(ReplayMode.Tolerant, "show version\u001b[", false)]
	[InlineData(ReplayMode.Fuzzy, "show version\n\u001b", true)]
	[InlineData(ReplayMode.Fuzzy, "show version\n\u001b[1;3", true)]
	[InlineData(ReplayMode.Fuzzy, "show version\u001b[", false)]
	public async Task WriteAsync_AnEscapeSequenceThatTheStreamEndsIn_IsDropped(ReplayMode mode, string written, bool complete)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, "show version\n"), R(20, "answer\r\n")]);

		// Act
		await transport.WriteAsync(written, Ct);
		bool data = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(100), Ct);

		// Assert
		Assert.Equal(complete, data);
	}

	/// <summary>
	/// Verifies what is not a sequence that tolerant mode removes, also when the text is cut into calls: the single-shift sequence, the operating system command, the choice of a character set and an escape sequence that is cut off by a line feed stay in the text and are a mismatch, at the call that makes them so.
	/// </summary>
	/// <param name="written">The text that is written, in calls that are separated by a vertical bar.</param>
	[Theory]
	[InlineData("show version\u001bO\n")]
	[InlineData("show version\u001b|O\n")]
	[InlineData("\u001b]0;title\u0007show version\n")]
	[InlineData("\u001b|]0;title\u0007|show version\n")]
	[InlineData("\u001b(Bshow version\n")]
	[InlineData("\u001b|(B|show version\n")]
	[InlineData("show version\u001b[\n")]
	[InlineData("show version\u001b[|\n")]
	[InlineData("show version\u001b[1;3\n")]
	[InlineData("show version\u001b|[1;3|\n")]
	public async Task WriteAsync_AnEscapeThatIsNotASequenceTheModeRemoves_StaysInTheTextAndIsAMismatch(string written)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Tolerant, [W(10, "show version\n")]);

		// Act
		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(async () =>
		{
			foreach (string piece in written.Split('|'))
			{
				await transport.WriteAsync(piece, Ct);
			}
		});

		// Assert
		Assert.Equal(ReplayMode.Tolerant, mismatch.Mode);
	}

	#endregion
}
