// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the limits and the failure modes of the read engine: the one output limit, truncation, a closed channel, cancellation, and the clean-up of each chunk.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ReadEngineLimitTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	// A regression that keeps a cancelled read waiting fails the test after this long instead of hanging the run.
	private static readonly TimeSpan _guard = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ReadPattern Prompt() => ReadEngineMatchingTests.Prompt();

	private ReadEngine NewEngine(ScriptedDeviceTransport transport) => new(transport, _time, new PatternCache());

	/// <summary>
	/// Verifies that a read that collects more than its limit ends with the text up to the limit, marked truncated, and the rest is dropped.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheTextPassesTheLimit_ReturnsTheTextUpToItMarkedTruncated()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(new string('x', 150));
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 100 };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(100, result.Text.Length);
		Assert.Null(result.Matched);
		Assert.Equal(0, engine.RetainedLength);
	}

	/// <summary>
	/// Verifies that the limit applies even when the end of the output is in the chunk that crosses it.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenThePromptIsInTheChunkThatCrossesTheLimit_StillTruncates()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(new string('x', 120) + "\r\nrouter#");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 100 };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.Truncated);
	}

	/// <summary>
	/// Verifies that the limit counts the cleaned text once: line breaks that shrink when they are normalized do not count twice or as raw bytes.
	/// </summary>
	[Fact]
	public async Task ReadAsync_CountsTheCleanedTextAgainstTheLimit()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(string.Concat(Enumerable.Repeat("a\r\n", 40)) + "router#");
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 90 };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.False(result.Truncated);
		Assert.Equal(87, result.Text.Length);
	}

	/// <summary>
	/// Verifies that a transport that reports its own limit (the inbox) ends the read as truncated too.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheTransportReportsItsLimit_ReturnsTruncated()
	{
		// Arrange
		await using LimitTransport transport = new();
		ReadEngine engine = new(transport, _time, new PatternCache());
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(string.Empty, result.Text);
	}

	/// <summary>
	/// Verifies that the failure of the transport is kept when its limit ends a read, so the caller can report the limit that was reached, and that it is handed out once.
	/// </summary>
	[Fact]
	public async Task TakeTransportOverflow_AfterAReadThatEndedAtTheLimitOfTheTransport_ReturnsTheFailureOnce()
	{
		// Arrange
		await using LimitTransport transport = new();
		ReadEngine engine = new(transport, _time, new PatternCache());
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);
		DeviceOutputLimitExceededException? first = engine.TakeTransportOverflow();
		DeviceOutputLimitExceededException? second = engine.TakeTransportOverflow();

		// Assert
		Assert.True(result.Truncated);
		Assert.NotNull(first);
		Assert.Equal(10, first.Limit);
		Assert.Null(second);
	}

	/// <summary>
	/// Verifies that a read which ends at its own limit leaves nothing for the caller to take, because the limit that was reached is the one of the read.
	/// </summary>
	[Fact]
	public async Task TakeTransportOverflow_AfterAReadThatEndedAtItsOwnLimit_ReturnsNull()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(new string('x', 150));
		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 100 };

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.Truncated);
		Assert.Null(engine.TakeTransportOverflow());
	}

	/// <summary>
	/// Verifies that the failure of an earlier read is forgotten when the next read starts, so a later limit of the read itself is never reported as the one of the transport.
	/// </summary>
	[Fact]
	public async Task TakeTransportOverflow_WhenALaterReadSucceeds_ForgetsTheEarlierFailure()
	{
		// Arrange
		await using LimitTransport transport = new();
		ReadEngine engine = new(transport, _time, new PatternCache());
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout };
		_ = await engine.ReadAsync(spec, Ct);
		transport.Overflowing = false;
		transport.Pending = "router#";

		// Act
		ReadResult second = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.False(second.Truncated);
		Assert.NotNull(second.Matched);
		Assert.Null(engine.TakeTransportOverflow());
	}

	/// <summary>
	/// Verifies that a channel the device closed ends the read with a read failure once the text that arrived with the close has been read.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheChannelClosesBeforeAMatch_ThrowsAfterReadingWhatArrived()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("partial output");
		transport.Close();
		ReadEngine engine = NewEngine(transport);

		// Act
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct).AsTask());

		// Assert
		Assert.Contains("closed", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("partial output", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a match which arrived together with the close is still returned.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenThePromptArrivesWithTheClose_ReturnsIt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("logout\r\nrouter#");
		transport.Close();
		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal("logout\nrouter#", result.Text);
	}

	/// <summary>
	/// Verifies that a token which is already cancelled ends the read at once.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithACancelledToken_ThrowsOperationCanceledException()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		ReadEngine engine = NewEngine(transport);
		using CancellationTokenSource source = new();
		await source.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, source.Token).AsTask());
	}

	/// <summary>
	/// Verifies that terminal control sequences are removed from what the engine reads when the platform asks for it, and kept otherwise.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_RemovesEscapeSequencesOnlyWhenEnabled()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("\u001b[?2004l\r6.8.0-generic\r\n\u001b[?2004hnettiller@linux01:~$ ");
		ReadEngine engine = NewEngine(transport);
		engine.RemoveEscapeSequences = true;

		// Act
		string stripped = await engine.ReadAvailableAsync(1000, Ct);
		transport.Emit("\u001b[1mbold\u001b[0m");
		engine.RemoveEscapeSequences = false;
		string raw = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("\n6.8.0-generic\nnettiller@linux01:~$ ", stripped);
		Assert.Equal("\u001b[1mbold\u001b[0m", raw);
	}

	/// <summary>
	/// Verifies that line feed normalization can be switched off and then returns the text as it was received.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_WithNormalizationOff_ReturnsTheRawText()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r\nb\rc");
		ReadEngine engine = NewEngine(transport);
		engine.ReplaceLineEnds = false;

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("a\r\nb\rc", text);
	}

	/// <summary>
	/// Verifies that a cancellation is seen well before a long timeout, also by a transport whose wait ignores the token.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenCancelledOverATransportThatIgnoresTokens_EndsLongBeforeTheTimeout()
	{
		// Arrange
		await using StubbornTransport transport = new();
		ReadEngine engine = new(transport, _time, new PatternCache());
		using CancellationTokenSource source = new();
		Task<ReadResult> read = engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = TimeSpan.FromHours(1) }, source.Token).AsTask();

		// Act
		await source.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(_guard, Ct));
		Assert.InRange(transport.LongestWait, TimeSpan.FromTicks(1), TimeSpan.FromSeconds(1));
	}

	private sealed class LimitTransport : IDeviceTransport
	{
		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public bool Overflowing { get; set; } = true;

		public string Pending { get; set; } = string.Empty;

		public string ReadAvailable()
		{
			if (Overflowing)
			{
				throw new DeviceOutputLimitExceededException("The transport dropped output.") { Limit = 10 };
			}

			string text = Pending;
			Pending = string.Empty;
			return text;
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>A transport whose waits do not observe their token, like a carrier that cannot interrupt a blocked call.</summary>
	private sealed class StubbornTransport : IDeviceTransport
	{
		public TimeSpan LongestWait { get; private set; }

		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => string.Empty;

		public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			if (timeout > LongestWait)
			{
				LongestWait = timeout;
			}

			await Task.Delay(timeout, CancellationToken.None).ConfigureAwait(false);
			return false;
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
