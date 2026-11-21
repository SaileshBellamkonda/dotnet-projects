// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region Fuzzy

	/// <summary>
	/// Verifies that a recorded line is a regular expression that has to match the whole written line: a template with a group and a digit class matches the lines it describes, and the answer of the recorded line comes back.
	/// </summary>
	/// <param name="written">The line that is written.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show interface ge-12\n")]
	[InlineData("show interface eth-3\n")]
	[InlineData("show interface ge-1234567\n")]
	public async Task WriteAsync_ALineThatATemplateMatches_IsAnsweredWithTheReadsOfThatTemplate(string written)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show interface (eth|ge)-\\d+\n"), R(20, "up\r\n")]);

		// Act
		string answer = await SayAsync(transport, written);

		// Assert
		Assert.Equal("up\r\n", answer);
	}

	/// <summary>
	/// Verifies that a template has to match the whole line and not a part of it: a template that matches the start, the end or the middle of the line only does not answer it, and a line that the template matches in part is a mismatch.
	/// </summary>
	/// <param name="template">The recorded line.</param>
	/// <param name="written">The line that is written.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show", "show version\n")]
	[InlineData("version", "show version\n")]
	[InlineData("ow ver", "show version\n")]
	[InlineData("show version", "show versions\n")]
	[InlineData("show version", "xshow version\n")]
	[InlineData("show \\d+", "show 12 now\n")]
	public async Task WriteAsync_ALineThatATemplateMatchesOnlyInPart_IsAMismatchInFuzzyMode(string template, string written)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, template + "\n"), R(20, "answer\r\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, written);

		// Assert
		Assert.Equal(ReplayMode.Fuzzy, mismatch.Mode);
		Assert.StartsWith("Replay mismatch (fuzzy mode); writes accepted so far: 0.\n", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the last recorded write is a template although no line end follows it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineOfATemplateRecordedWithoutALineEnd_IsAnswered()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show version"), R(20, "up\r\n")]);

		// Act
		string answer = await SayAsync(transport, "show version\n");

		// Assert
		Assert.Equal("up\r\n", answer);
	}

	/// <summary>
	/// Verifies that the case of a letter matters to a template: a template is not matched ignoring case.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineInAnotherCaseThanTheTemplate_IsAMismatchInFuzzyMode()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show version\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "SHOW VERSION\n");

		// Assert
		Assert.Equal("Replay mismatch (fuzzy mode); writes accepted so far: 0.\n+ actual:   SHOW VERSION\n  no recorded line matches it; recorded lines left unused: 1 of 1.", mismatch.Message);
	}

	/// <summary>
	/// Verifies that the lookup is by command and not by position: the recorded commands are answered in the order that the session writes them, whatever the recorded order was.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_TheRecordedCommandsInAnotherOrder_AreAnsweredByCommand()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "a\n"), R(20, "A\n"), W(30, "b\n"), R(40, "B\n"), W(50, "c\n"), R(60, "C\n")]);

		// Act
		string c = await SayAsync(transport, "c\n");
		string a = await SayAsync(transport, "a\n");
		string b = await SayAsync(transport, "b\n");

		// Assert
		Assert.Equal("C\n", c);
		Assert.Equal("A\n", a);
		Assert.Equal("B\n", b);
	}

	/// <summary>
	/// Verifies that a command that was recorded once and is written again is answered again with the reads of its recorded line, from the time of the second write.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ACommandRecordedOnceAndWrittenTwice_IsAnsweredTwice()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "a\n"), R(25, "A\n")]);

		// Act
		string first = await SayAsync(transport, "a\n");
		TimeSpan afterTheFirst = _time.Elapsed;
		string second = await SayAsync(transport, "a\n");

		// Assert
		Assert.Equal("A\n", first);
		Assert.Equal("A\n", second);
		Assert.Equal(TimeSpan.FromMilliseconds(15), afterTheFirst);
		Assert.Equal(TimeSpan.FromMilliseconds(30), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a command that was recorded twice with different answers gets the first answer the first time, the second answer the second time, and the second answer again every time after that.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ACommandRecordedTwiceWithDifferentAnswers_IsAnsweredInTheRecordedOrderAndThenWithTheLast()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show clock\n"), R(20, "10:00\r\n"), W(30, "show clock\n"), R(40, "10:05\r\n")]);

		// Act
		string first = await SayAsync(transport, "show clock\n");
		string second = await SayAsync(transport, "show clock\n");
		string third = await SayAsync(transport, "show clock\n");
		string fourth = await SayAsync(transport, "show clock\n");

		// Assert
		Assert.Equal("10:00\r\n", first);
		Assert.Equal("10:05\r\n", second);
		Assert.Equal("10:05\r\n", third);
		Assert.Equal("10:05\r\n", fourth);
	}

	/// <summary>
	/// Verifies that a template that is used is not skipped for a later command that it also matches when an unused template matches first: the first unused template in the recorded order answers.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ACommandThatSeveralTemplatesMatch_IsAnsweredByTheFirstUnusedOne()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show .*\n"), R(20, "any\r\n"), W(30, "show version\n"), R(40, "version\r\n")]);

		// Act
		string first = await SayAsync(transport, "show version\n");
		string second = await SayAsync(transport, "show version\n");
		string third = await SayAsync(transport, "show version\n");

		// Assert
		Assert.Equal("any\r\n", first);
		Assert.Equal("version\r\n", second);
		Assert.Equal("version\r\n", third);
	}

	/// <summary>
	/// Verifies that a command that no recorded line matches is a mismatch whose diff shows the written line and how many recorded lines are still unused, and that the unused lines are counted after some were used.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ACommandThatNoRecordedLineMatches_ThrowsTheDiffOfFuzzyMode()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "a\n"), W(20, "b\n"), W(30, "c\n")]);
		await transport.WriteAsync("b\n", Ct);
		await transport.WriteAsync("b\n", Ct);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "frobnicate now\n");

		// Assert
		Assert.Equal("Replay mismatch (fuzzy mode); writes accepted so far: 2.\n+ actual:   frobnicate now\n  no recorded line matches it; recorded lines left unused: 2 of 3.", mismatch.Message);
	}

	/// <summary>
	/// Verifies that a line is matched when its line ending is written, and that a write without one is held: it is neither answered nor refused until the rest of its line is written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AnUnfinishedLine_IsHeldUntilItsLineEnding()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show version\n"), R(20, "answer\r\n")]);

		// Act
		await transport.WriteAsync("show", Ct);
		bool held = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(100), Ct);
		string answer = await SayAsync(transport, " version\n");

		// Assert
		Assert.False(held);
		Assert.Equal("answer\r\n", answer);
	}

	/// <summary>
	/// Verifies that several lines in one write are matched line by line, each answered with the reads of its own recorded line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_SeveralLinesInOneCall_AreMatchedOneByOne()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "a\n"), R(20, "A\n"), W(30, "b\n"), R(40, "B\n")]);

		// Act
		await transport.WriteAsync("b\na\n", Ct);
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string answers = transport.ReadAvailable();

		// Assert
		Assert.Equal("B\nA\n", answers);
	}

	/// <summary>
	/// Verifies that the written line is compared after the line ending, the escape sequences and the spaces were normalized, as in tolerant mode, and the recorded line likewise.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineThatDiffersByWhatADeviceDoesNotRead_IsMatchedInFuzzyMode()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "show  \u001b[1minterface\u001b[0m \\d+\r\n"), R(20, "up\r\n")]);

		// Act
		string answer = await SayAsync(transport, "  show\tinterface   7 \r");

		// Assert
		Assert.Equal("up\r\n", answer);
	}

	/// <summary>
	/// Verifies that a recorded write that does not end its line holds the reads that follow it until its line is complete, and that the reads of every write that ends in the line come back with the line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineRecordedInSeveralWrites_IsAnsweredWithTheReadsOfAllOfThem()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "sho"), R(20, "x"), W(30, "w\n"), R(60, "y")]);

		// Act
		string answer = await SayAsync(transport, "show\n");
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string rest = transport.ReadAvailable();

		// Assert
		Assert.Equal("x", answer);
		Assert.Equal("y", rest);
	}

	/// <summary>
	/// Verifies that a recorded line that is not a regular expression refuses the recording when it is loaded, in fuzzy mode, with a fixed message that quotes nothing of it, whereas the same recording loads in the modes that read it as text.
	/// </summary>
	/// <param name="template">The recorded line.</param>
	[Theory]
	[InlineData("show (unclosed\n")]
	[InlineData("show [a-\n")]
	[InlineData("*star\n")]
	[InlineData("a{2,1}\n")]
	[InlineData("a)(b\n")]
	[InlineData("marker-line-AAAA (\n")]
	public void Constructor_WithARecordedLineThatIsNotARegularExpression_RefusesItInFuzzyMode(string template)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(template);
		IReadOnlyList<TranscriptEntry> entries = [W(10, template)];

		// Act
		InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => new ReplayTransport(Recording(entries), ReplayMode.Fuzzy, _time, SecretMasker.Empty));
		ReplayTransport strict = Open(ReplayMode.Strict, entries);
		ReplayTransport tolerant = Open(ReplayMode.Tolerant, entries);

		// Assert
		Assert.Equal("A recorded line is not a valid regular expression, so the recording cannot be replayed in fuzzy mode.", refusal.Message);
		AssertCarriesNoneOf(refusal, template.TrimEnd('\n'));
		Assert.True(strict.IsAlive);
		Assert.True(tolerant.IsAlive);
	}

	/// <summary>
	/// Verifies that a template that takes too long to match a line (a pattern that backtracks without end) is stopped by the match timeout and reported as a mismatch that says so, and not left to run: the test needs the real time of the timeout, about one second.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ATemplateThatBacktracksWithoutEnd_IsStoppedByTheMatchTimeout()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "(a+)+$\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, new string('a', 64) + "!\n");

		// Assert
		Assert.Equal("Replay mismatch (fuzzy mode); writes accepted so far: 0.\n+ actual:   " + new string('a', 64) + "!\n  matching it against a recorded line took too long.", mismatch.Message);
		AssertCarriesNoneOf(mismatch, "(a+)+$", "RegexMatchTimeout");
	}

	#endregion
}
