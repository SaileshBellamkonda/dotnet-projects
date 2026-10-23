// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the channel primitives of <see cref="DeviceSession"/>: reads, pattern reads, timing reads, buffer clearing.
/// </summary>
/// <remarks>
/// The tests use the <c>generic</c> driver, whose session preparation only sends one Enter key, over a transport that
/// swallows it, so each test starts with a silent channel and drives the raw primitives.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionReadTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private ScriptedDeviceTransport CreateSilentTransport()
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		return transport;
	}

	private Task<DeviceSession> OpenAsync(ScriptedDeviceTransport transport, Func<ManualTimeProvider, DeviceConnectionOptions>? options = null) =>
		TestSessions.OpenAsync(transport, options?.Invoke(_time) ?? TestSessions.Options("generic", _time));

	// Reads through the driver seam until the prompt of the platform, or until the other pattern when one is given, with no settle time.
	private static async Task<string> ReadToPromptAsync(DeviceSession session, string? orPattern = null, RegexOptions options = RegexOptions.None)
	{
		DriverRead request = new()
		{
			Patterns = orPattern is null ? [] : [new ReadPattern { Pattern = orPattern, Options = options, Role = ReadPatternRole.Expect }],
			EndsAtPrompt = true,
			Settle = TimeSpan.Zero,
		};

		DriverReadResult result = await session.RunDriverAsync((context, token) => context.ReadUntilAsync(request, token), Ct);
		return result.Text;
	}

	#region ReadAsync

	/// <summary>
	/// Verifies that reading an idle channel returns the empty string.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithNoData_ReturnsEmptyString()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, data);
	}

	/// <summary>
	/// Verifies that disabling normalization returns the raw text.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithNormalizationDisabled_ReturnsRawText()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, normalizeLineEndings: false);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		transport.Emit("a\r\nb\r");

		// Act
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("a\r\nb\r", data);
	}

	/// <summary>
	/// Verifies that ANSI escape sequences are stripped only when the session flag is set.
	/// </summary>
	[Theory]
	[InlineData(false, "\u001b[1mbold\u001b[0m")]
	[InlineData(true, "bold")]
	public async Task ReadAsync_EscapeSequences_StrippedOnlyWhenEnabled(bool enabled, string expected)
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		session.StripEscapeSequences = enabled;
		transport.Emit("\u001b[1mbold\u001b[0m");

		// Act
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal(expected, data);
	}

	/// <summary>
	/// Verifies that a closed channel with nothing left to read raises a read exception.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenChannelClosedWithoutData_ThrowsDeviceReadException()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Close();

		// Act
		Task<string> read = session.ReadAsync(Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadException>(() => read);
	}

	/// <summary>
	/// Verifies that data sent before the channel closed is still returned, and the next read then fails.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenChannelClosedWithPendingData_ReturnsDataThenThrows()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("last words");
		transport.Close();

		// Act
		string data = await session.ReadAsync(Ct);
		Task<string> next = session.ReadAsync(Ct);

		// Assert
		Assert.Equal("last words", data);
		await Assert.ThrowsAsync<DeviceReadException>(() => next);
	}

	/// <summary>
	/// Verifies that a canceled token stops a read.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithCanceledToken_ThrowsOperationCanceledException()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		using CancellationTokenSource cts = new();
		await cts.CancelAsync();

		// Act
		Task<string> read = session.ReadAsync(cts.Token);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
	}

	#endregion

	#region ReadUntilPatternAsync

	/// <summary>
	/// Verifies that the text up to and including the first match is returned and the remainder is retained for the next read.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_ReturnsThroughMatchAndRetainsRemainder()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("abc#def#ghi");

		// Act
		string first = await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		string second = await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		string rest = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("abc#", first);
		Assert.Equal("def#", second);
		Assert.Equal("ghi", rest);
	}

	/// <summary>
	/// Verifies that a pattern that spans two channel chunks is found once both have arrived.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithPatternSpanningChunks_ReturnsWhenComplete()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("Passw");
		transport.EmitAfter(TimeSpan.FromMilliseconds(40), "ord: ");

		// Act
		string data = await session.ReadUntilPatternAsync("Password: ", null, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("Password: ", data);
	}

	/// <summary>
	/// Verifies that patterns with capture groups work (a split-on-pattern approach fails for them).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithCaptureGroups_ReturnsThroughFirstMatch()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("one two three");

		// Act
		string data = await session.ReadUntilPatternAsync("(one) (two)", null, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("one two", data);
	}

	/// <summary>
	/// Verifies that regular expression options such as multiline apply.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithMultilineOption_AnchorsAtLineEnds()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("first line\r\nsecond#\r\nthird");

		// Act
		string data = await session.ReadUntilPatternAsync(@"#$", null, RegexOptions.Multiline, Ct);

		// Assert
		Assert.Equal("first line\nsecond#", data);
	}

	/// <summary>
	/// Verifies that a timeout carries the partial output (and not the pattern) and the fake clock advanced by the timeout.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenPatternNeverArrives_ThrowsTimeoutWithPartialOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("partial output");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(3), RegexOptions.None, Ct));

		// Assert
		Assert.Equal("partial output", exception.PartialOutput);

		// The pattern is not quoted (it can be derived from a command or a host name); the message says how long the wait was, in whole seconds.
		Assert.DoesNotContain("NEVER", exception.Message, StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)3(?!\d)", exception.Message);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3.1));
	}

	/// <summary>
	/// Verifies that very large partial output is truncated to its tail.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithHugePartialOutput_KeepsOnlyTheTail()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit(new string('x', 20_000) + "TAIL");

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(1), RegexOptions.None, Ct));

		// Assert
		Assert.NotNull(exception.PartialOutput);
		Assert.Equal(8192, exception.PartialOutput.Length);
		Assert.EndsWith("TAIL", exception.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the connection-wide read timeout override replaces the requested timeout.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithReadTimeoutOverride_UsesTheOverride()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, readTimeoutOverride: TimeSpan.FromMilliseconds(500));
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(30), RegexOptions.None, Ct));

		// Assert
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1));
	}

	/// <summary>
	/// Verifies that a zero timeout waits indefinitely (until data arrives).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithZeroTimeout_WaitsUntilThePatternArrives()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.EmitAfter(TimeSpan.FromMinutes(30), "finally#");

		// Act
		string data = await session.ReadUntilPatternAsync("#", TimeSpan.Zero, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("finally#", data);
	}

	/// <summary>
	/// Verifies that a pattern read on a channel that closes fails instead of spinning.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenChannelCloses_ThrowsDeviceReadException()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("bye");
		transport.Close();

		// Act
		Task<string> read = session.ReadUntilPatternAsync("NEVER", null, RegexOptions.None, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadException>(() => read);
	}

	#endregion

	#region ReadChannelTimingAsync

	/// <summary>
	/// Verifies that a timing read waits for a quiet period after the last data.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_ReturnsAfterTheQuietPeriod()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("out1\r\n");
		transport.EmitAfter(TimeSpan.FromMilliseconds(300), "out2\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("out1\nout2\n", data);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(2));
	}

	/// <summary>
	/// Verifies that data arriving during the last-read pause extends the read.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithDataDuringTheLastReadPause_KeepsReading()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("part1;");
		transport.EmitAfter(TimeSpan.FromSeconds(1), "part2;");
		transport.EmitAfter(TimeSpan.FromSeconds(3), "part3;");

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("part1;part2;part3;", data);
	}

	/// <summary>
	/// Verifies that a silent device makes a timing read fail at the absolute limit.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithNoData_ThrowsTimeout()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.Equal(string.Empty, exception.PartialOutput);
	}

	/// <summary>
	/// Verifies that a device that never goes quiet hits the absolute limit and reports what was read.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithContinuousOutput_ThrowsTimeoutWithPartialOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		for (int second = 0; second < 20; second++)
		{
			transport.EmitAfter(TimeSpan.FromSeconds(second), $"[{second}]");
		}

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), Ct));

		// Assert
		Assert.NotNull(exception.PartialOutput);
		Assert.StartsWith("[0][1][2]", exception.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a zero timeout removes the absolute limit.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WithZeroTimeout_OnlyEndsWhenTheDeviceGoesQuiet()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		for (int second = 0; second < 300; second++)
		{
			transport.EmitAfter(TimeSpan.FromSeconds(second), "x");
		}

		// Act
		string data = await session.ReadChannelTimingAsync(TimeSpan.FromSeconds(2), TimeSpan.Zero, Ct);

		// Assert
		Assert.Equal(new string('x', 300), data);
	}

	#endregion

	#region PauseAsync, ClearBufferAsync, CommandEchoReadAsync

	/// <summary>
	/// Verifies that data arriving during a pause is kept for the next read and the pause lasts its full duration.
	/// </summary>
	[Fact]
	public async Task PauseAsync_CollectsDataArrivingDuringThePause()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.EmitAfter(TimeSpan.FromMilliseconds(30), "early");
		TimeSpan before = _time.Elapsed;

		// Act
		await session.PauseAsync(TimeSpan.FromMilliseconds(100), Ct);
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("early", data);
		Assert.Equal(TimeSpan.FromMilliseconds(100), _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that clearing the buffer discards channel data and text retained by a pattern read.
	/// </summary>
	[Fact]
	public async Task ClearBufferAsync_DiscardsChannelDataAndRetainedText()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("keep#retained");
		await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		transport.Emit("more \u001b[1mdata\u001b[0m");

		// Act
		string cleared = await session.ClearBufferAsync(true, null, Ct);
		string afterwards = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("retained" + "more data", cleared);
		Assert.Equal(string.Empty, afterwards);
	}

	/// <summary>
	/// Verifies that a missing command echo raises a retriable read timeout that carries the partial output.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WhenEchoMissing_ThrowsTimeout()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("something else");

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.CommandEchoReadAsync("show version", TimeSpan.FromSeconds(2), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal("something else", exception.PartialOutput);
	}

	/// <summary>
	/// Verifies that a missing command echo does not leak the command (which can hold a secret) anywhere in the exception:
	/// not in its message and not through an inner exception, whose message would embed the escaped read pattern.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WhenEchoMissing_DoesNotLeakTheCommandThroughTheExceptionChain()
	{
		// Arrange
		const string COMMAND = "enable secret 5 $1$Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.CommandEchoReadAsync(COMMAND, TimeSpan.FromSeconds(2), Ct));

		// Assert
		Assert.Null(exception.InnerException);
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a send whose command echo never arrives reports a timeout that carries no command text, however the exception is rendered.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheEchoNeverArrives_DoesNotLeakTheCommand()
	{
		// Arrange
		const string COMMAND = "enable secret 5 $1$Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// The device swallows the command without echoing it.
		transport.On(COMMAND + "\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync(COMMAND, new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a configuration line whose echo never arrives reports a timeout that carries no command text, however the exception is rendered.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheEchoNeverArrives_DoesNotLeakTheCommand()
	{
		// Arrange
		const string COMMAND = "username admin secret 0 Sup3r.S3cret";
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// The device swallows the line without echoing it.
		transport.On(COMMAND + "\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync([COMMAND], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		Assert.Null(exception.InnerException);
		AssertNoCommandText(exception);
	}

	/// <summary>
	/// Verifies that a read timeout never quotes the pattern it waited for, which is derived from a command or from the device prompt (a host name).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenTheTextNeverArrives_DoesNotQuoteThePattern()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("lab-sw-x9q#", TimeSpan.FromSeconds(2), cancellationToken: Ct));

		// Assert
		Assert.DoesNotContain("x9q", exception.ToString(), StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)2(?!\d)", exception.Message);
	}

	private static void AssertNoCommandText(Exception exception)
	{
		// ToString() prints the message and every inner exception; both the raw and the regular-expression-escaped forms must be absent.
		string rendered = exception.ToString();
		Assert.DoesNotContain("S3cret", rendered, StringComparison.Ordinal);
		Assert.DoesNotContain("Sup3r", rendered, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an echoed prompt before the command echo is dropped.
	/// </summary>
	[Fact]
	public async Task CommandEchoReadAsync_WithPromptBeforeEcho_ReturnsEchoFromTheCommand()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("router#show version\r\noutput");

		// Act
		string echo = await session.CommandEchoReadAsync("show version", TimeSpan.FromSeconds(2), Ct);
		string rest = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("show version", echo);
		Assert.Equal("\noutput", rest);
	}

	#endregion

	#region WriteAsync

	/// <summary>
	/// Verifies that writes reach the transport unchanged.
	/// </summary>
	[Fact]
	public async Task WriteAsync_SendsTheTextUnchanged()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		await session.WriteAsync("raw text\t\r\n", Ct);

		// Assert
		Assert.Equal("raw text\t\r\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that a disposed session rejects further use.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AfterDispose_ThrowsObjectDisposedException()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		DeviceSession session = await OpenAsync(transport);
		await session.DisposeAsync();

		// Act
		Task write = session.WriteAsync("x", Ct);

		// Assert
		await Assert.ThrowsAsync<ObjectDisposedException>(() => write);
	}

	#endregion

	#region Reads on a Cisco IOS session

	/// <summary>
	/// Verifies that a send whose prompt never returns reports a timeout that does not quote the prompt-derived pattern.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenThePromptNeverReturns_DoesNotQuoteThePromptPattern()
	{
		// Arrange
		CiscoIosScript device = new("lab-sw-x9q", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.On("show clock\n", "show clock\r\n10:00:00 UTC\r\n");

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync("show clock", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(2) }, Ct));

		// Assert
		Assert.DoesNotContain("x9q", exception.ToString(), StringComparison.Ordinal);
		Assert.Contains("10:00:00 UTC", exception.PartialOutput, StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)2(?!\d)", exception.Message);
	}

	/// <summary>
	/// Verifies that a prompt line the device writes in two pieces is read as a whole: the first piece ends in the middle of the line, so the read waits for
	/// the piece with the terminator instead of returning the half a check of the prompt would look at.
	/// </summary>
	[Fact]
	public async Task ReadUntilPromptAsync_WhenThePromptLineArrivesInTwoPieces_WaitsForTheRestOfTheLine()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("\r\nrouter(config");
		transport.EmitAfter(TimeSpan.FromMilliseconds(5), "-if)#");

		// Act
		string line = await ReadToPromptAsync(session);

		// Assert
		Assert.Equal("\nrouter(config-if)#", line);
	}

	/// <summary>
	/// Verifies that a prompt line that already ends in a terminator is returned at once: reading the whole line costs no time when the line is complete.
	/// </summary>
	[Fact]
	public async Task ReadUntilPromptAsync_WhenThePromptLineEndsInATerminator_DoesNotWait()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("\r\nrouter(config-if)# ");
		TimeSpan before = _time.Elapsed;

		// Act
		string line = await ReadToPromptAsync(session);

		// Assert
		Assert.Equal("\nrouter(config-if)# ", line);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that a match of the other pattern (a password request) is not a prompt line and is returned at once.
	/// </summary>
	[Fact]
	public async Task ReadUntilPromptOrPatternAsync_WhenThePatternMatchedInsteadOfThePrompt_DoesNotWait()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("\r\nPassword:");
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await ReadToPromptAsync(session, "Password:");

		// Assert
		Assert.Equal("\nPassword:", output);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that the prompt-or-pattern read completes a prompt line that arrives in two pieces like the prompt read does.
	/// </summary>
	[Fact]
	public async Task ReadUntilPromptOrPatternAsync_WhenThePromptLineArrivesInTwoPieces_WaitsForTheRestOfTheLine()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("\r\nrouter(config");
		transport.EmitAfter(TimeSpan.FromMilliseconds(5), ")#");

		// Act
		string output = await ReadToPromptAsync(session, "Password:");

		// Assert
		Assert.Equal("\nrouter(config)#", output);
	}

	/// <summary>
	/// Verifies that the prompt-or-pattern read stops at whichever comes first.
	/// </summary>
	[Fact]
	public async Task ReadUntilPromptOrPatternAsync_StopsAtTheFirstOfPromptOrPattern()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("Password: ");

		// Act
		string data = await ReadToPromptAsync(session, "ssword", RegexOptions.IgnoreCase);

		// Assert
		Assert.Equal("Password", data);
	}

	#endregion

	#region Line ends

	/// <summary>
	/// Verifies that the captured forms of a line end each read as one newline.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithCapturedLineEnds_ReadsEachAsOneNewline()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("a\r\nb\r\r\nc\nd");

		// Act
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("a\nb\nc\nd", data);
	}

	/// <summary>
	/// Verifies that output without a split line end is read without any time passing.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithoutASplitLineEnd_DoesNotWait()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("a\rb\r");
		long start = _time.GetTimestamp();

		// Act
		string data = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("a\nb\n", data);
		Assert.Equal(TimeSpan.Zero, _time.GetElapsedTime(start));
	}

	#endregion
}
