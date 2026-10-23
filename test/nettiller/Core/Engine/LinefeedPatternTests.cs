// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of <see cref="TerminalSpec.LinefeedPattern"/>: a platform names the character sequences that end a line, and the engine turns each into one line separator.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinefeedPatternTests
{
	private const string DOUBLE_RETURN_SEQUENCES = @"\r{2}\n\r?|\r\n";

	// The forms of a platform that also ends lines with a line feed and a return, longest first.
	private const string REVERSED_SEQUENCES = @"\r\r\n\r|\r\r\n|\r\n\r|\r\n|\n\r";

	// Every form of both expressions, returns and line feeds that end no line among them, and text at the end so that nothing is left waiting.
	private const string MIXED_LINE_ENDS = "a\n\rb\r\n\rc\r\r\n\rd\re\nf\r\r\ng\n\r\nh\r\r\r\ni\n\r\n\rj";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Regex Sequences(string pattern) => new(pattern, RegexOptions.None, TimeSpan.FromSeconds(5));

	private async Task<string> ReadInPiecesAsync(string[] pieces, string separator, Regex? sequences)
	{
		await using ScriptedDeviceTransport transport = new(_time);
		ReadEngine engine = new(transport, _time, new PatternCache()) { LineEndExpression = sequences, OutputNewLine = separator };
		StringBuilder read = new();
		foreach (string piece in pieces)
		{
			transport.Emit(piece);
			read.Append(await engine.ReadAvailableAsync(1000, Ct));
		}

		return read.ToString();
	}

	/// <summary>
	/// Verifies that the sequences of the platform replace the ones of the engine: the long sequence is one line end, and a line feed followed by a carriage return is two.
	/// </summary>
	/// <param name="input">The raw text.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("a\r\r\n\rb", "a\nb")]
	[InlineData("a\r\r\nb", "a\nb")]
	[InlineData("a\r\nb", "a\nb")]
	[InlineData("a\rb", "a\nb")]
	[InlineData("a\n\rb", "a\n\nb")]
	[InlineData("plain", "plain")]
	public void ReplaceLineEnds_WithTheSequencesOfAPlatform_ReplacesOnlyThose(string input, string expected)
	{
		// Act
		string result = TerminalText.ReplaceLineEnds(input, "\n", Sequences(DOUBLE_RETURN_SEQUENCES));

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a separator other than a line feed is used for every match of the pattern and for every carriage return that no match takes, as it is for the line end of the engine.
	/// </summary>
	[Fact]
	public void ReplaceLineEnds_WithAPatternAndACustomSeparator_ReplacesTheMatchesAndTheReturnsTheyLeave()
	{
		// Act
		string result = TerminalText.ReplaceLineEnds("a\r\r\n\rb\rc", "|", Sequences(DOUBLE_RETURN_SEQUENCES));

		// Assert
		Assert.Equal("a|b|c", result);
	}

	/// <summary>
	/// Verifies that the engine applies the pattern to everything it reads, so the long sequence does not leave a blank line in the text a caller gets.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithThePattern_ReadsEachLineOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("first\r\r\n\rsecond\r\r\n\rswitch#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { LineEndExpression = Sequences(DOUBLE_RETURN_SEQUENCES) };
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = "#$", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("first\nsecond\nswitch#", result.Text);
	}

	/// <summary>
	/// Verifies that a line end of the platform counts once wherever the arrivals cut it, also when one ends exactly on it.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	[Theory]
	[InlineData("first\r", "\r\n\rswitch#")]
	[InlineData("first\r\r", "\n\rswitch#")]
	[InlineData("first\r\r\n", "\rswitch#")]
	[InlineData("first\r\r\n\r", "switch#")]
	public async Task ReadAsync_WithThePatternAndASplitLineEnd_ReadsItOnce(string first, string second)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(first);
		transport.EmitAfter(TimeSpan.FromMilliseconds(200), second);
		ReadEngine engine = new(transport, _time, new PatternCache()) { LineEndExpression = Sequences(DOUBLE_RETURN_SEQUENCES) };
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = "#$", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("first\nswitch#", result.Text);
	}

	/// <summary>
	/// Verifies that two arrivals read as one piece would, wherever the text is cut and also when it arrives character by character, whatever the separator and the line ends.
	/// </summary>
	/// <param name="separator">The line separator of the cleaned text.</param>
	/// <param name="pattern">The platform expression, or an empty string for the built-in line end.</param>
	[Theory]
	[InlineData("\n", "")]
	[InlineData("\r\n", "")]
	[InlineData("|", "")]
	[InlineData("\n", REVERSED_SEQUENCES)]
	[InlineData("\r\n", REVERSED_SEQUENCES)]
	[InlineData("|", REVERSED_SEQUENCES)]
	[InlineData("\n", DOUBLE_RETURN_SEQUENCES)]
	[InlineData("\r\n", DOUBLE_RETURN_SEQUENCES)]
	[InlineData("|", DOUBLE_RETURN_SEQUENCES)]
	public async Task ReadAvailableAsync_WhereverTheTextIsCut_ReadsAsOnePiece(string separator, string pattern)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(pattern);
		Regex? sequences = pattern.Length == 0 ? null : Sequences(pattern);
		string expected = TerminalText.ReplaceLineEnds(MIXED_LINE_ENDS, separator, sequences);
		List<string[]> cuts = [.. Enumerable.Range(1, MIXED_LINE_ENDS.Length - 1).Select(static at => new[] { MIXED_LINE_ENDS[..at], MIXED_LINE_ENDS[at..] })];
		cuts.Add([.. MIXED_LINE_ENDS.Select(static character => character.ToString())]);

		foreach (string[] pieces in cuts)
		{
			// Act
			string result = await ReadInPiecesAsync(pieces, separator, sequences);

			// Assert
			Assert.Equal(expected, result);
		}
	}

	/// <summary>
	/// Verifies that a line end made of a line feed and a return is one separator also when the separator is not a line feed, whether an arrival ends on it or cuts it in two.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	[Theory]
	[InlineData("x\n\r", "y")]
	[InlineData("x\n", "\ry")]
	public async Task ReadAvailableAsync_WithALineFeedAndReturnEndAndAnotherSeparator_ReadsItOnce(string first, string second)
	{
		// Act
		string result = await ReadInPiecesAsync([first, second], "\r\n", Sequences(REVERSED_SEQUENCES));

		// Assert
		Assert.Equal("x\r\ny", result);
	}

	/// <summary>
	/// Verifies that the pattern does not apply while the normalization of line feeds is off.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTheNormalizationOff_KeepsTheRawText()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("first\r\r\n\rswitch#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { ReplaceLineEnds = false, LineEndExpression = Sequences(DOUBLE_RETURN_SEQUENCES) };
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = "#$", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("first\r\r\n\rswitch#", result.Text);
	}

	/// <summary>
	/// Verifies that a pattern that matches the plain line end, does not match the empty string, and compiles is accepted.
	/// </summary>
	/// <param name="pattern">The expression.</param>
	[Theory]
	[InlineData(DOUBLE_RETURN_SEQUENCES)]
	[InlineData(@"\r\n")]
	[InlineData(@"\r*\n\r?")]
	public void Validate_WithAPatternThatMatchesTheLineEnd_FindsNoProblem(string pattern)
	{
		// Arrange
		TerminalSpec spec = new() { LinefeedPattern = pattern };
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Terminal", violations);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an expression that does not compile, that matches the empty string, or that leaves the plain line end alone is reported, each with the path of the field.
	/// </summary>
	/// <param name="pattern">The expression.</param>
	[Theory]
	[InlineData("(")]
	[InlineData("")]
	[InlineData(@"\r*")]
	[InlineData(@"\r\r\n")]
	[InlineData(@"\n\r")]
	public void Validate_WithAPatternThatCannotBeUsed_ReportsIt(string pattern)
	{
		// Arrange
		TerminalSpec spec = new() { LinefeedPattern = pattern };
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Terminal", violations);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal("Terminal.LinefeedPattern", violation.Path);
	}

	/// <summary>
	/// Verifies that no pattern, the default, is no problem.
	/// </summary>
	[Fact]
	public void Validate_WithoutAPattern_FindsNoProblem()
	{
		// Arrange
		TerminalSpec spec = new();
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Terminal", violations);

		// Assert
		Assert.Empty(violations);
	}
}
