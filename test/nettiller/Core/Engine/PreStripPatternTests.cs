// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of <see cref="TerminalSpec.PreStripPattern"/>: the matches of the expression are removed from what the device prints before its escape sequences are.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PreStripPatternTests
{
	// A word the device draws and takes back with an erase-line sequence.
	private const string ERASED_WORD = @"wait\x1B\[2K";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a match, which names an escape sequence, is removed with it, and that the other sequences go afterwards as usual.
	/// </summary>
	/// <returns>A task that completes when the text was asserted.</returns>
	[Fact]
	public async Task ReadAsync_WithAnExpression_RemovesItsMatchesBeforeTheEscapeSequences()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("wait\u001b[2Kout\u001b[31m wait\r\nrouter>");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true, PreStripPattern = new Regex(ERASED_WORD, RegexOptions.None, _timeout) };
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = ">$", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out wait\nrouter>", result.Text);
	}

	/// <summary>
	/// Verifies that the expression is not applied while escape sequences are kept.
	/// </summary>
	/// <returns>A task that completes when the text was asserted.</returns>
	[Fact]
	public async Task ReadAsync_WhileEscapeSequencesStay_LeavesTheMatches()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("wait\u001b[2Kout\r\nrouter>");
		ReadEngine engine = new(transport, _time, new PatternCache()) { PreStripPattern = new Regex(ERASED_WORD, RegexOptions.None, _timeout) };
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = ">$", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("wait\u001b[2Kout\nrouter>", result.Text);
	}

	/// <summary>
	/// Verifies that an expression is a problem on a platform that does not remove escape sequences, when it is not a valid expression and when it matches the empty string.
	/// </summary>
	/// <param name="pattern">The expression.</param>
	/// <param name="removesEscapeSequences">Whether the platform removes escape sequences.</param>
	[Theory]
	[InlineData("x", false)]
	[InlineData("(", true)]
	[InlineData("x*", true)]
	[InlineData("", true)]
	public void Validate_WithAnExpressionThatCannotBeUsed_ReportsIt(string pattern, bool removesEscapeSequences)
	{
		// Arrange
		TerminalSpec spec = new() { RemovesEscapeSequences = removesEscapeSequences, PreStripPattern = pattern };
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Terminal", violations);

		// Assert
		Assert.Contains(violations, static violation => violation.Path == "Terminal.PreStripPattern");
	}

	/// <summary>
	/// Verifies that a platform sets no expression unless it says so, and that a usable one is accepted together with the removal of escape sequences.
	/// </summary>
	[Fact]
	public void Validate_WithAUsableExpression_FindsNoProblem()
	{
		// Arrange
		TerminalSpec spec = new() { RemovesEscapeSequences = true, PreStripPattern = ERASED_WORD };
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Terminal", violations);

		// Assert
		Assert.Null(new TerminalSpec().PreStripPattern);
		Assert.Empty(violations);
	}
}
