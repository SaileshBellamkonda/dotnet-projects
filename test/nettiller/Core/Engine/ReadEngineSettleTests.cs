// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the timing rules of the read engine: pattern first and then settle, the last prompt wins, prompts that arrive in pieces, quiet reads, and the absolute timeout.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEngineSettleTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ReadPattern Prompt(string pattern = @"router#[ \t]*\z") => ReadEngineMatchingTests.Prompt(pattern);

	private ReadEngine NewEngine(ScriptedDeviceTransport transport) => new(transport, _time, new PatternCache());

	/// <summary>
	/// Verifies that a read with no settle time ends at the first match, without waiting for the channel to go quiet.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithNoSettle_EndsAtTheFirstMatchAtOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), "\r\nrouter#");
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal("out\nrouter#", result.Text);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a prompt the device repaints a moment later is seen, and the last prompt wins.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASettle_ReevaluatesLateDataAndTheLastPromptWins()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), "\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(120), "\r\nrouter#");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nrouter#\nrouter#\nrouter#", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(320), _time.Elapsed);
		Assert.Equal(0, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that text after the match which is not a match stays in the engine for the next read, and the read still ends after the quiet period.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASettle_KeepsLateTextThatIsNotAMatchForTheNextRead()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), "\r\n[redraw]");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nrouter#", result.Text);
		Assert.Equal("\n[redraw]".Length, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that the settle never extends a read past its absolute timeout, however long the device keeps printing.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithASettle_NeverRunsPastTheAbsoluteTimeout()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("router#");
		for (int index = 1; index <= 100; index++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(100 * index), "\r\nrouter#");
		}

		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = TimeSpan.FromSeconds(2) };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.False(result.TimedOut);
		Assert.Equal(TimeSpan.FromSeconds(2), _time.Elapsed);
		Assert.EndsWith("router#", result.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a prompt that is read in pieces is assembled, so the read does not end in the middle of the prompt line.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenThePromptLineArrivesInPieces_WaitsForTheNextPiece()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nroot@host:~");
		transport.EmitAfter(TimeSpan.FromMilliseconds(120), "# ");
		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~")], AssemblePrompt = true, Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nroot@host:~# ", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(120), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that without assembly the same read ends in the middle of the prompt line, which is what assembly is for.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithoutAssembly_EndsAtTheFirstPiece()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nroot@host:~");
		transport.EmitAfter(TimeSpan.FromMilliseconds(120), "# ");
		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~")], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nroot@host:~", result.Text);
	}

	/// <summary>
	/// Verifies that the assembly gives up after a piece does not arrive in time, and does not wait longer in total than the cap.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheRestOfThePromptNeverArrives_GivesUpAfterThePieceWait()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nroot@host:~");
		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~")], AssemblePrompt = true, Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nroot@host:~", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(250), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a prompt which keeps arriving in pieces is waited for at most the total allowance.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenPiecesKeepComing_StopsAtTheTotalAllowance()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("root@host:~");
		for (int index = 1; index <= 40; index++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(200 * index), "x");
		}

		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~")], AssemblePrompt = true, Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(_time.Elapsed <= TimeSpan.FromSeconds(2));
		Assert.StartsWith("root@host:~", result.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a prompt line which already ends in a terminator is not waited for.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenThePromptLineEndsInATerminator_DoesNotWait()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("root@host:~# ");
		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~")], AssemblePrompt = true, Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		Assert.Equal("root@host:~# ", result.Text);
	}

	/// <summary>
	/// Verifies that a read which runs out of time returns what it collected, marks the result, and leaves the text in the engine.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheTimeRunsOut_ReturnsTimedOutAndKeepsTheText()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("still working");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromSeconds(3) };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Null(result.Matched);
		Assert.Equal("still working", result.Text);
		Assert.Equal(TimeSpan.FromSeconds(3), _time.Elapsed);
		Assert.Equal("still working".Length, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that the timeout is absolute: a device that keeps trickling output does not restart it.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithADeviceThatTrickles_TimesOutAtTheAbsoluteLimit()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		for (int index = 1; index <= 20; index++)
		{
			transport.EmitAfter(TimeSpan.FromSeconds(4 * index), "tick ");
		}

		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromSeconds(10) };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Equal(TimeSpan.FromSeconds(10), _time.Elapsed);
		Assert.Equal("tick tick ", result.Text);
	}

	/// <summary>
	/// Verifies that a quiet read returns everything once the channel has been silent for the quiet period.
	/// </summary>
	[Fact]
	public async Task ReadAsync_InQuietMode_ReturnsAfterTheQuietPeriod()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a");
		transport.EmitAfter(TimeSpan.FromMilliseconds(300), "b");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Mode = ReadMode.Quiet, Settle = TimeSpan.FromMilliseconds(500), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("ab", result.Text);
		Assert.Null(result.Matched);
		Assert.Equal(TimeSpan.FromMilliseconds(800), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a quiet read of a silent channel waits for the timeout and reports it, instead of returning nothing after the quiet period.
	/// </summary>
	[Fact]
	public async Task ReadAsync_InQuietModeOnASilentChannel_TimesOut()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Mode = ReadMode.Quiet, Settle = TimeSpan.FromMilliseconds(500), Timeout = TimeSpan.FromSeconds(3) };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Equal(string.Empty, result.Text);
		Assert.Equal(TimeSpan.FromSeconds(3), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a quiet read of a device that never goes quiet ends at the absolute timeout.
	/// </summary>
	[Fact]
	public async Task ReadAsync_InQuietModeOnANeverQuietDevice_TimesOutAtTheLimit()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		for (int index = 0; index < 30; index++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(400 * index), "x");
		}

		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Mode = ReadMode.Quiet, Settle = TimeSpan.FromMilliseconds(500), Timeout = TimeSpan.FromSeconds(2) };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Equal(TimeSpan.FromSeconds(2), _time.Elapsed);
		Assert.NotEmpty(result.Text);
	}

	/// <summary>
	/// Verifies that a refusal ends the read at once, without a settle wait, so the caller can report it instead of waiting for the timeout.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithARefusalPattern_EndsAtOnceWithTheRefusal()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("Cannot exit: configuration modified\r\n");
		ReadEngine engine = NewEngine(transport);
		ReadPattern refusal = new() { Pattern = "Cannot exit", Role = ReadPatternRole.Refusal };
		ReadSpec spec = new() { Patterns = [Prompt(), refusal], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.IsRefusal);
		Assert.Equal("Cannot exit", result.Text);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a pattern that names no settle time of its own ends the read at its match, although the read settles: the question of a device that waits for its answer gets no quiet window.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheMatchedPatternNamesAZeroSettle_EndsAtTheMatchAtOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("enable\r\nPassword: ");
		ReadEngine engine = NewEngine(transport);
		ReadPattern question = ReadEngineMatchingTests.Expect(@"Password:[ \t]*\z") with { Settle = TimeSpan.Zero };
		ReadSpec spec = new() { Patterns = [question, Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Same(question, result.Matched);
		Assert.Equal("enable\nPassword: ", result.Text);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a pattern without a settle time of its own keeps the settle time of the read, also when another pattern of the read names one.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheMatchedPatternNamesNoSettle_KeepsTheSettleOfTheRead()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(120), "\r\nrouter#");
		ReadEngine engine = NewEngine(transport);
		ReadPattern question = ReadEngineMatchingTests.Expect(@"Password:[ \t]*\z") with { Settle = TimeSpan.Zero };
		ReadSpec spec = new() { Patterns = [question, Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nrouter#\nrouter#", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(320), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that the settle time follows the match: a prompt opens the window of the read, and a question that arrives within it ends the read at once, without a second window.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenALaterMatchNamesAZeroSettle_EndsTheWindowAtThatMatch()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), "\r\nPassword: ");
		ReadEngine engine = NewEngine(transport);
		ReadPattern question = ReadEngineMatchingTests.Expect(@"Password:[ \t]*\z") with { Settle = TimeSpan.Zero };
		ReadSpec spec = new() { Patterns = [question, Prompt()], Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Same(question, result.Matched);
		Assert.Equal(TimeSpan.FromMilliseconds(50), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a pattern may ask for a longer settle time than the read: the read watches the channel for that time after the match.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheMatchedPatternNamesALongerSettle_WaitsForIt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nrouter#");
		transport.EmitAfter(TimeSpan.FromMilliseconds(250), "\r\nrouter#");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt() with { Settle = TimeSpan.FromMilliseconds(300) }], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nrouter#\nrouter#", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(550), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a prompt pattern without a settle time still waits for the rest of a prompt that arrives in pieces: the assembly of the prompt comes before the settle time.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenAPromptWithAZeroSettleArrivesInPieces_StillWaitsForTheNextPiece()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("out\r\nroot@host:~");
		transport.EmitAfter(TimeSpan.FromMilliseconds(120), "# ");
		ReadEngine engine = NewEngine(transport);
		engine.Assembly = new PromptAssembly("root@host:~", ["#", "$"], TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
		ReadSpec spec = new() { Patterns = [Prompt("root@host:~") with { Settle = TimeSpan.Zero }], AssemblePrompt = true, Settle = TimeSpan.FromMilliseconds(200), Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.Equal("out\nroot@host:~# ", result.Text);
		Assert.Equal(TimeSpan.FromMilliseconds(120), _time.Elapsed);
	}
}
