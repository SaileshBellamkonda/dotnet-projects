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
public sealed partial class DeviceSessionReadTests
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
