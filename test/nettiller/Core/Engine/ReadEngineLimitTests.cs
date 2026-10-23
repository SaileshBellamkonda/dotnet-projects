// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the limits and the failure modes of the read engine: the one output limit, truncation, a closed channel, cancellation, and the clean-up of each chunk.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEngineLimitTests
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

	/// <summary>
	/// Verifies that output whose carriage returns split no line end is read at once: no time passes.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_WithoutASplitLineEnd_ReturnsAtOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("10%\r20%\r\ndone\r");
		ReadEngine engine = NewEngine(transport);
		long start = _time.GetTimestamp();

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("10%\n20%\ndone\n", text);
		Assert.Equal(TimeSpan.Zero, _time.GetElapsedTime(start));
	}

	/// <summary>
	/// Verifies that arrivals read as they would in one piece: a line end which two of them share counts once, however far apart they are.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	/// <param name="third">The third arrival.</param>
	/// <param name="expected">The text of the read.</param>
	[Theory]
	[InlineData("a\r", "\nrouter#", "", "a\nrouter#")]
	[InlineData("a\r", "\r\nrouter#", "", "a\nrouter#")]
	[InlineData("a\r\r", "\n", "router#", "a\nrouter#")]
	[InlineData("a\r", "\r", "\nrouter#", "a\nrouter#")]
	[InlineData("a\r\n\r", "\nrouter#", "", "a\n\nrouter#")]
	[InlineData("a\n", "\r", "\nrouter#", "a\n\nrouter#")]
	[InlineData("a\r\n", "\rrouter#", "", "a\n\nrouter#")]
	[InlineData("10%\r", "router#", "", "10%\nrouter#")]
	public async Task ReadAsync_WhenALineEndIsSplitBetweenArrivals_CountsItOnce(string first, string second, string third, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(third);
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(first);
		transport.EmitAfter(TimeSpan.FromMilliseconds(200), second);
		if (third.Length > 0)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(400), third);
		}

		ReadEngine engine = NewEngine(transport);

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal(expected, result.Text);
	}

	/// <summary>
	/// Verifies that with a separator other than a line feed a split line end is one separator too, and a return that ends no line is one as well.
	/// </summary>
	/// <param name="second">The arrival after one that ends in a return.</param>
	/// <param name="expected">The text of the read.</param>
	[Theory]
	[InlineData("\nrouter#", "a|router#")]
	[InlineData("router#", "a|router#")]
	public async Task ReadAsync_WithAnotherSeparatorAndASplitArrival_ReadsAsOneArrivalWould(string second, string expected)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r");
		transport.EmitAfter(TimeSpan.FromMilliseconds(200), second);
		ReadEngine engine = NewEngine(transport);
		engine.OutputNewLine = "|";

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout }, Ct);

		// Assert
		Assert.Equal(expected, result.Text);
	}

	/// <summary>
	/// Verifies that a device which sends nothing but returns does not extend a read past its timeout or fill the engine.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenTheDeviceSendsOnlyReturns_EndsAtTheTimeout()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		for (int chunk = 1; chunk <= 30; chunk++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(100 * chunk), new string('\r', 1000));
		}

		ReadEngine engine = NewEngine(transport);
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromSeconds(2), MaxLength = 100 };
		long start = _time.GetTimestamp();

		// Act
		ReadResult result = await engine.ReadAsync(spec, Ct);

		// Assert
		Assert.True(result.TimedOut);
		Assert.Equal(spec.Timeout, _time.GetElapsedTime(start));
		Assert.Equal("\n", result.Text);
	}

	/// <summary>
	/// Verifies that returns which arrive together with the close are read with it, also when the arrival holds nothing else.
	/// </summary>
	/// <param name="arrival">The last arrival.</param>
	/// <param name="expected">The text of it.</param>
	[Theory]
	[InlineData("a\r", "a\n")]
	[InlineData("\r", "\n")]
	public async Task ReadAvailableAsync_WithReturnsThatArriveWithTheClose_ReadsThem(string arrival, string expected)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(arrival);
		transport.Close();
		ReadEngine engine = NewEngine(transport);

		// Act
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal(expected, text);
	}

	/// <summary>
	/// Verifies that a clear also discards the line end that ended the last arrival: a line feed that comes after it is a line end of its own.
	/// </summary>
	[Fact]
	public async Task Clear_AfterAnArrivalThatEndedInAReturn_ForgetsIt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("a\r");
		ReadEngine engine = NewEngine(transport);
		_ = await engine.ReadAvailableAsync(1000, Ct);

		// Act
		engine.Clear(1000, Ct);
		transport.Emit("\nrouter#");
		string text = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal("\nrouter#", text);
	}

	/// <summary>
	/// Verifies that a return which ends an arrival breaks the line at once, and that what follows adds only what it shows to be more.
	/// </summary>
	/// <param name="first">The first arrival.</param>
	/// <param name="second">The second arrival.</param>
	/// <param name="firstText">What the first read hands out.</param>
	/// <param name="secondText">What the second read hands out.</param>
	[Theory]
	[InlineData("a\r", "\nb", "a\n", "b")]
	[InlineData("a\r", "b", "a\n", "b")]
	[InlineData("a\r\r", "\nb", "a\n", "b")]
	[InlineData("a\r\r", "b", "a\n", "\nb")]
	[InlineData("a\r\n", "\r\nb", "a\n", "\nb")]
	public async Task ReadAvailableAsync_WhenAnArrivalEndsInAReturn_ShowsTheBreakAtOnce(string first, string second, string firstText, string secondText)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(first);
		ReadEngine engine = NewEngine(transport);
		long start = _time.GetTimestamp();

		// Act
		string one = await engine.ReadAvailableAsync(1000, Ct);
		TimeSpan waited = _time.GetElapsedTime(start);
		transport.Emit(second);
		string two = await engine.ReadAvailableAsync(1000, Ct);

		// Assert
		Assert.Equal((firstText, secondText), (one, two));
		Assert.Equal(TimeSpan.Zero, waited);
	}

	/// <summary>
	/// Verifies that an insert-line sequence with a huge count ends the read as truncated, without the expanded text.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenAnInsertLineSequenceWouldExpandPastTheLimit_ReturnsTruncated()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("\u001b[999999999L");
		ReadEngine engine = NewEngine(transport);
		engine.RemoveEscapeSequences = true;

		// Act
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [Prompt()], Timeout = _timeout, MaxLength = 100 }, Ct);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(string.Empty, result.Text);
	}

	/// <summary>
	/// Verifies that a line-end expression which runs out of match time is reported as a pattern timeout.
	/// </summary>
	[Fact]
	public async Task ReadAvailableAsync_WhenTheLineEndExpressionTimesOut_ThrowsDeviceReadException()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit(new string('a', 60) + "!");
		ReadEngine engine = NewEngine(transport);
		engine.LineEndExpression = new Regex(@"(a|a?)+\r\n", RegexOptions.None, TimeSpan.FromMilliseconds(1));

		// Act
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => engine.ReadAvailableAsync(1000, Ct).AsTask());

		// Assert
		Assert.IsType<RegexMatchTimeoutException>(exception.InnerException);
		Assert.DoesNotContain("aaaa", exception.Message, StringComparison.Ordinal);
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
