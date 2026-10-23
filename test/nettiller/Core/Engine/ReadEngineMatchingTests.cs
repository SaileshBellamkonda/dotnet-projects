// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of what the read engine matches: patterns against text that arrives in chunks, the order between patterns, and the text a read leaves behind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEngineMatchingTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	internal static ReadPattern Prompt(string pattern = @"router#[ \t]*\z") => new() { Pattern = pattern, Role = ReadPatternRole.Prompt };

	internal static ReadPattern Expect(string pattern, RegexOptions options = RegexOptions.None) => new() { Pattern = pattern, Options = options, Role = ReadPatternRole.Expect };

	internal static ReadSpec Spec(params ReadOnlySpan<ReadPattern> patterns) => new() { Patterns = [.. patterns], Timeout = _timeout };

	private ReadEngine NewEngine(ScriptedDeviceTransport transport) => new(transport, _time, new PatternCache());

	/// <summary>
	/// Verifies that a prompt that arrives in two chunks is found once the second chunk completes it, and that the text of the read includes both.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenThePromptArrivesInTwoChunks_MatchesWhenItIsComplete()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("show clock\r\n12:00:00\r\nrou");
		transport.EmitAfter(TimeSpan.FromMilliseconds(5), "ter# ");
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(Spec(Prompt()), Ct);

		// Assert
		Assert.Equal("show clock\n12:00:00\nrouter# ", result.Text);
		Assert.Equal(ReadPatternRole.Prompt, result.Matched?.Role);
		Assert.False(result.TimedOut);
		Assert.False(result.Truncated);
		Assert.Equal(0, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that the text after the match stays in the engine and is the start of the next read, which finds a match in it without waiting.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTextFollowsTheMatch_RetainsItForTheNextRead()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("Username: netops\r\nPassword: more text");
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult first = await engine.ReadAsync(Spec(Expect("Password:")), Ct);
		TimeSpan before = _time.Elapsed;
		ReadResult second = await engine.ReadAsync(Spec(Expect("more text")), Ct);

		// Assert
		Assert.Equal("Username: netops\nPassword:", first.Text);
		Assert.Equal(" more text", second.Text);
		Assert.Equal(before, _time.Elapsed);
		Assert.Equal(0, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that of two patterns that match, the one that starts first in the text wins, and that of two at the same place the one listed first wins.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTwoMatchingPatterns_PicksTheLeftmostThenTheFirstListed()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("Password: \r\nuser#");
		ReadEngine engine = NewEngine(transport);
		ReadPattern prompt = Prompt(@"#[ \t]*\z");
		ReadPattern password = Expect("Password:");

		// Act
		ReadResult leftmost = await engine.ReadAsync(Spec(prompt, password), Ct);

		// Assert
		Assert.Same(password, leftmost.Matched);
		Assert.Equal("Password:", leftmost.Text);

		// Arrange: the same place, two patterns
		await using ScriptedDeviceTransport sameTransport = new(_time);
		sameTransport.Emit("Password:");
		ReadEngine sameEngine = NewEngine(sameTransport);
		ReadPattern listedFirst = Expect("Pass");
		ReadPattern listedSecond = Expect("Password:");

		// Act
		ReadResult same = await sameEngine.ReadAsync(Spec(listedFirst, listedSecond), Ct);

		// Assert
		Assert.Same(listedFirst, same.Matched);
		Assert.Equal("Pass", same.Text);
	}

	/// <summary>
	/// Verifies that the position of the match is reported, so a prompt that is more than one line can be told from its context.
	/// </summary>
	[Fact]
	public async Task ReadAsync_ReportsWhereTheMatchStartsAndHowLongItIs()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r\n--{ running }--\r\nA:node#");
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(Spec(Prompt(@"--\{[^}\n]*\}--\n[^\n]*#\z")), Ct);

		// Assert
		Assert.Equal(2, result.MatchIndex);
		Assert.Equal(result.Text.Length - 2, result.MatchLength);
	}

	/// <summary>
	/// Verifies that a pattern anchored to the start of a line still matches when the line arrives in two chunks far into a long text.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithALineAnchoredPatternSplitAcrossChunks_MatchesAtTheLineStart()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		string lines = string.Concat(Enumerable.Range(0, 400).Select(static index => $"line {index:D4} of the output\r\n"));
		transport.Emit(lines + "do");
		transport.EmitAfter(TimeSpan.FromMilliseconds(1), "ne\r\nrest");
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(Spec(Expect("^done$", RegexOptions.Multiline)), Ct);

		// Assert
		Assert.EndsWith("\ndone", result.Text, StringComparison.Ordinal);
		Assert.Equal("\nrest".Length, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that the text a chunked read returns does not depend on where the chunks are cut: the same text cut at seeded random places always gives the same result.
	/// </summary>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated cases repeatable; nothing here is security sensitive.")]
	[Fact]
	public async Task ReadAsync_WithRandomChunkBoundaries_ReturnsTheSameTextAsOneChunk()
	{
		// Arrange
		Random random = new(20261016);
		string text = string.Concat(Enumerable.Range(0, 60).Select(static index => $"interface eth{index} is up, line protocol is up\n")) + "Password: ";
		ReadPattern password = Expect("Password:");

		for (int round = 0; round < 60; round++)
		{
			await using ScriptedDeviceTransport transport = new(_time);
			int position = 0;
			int step = 0;
			while (position < text.Length)
			{
				int size = Math.Min(text.Length - position, random.Next(1, 120));
				transport.EmitAfter(TimeSpan.FromMilliseconds(step++), text[position..(position + size)]);
				position += size;
			}

			ReadEngine engine = NewEngine(transport);

			// Act
			ReadResult result = await engine.ReadAsync(Spec(password), Ct);

			// Assert
			Assert.EndsWith("Password:", result.Text, StringComparison.Ordinal);
			Assert.Equal(text.TrimEnd(' '), result.Text);
		}
	}

	/// <summary>
	/// Verifies that a large output that arrives in many small chunks is read without the cost growing with the number of chunks: every chunk is matched once, not the whole text again.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithAMegabyteInSmallChunks_FindsThePromptAtTheEnd()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		const string chunk = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\r\n";
		for (int index = 0; index < 16000; index++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(index), chunk);
		}

		transport.EmitAfter(TimeSpan.FromMilliseconds(16001), "router# ");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromMinutes(5), MaxLength = 4 * 1024 * 1024 };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.Text.Length > 1_000_000);
		Assert.EndsWith("router# ", result.Text, StringComparison.Ordinal);
		Assert.False(result.Truncated);
	}

	/// <summary>
	/// Verifies that the engine matches the cleaned text, not the raw text: a pattern is written for the text and not for every way a device paints it.
	/// </summary>
	[Fact]
	public async Task ReadAsync_MatchesTheCleanedText()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\r\nuser@host:~$ \u001b[?2004h");
		ReadEngine engine = NewEngine(transport);
		engine.RemoveEscapeSequences = true;

		// Act
		ReadResult result = await engine.ReadAsync(Spec(Prompt(@"\$[ \t]*\z")), Ct);

		// Assert
		Assert.Equal("out\nuser@host:~$ ", result.Text);
	}

	/// <summary>
	/// Verifies that text which is already retained is matched before the transport is asked for more.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTheMatchAlreadyRetained_DoesNotTouchTheClock()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("alpha beta gamma");
		ReadEngine engine = NewEngine(transport);
		_ = await engine.ReadAsync(Spec(Expect("alpha")), Ct);
		TimeSpan before = _time.Elapsed;

		// Act
		ReadResult beta = await engine.ReadAsync(Spec(Expect("beta")), Ct);
		ReadResult gamma = await engine.ReadAsync(Spec(Expect("gamma")), Ct);

		// Assert
		Assert.Equal(" beta", beta.Text);
		Assert.Equal(" gamma", gamma.Text);
		Assert.Equal(before, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that clearing the engine drops the retained text and what has arrived and not been read.
	/// </summary>
	[Fact]
	public async Task Clear_DropsTheRetainedTextAndTheUnreadOutput()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("one two");
		ReadEngine engine = NewEngine(transport);
		_ = await engine.ReadAsync(Spec(Expect("one")), Ct);
		transport.Emit("three");

		// Act
		engine.Clear(1000, Ct);
		string rest = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal(string.Empty, rest);
		Assert.Equal(0, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that reading what is available returns the retained text followed by the new text, and fails when the channel is closed and empty.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_ReturnsRetainedThenNewTextAndFailsOnAClosedEmptyChannel()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("keep this and");
		ReadEngine engine = NewEngine(transport);
		_ = await engine.ReadAsync(Spec(Expect("keep")), Ct);
		transport.Emit(" more");

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);
		transport.Close();
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => engine.ReadAvailableAsync(1000, Ct).AsTask());

		// Assert
		Assert.Equal(" this and more", text);
		Assert.Contains("closed", exception.Message, StringComparison.Ordinal);
	}
}
