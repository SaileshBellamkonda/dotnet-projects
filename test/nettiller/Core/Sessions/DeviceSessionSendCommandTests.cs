// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceSession.SendCommandAsync"/>: the read to the prompt and the quiet-period read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionSendCommandTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(bool privileged = true, DeviceConnectionOptions? options = null)
	{
		CiscoIosScript device = new("router", startPrivileged: privileged);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, options ?? TestSessions.Options("cisco_ios", _time));
		return (session, transport, device);
	}

	#region Reads to the prompt

	/// <summary>
	/// Verifies that the result carries the command, the prompt, a duration, and output without echo or prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ReturnsSanitizedOutputWithMetadata()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show version"] = ["IOS 15.2", "uptime 3 days"];

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal("show version", result.Command);
		Assert.Equal("IOS 15.2\nuptime 3 days", result.Output);
		Assert.Equal("router#", result.Prompt);
		Assert.True(result.Duration >= TimeSpan.Zero);
		Assert.Null(result.Parsed);
		Assert.Null(result.ParseError);
	}

	/// <summary>
	/// Verifies that disabling stripping keeps the command echo and the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithStrippingDisabled_KeepsEchoAndPrompt()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { StripCommandEcho = false, StripPrompt = false }, Ct);

		// Assert
		Assert.Equal("show clock\n12:00:00 UTC\nrouter#", result.Output);
	}

	/// <summary>
	/// Verifies that the command is normalized to exactly one Enter key, or sent verbatim when normalization is off.
	/// </summary>
	[Theory]
	[InlineData(true, "show clock  \n", "show clock\n")]
	[InlineData(false, "show clock\n", "show clock\n")]
	public async Task SendCommandAsync_NormalizeOption_ControlsTheWrittenText(bool normalize, string command, string expectedWrite)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		await session.SendCommandAsync(command, new CommandOptions { AppendEnter = normalize }, Ct);

		// Assert
		Assert.Equal(expectedWrite, transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that an explicit expect pattern ends the read at a confirmation prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithReplyEndPattern_StopsAtThePattern()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("reload\n", "reload\r\nProceed with reload? [confirm]");

		// Act
		CommandResult result = await session.SendCommandAsync("reload", new CommandOptions { ReplyEndPattern = @"\[confirm\]", StripPrompt = false }, Ct);

		// Assert
		Assert.Equal("Proceed with reload? [confirm]", result.Output);
		Assert.Null(result.Prompt);
	}

	/// <summary>
	/// Verifies that a missing prompt raises a timeout that reports the partial output and honors the requested timeout.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenThePromptNeverArrives_ThrowsTimeoutWithPartialOutput()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show tech\n", "show tech\r\npart1\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync("show tech", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(3) }, Ct));

		// Assert
		Assert.NotNull(exception.PartialOutput);
		Assert.Contains("part1", exception.PartialOutput, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4));
	}

	/// <summary>
	/// Verifies that the default read timeout comes from the connection options.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutReadTimeout_UsesTheConnectionDefault()
	{
		// Arrange
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, readTimeout: TimeSpan.FromSeconds(4));
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(options: options);
		await using DeviceSession scope = session;
		transport.On("show tech\n", "show tech\r\npart1\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("show tech", null, Ct));

		// Assert
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5));
	}

	/// <summary>
	/// Verifies that a missing command echo fails with a read timeout that is not retriable, because the command was written.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheEchoIsMissing_ThrowsTimeoutAboutTheEcho()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show quiet\n", string.Empty);

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync("show quiet", null, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	/// <summary>
	/// Verifies that turning echo verification off works with a device that does not echo.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithEchoVerificationOff_DoesNotRequireTheEcho()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show silent\n", "no echo here\r\nrouter#");

		// Act
		CommandResult result = await session.SendCommandAsync("show silent", new CommandOptions { VerifyCommandEcho = false }, Ct);

		// Assert
		Assert.Equal("no echo here", result.Output);
	}

	/// <summary>
	/// Verifies that the connection-wide verification override beats the per-call option.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithVerifyCommandEchoOverrideFalse_OverridesThePerCallOption()
	{
		// Arrange
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, verifyCommandEchoOverride: false);
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(options: options);
		await using DeviceSession scope = session;
		transport.On("show silent\n", "no echo here\r\nrouter#");

		// Act
		CommandResult result = await session.SendCommandAsync("show silent", new CommandOptions { VerifyCommandEcho = true }, Ct);

		// Assert
		Assert.Equal("no echo here", result.Output);
	}

	/// <summary>
	/// Verifies that a device which prints its prompt three times on one line when asked for it does not stop the reply of the next command from being found: the prompt of the result is the single prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDevicePrintsItsPromptSeveralTimesOnOneLine_EndsTheReplyAtASinglePrompt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		transport.On("\n", "\n\n\nrouter# router# router# ");

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("12:00:00 UTC", result.Output);
		Assert.Equal("router#", result.Prompt);
	}

	/// <summary>
	/// Verifies that output beyond two million characters is still matched (through the recent-reads window).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithVeryLargeOutput_FindsThePromptInTheWindow()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		string line = new string('A', 99) + "\r\n";
		transport.On(
			"show tech-support\n",
			[
				new ScriptChunk("show tech-support\r\n" + string.Concat(Enumerable.Repeat(line, 15_000))),
				new ScriptChunk(string.Concat(Enumerable.Repeat(line, 7_000)), TimeSpan.FromMilliseconds(10)),
				new ScriptChunk("end of output\r\nrouter#", TimeSpan.FromMilliseconds(20)),
			]);

		// Act
		CommandResult result = await session.SendCommandAsync("show tech-support", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) }, Ct);

		// Assert
		Assert.True(result.Output.Length > 2_000_000);
		Assert.EndsWith("end of output", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a canceled token stops the command.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithCanceledToken_ThrowsOperationCanceledException()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		using CancellationTokenSource cts = new();
		await cts.CancelAsync();

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show clock", null, cts.Token);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
	}

	/// <summary>
	/// Verifies that a null command is rejected before touching the device.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithNullCommand_ThrowsArgumentNullException()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act
		Task<CommandResult> send = Task.Run(() => session.SendCommandAsync(null!, null, Ct), Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => send);
		Assert.Equal(writes, transport.Writes.Count);
	}

	#endregion

	#region Reads by quiet period

	/// <summary>
	/// Verifies that the timing option on <c>SendCommandAsync</c> selects the timing engine (no prompt re-detection).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithReadUntilQuiet_UsesTheTimingEngine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal(["show clock\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("12:00:00 UTC", result.Output);
	}

	#endregion

	/// <summary>
	/// Verifies a pager scenario: end the first read at the pager prompt, then answer it with a space.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAPager_CanBeDrivenThroughTheReplyEndPattern()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show long\n", "show long\r\npage one\r\n --More-- ");
		transport.On(" ", "\b\b\b\b\b\b\b\b\b\b        \b\b\b\b\b\b\b\b\b\bpage two\r\nrouter#");
		CommandOptions pager = new() { ReplyEndPattern = "--More--", StripPrompt = false };

		// Act
		CommandResult first = await session.SendCommandAsync("show long", pager, Ct);
		CommandResult second = await session.SendCommandAsync(" ", new CommandOptions { ReadUntilQuiet = true, AppendEnter = false, StripPrompt = false, StripCommandEcho = false }, Ct);

		// Assert
		Assert.Equal("page one\n --More--", first.Output);
		Assert.Contains("page two", second.Output, StringComparison.Ordinal);
		Assert.EndsWith("router#", second.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the timing variant waits for a quiet period and strips echo and prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_ReadsUntilQuietAndSanitizes()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show clock\n", [new ScriptChunk("show clock\r\n12:00:00 UTC\r\nrouter#", TimeSpan.FromMilliseconds(300))]);
		TimeSpan before = _time.Elapsed;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal("12:00:00 UTC", result.Output);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(2));
	}

	/// <summary>
	/// Verifies that the timing variant does not verify the echo by default but does when asked.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_VerifyCommandEcho_DefaultsToOffAndCanBeEnabled()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show silent\n", "no echo\r\nrouter#");

		// Act
		CommandResult withoutVerify = await session.SendCommandAsync("show silent", new CommandOptions { ReadUntilQuiet = true, StripCommandEcho = false }, Ct);
		Task<CommandResult> withVerify = session.SendCommandAsync("show silent", new CommandOptions { ReadUntilQuiet = true, VerifyCommandEcho = true }, Ct);

		// Assert
		Assert.Equal("no echo", withoutVerify.Output);
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => withVerify);
	}

	/// <summary>
	/// Verifies that a timing command that produces no output hits the read timeout.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_WithNoOutput_ThrowsTimeout()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("mute\n", string.Empty);

		// Act
		Task<CommandResult> send = session.SendCommandAsync("mute", new CommandOptions { ReadUntilQuiet = true, ReadTimeout = TimeSpan.FromSeconds(5) }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
	}
}
