// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of how the read engine combines the two clean-up steps of <see cref="TerminalText"/>: control sequences are taken out of an arrival first, line ends are normalized after that as part of the stream the arrival
/// belongs to, and which return string each step uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEngineTerminalTextTests
{
	private const string ESC = "\u001b";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ReadSpec PromptSpec() => new() { Patterns = [new ReadPattern { Pattern = @"router#[ \t]*\z", Role = ReadPatternRole.Prompt }], Timeout = _timeout };

	private static async Task<string> ReadAsync(ReadEngine engine) => (await engine.ReadAsync(PromptSpec(), Ct)).Text;

	/// <summary>
	/// Verifies that an escape sequence in front of a line end leaves the line end as one break.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTheEscapeSequenceBeforeTheLineEnd_YieldsOneLineBreak()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a" + ESC + "[K\r\r\nrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true };

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal("a\nrouter#", text);
	}

	/// <summary>
	/// Verifies that sequences between the returns of one line end, as a device that moves its cursor while it ends a line sends them, leave one line break.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithSequencesInsideALineEnd_YieldsOneLineBreak()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r" + ESC + "[9999B\r" + ESC + "[9999B\r\nrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true };

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal("a\nrouter#", text);
	}

	/// <summary>
	/// Verifies that a return after a line end breaks the line once more, also when a sequence stands between them, as a shell that switches a mode before its return sends it.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASequenceAndAReturnAfterALineEnd_BreaksTheLineAgain()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r\n" + ESC + "[?2004l\rrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true };

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal("a\n\nrouter#", text);
	}

	/// <summary>
	/// Verifies that the text of lines a sequence moves between stays apart, and that every line break, sent as one by the device or left by a sequence, reads as the separator.
	/// </summary>
	/// <param name="enterSequence">The line break the engine writes for a sequence.</param>
	/// <param name="separator">The line separator of the cleaned text.</param>
	[Theory]
	[InlineData("\n", "\n")]
	[InlineData("\r", "\n")]
	[InlineData("\r\n", "\n")]
	[InlineData("\n", "|")]
	public async Task ReadAsync_WithNextLineAndInsertLine_KeepsTheLinesApart(string enterSequence, string separator)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a" + ESC + "Eb" + ESC + "[Lc\r\nrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true, EnterSequence = enterSequence, OutputNewLine = separator };

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal(string.Join(separator, "a", "b", "c", "router#"), text);
	}

	/// <summary>
	/// Verifies that with the normalization off a sequence leaves the return string as it is.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithANextLineEscapeAndNormalizationOff_LeavesTheReturnString()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a" + ESC + "Eb\r\nrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache()) { RemoveEscapeSequences = true, ReplaceLineEnds = false, EnterSequence = "\r" };

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal("a\rb\r\nrouter#", text);
	}

	/// <summary>
	/// Verifies that a prompt repainted with a bare return stands on a line of its own.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithAPromptRepaintedByAReturn_KeepsItApartFromTheData()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("data\rrouter#");
		ReadEngine engine = new(transport, _time, new PatternCache());

		// Act
		string text = await ReadAsync(engine);

		// Assert
		Assert.Equal("data\nrouter#", text);
	}
}
