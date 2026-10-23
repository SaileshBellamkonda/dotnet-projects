// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of when <see cref="DeviceSession.SendConfigAsync"/> checks that the device echoes each configuration line, and of the time it waits for an echo and for the reply: from which line on the check
/// is off, how a custom pattern and the connection-wide setting combine with that, and which timeout applies to which read. A swallowed line is one that the scripted device answers with the configuration
/// prompt only, without echoing it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigEchoBypassTests
{
	private const string CONFIG_PROMPT = "router(config)#";

	private const string ORDINARY_LINE = "hostname edge01";

	private static readonly TimeSpan _oneSecond = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _defaultTimeout = TimeSpan.FromSeconds(15);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions DefaultOptions { get; } = new();

	/// <summary>The text the session writes for a line: the line without trailing white space, then the Enter key.</summary>
	private static string Written(string line) => line.TrimEnd(' ', '\t', '\r', '\n') + "\n";

	private static void Swallow(ScriptedDeviceTransport transport, string line) => transport.On(Written(line), CONFIG_PROMPT);

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenAsync(
		bool? verifyCommandEchoOverride = null,
		TimeSpan? readTimeoutOverride = null,
		TimeSpan? configReadTimeout = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(
			transport,
			TestSessions.Options("cisco_ios", _time, verifyCommandEchoOverride: verifyCommandEchoOverride, readTimeoutOverride: readTimeoutOverride, configReadTimeout: configReadTimeout));
		return (session, transport, device);
	}

	/// <summary>Sends the lines, swallowing those named, and returns the time the call took.</summary>
	private async Task<TimeSpan> SendAsync(DeviceSession session, ScriptedDeviceTransport transport, string[] lines, string[] swallowed, ConfigOptions? options)
	{
		foreach (string line in swallowed)
		{
			Swallow(transport, line);
		}

		TimeSpan before = _time.Elapsed;
		_ = await session.SendConfigAsync(lines, options, Ct);
		return _time.Elapsed - before;
	}

	/// <summary>Sends the lines, swallowing those named, expects the echo of a line to be missing, and returns the time the call took. The line was written, so the failure is not retriable.</summary>
	private async Task<TimeSpan> SendExpectingEchoTimeoutAsync(DeviceSession session, ScriptedDeviceTransport transport, string[] lines, string[] swallowed, ConfigOptions? options)
	{
		foreach (string line in swallowed)
		{
			Swallow(transport, line);
		}

		TimeSpan before = _time.Elapsed;
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(lines, options, Ct));
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		return _time.Elapsed - before;
	}

	#region The default pattern

	/// <summary>
	/// Verifies for each kind of line whether it switches the echo check off: a line that starts with the word <c>banner</c> and a space does, the others do not. The scripted device swallows the line, so the
	/// call completes only when the check is off.
	/// </summary>
	/// <param name="line">The configuration line.</param>
	/// <param name="bypassed">Whether the line switches the check off.</param>
	[Theory]
	[InlineData("banner motd ^Cx^C", true)]
	[InlineData("banner login ^C", true)]
	[InlineData("banner exec ^Cx^C", true)]
	[InlineData("banner incoming ^Cx^C", true)]
	[InlineData("banner prompt-timeout ^Cx^C", true)]
	[InlineData("banner  motd ^Cx^C", true)]
	[InlineData("banner ", true)]
	[InlineData("banner motd ^Cx^C\r\n", true)]
	[InlineData(" banner motd ^Cx^C", false)]
	[InlineData("  banner motd ^Cx^C", false)]
	[InlineData("banner", false)]
	[InlineData("banner\tmotd ^Cx^C", false)]
	[InlineData("no banner motd", false)]
	[InlineData("BANNER motd ^Cx^C", false)]
	[InlineData("Banner motd ^Cx^C", false)]
	[InlineData("hostname banner x", false)]
	[InlineData("banners x", false)]
	public async Task SendConfigAsync_WithASwallowedLine_ChecksTheEchoUnlessTheLineStartsWithTheBannerWord(string line, bool bypassed)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		string[] lines = [line, ORDINARY_LINE];

		// Act
		TimeSpan spent = bypassed
			? await SendAsync(session, transport, lines, [line], DefaultOptions)
			: await SendExpectingEchoTimeoutAsync(session, transport, lines, [line], DefaultOptions);

		// Assert
		if (bypassed)
		{
			Assert.Equal([ORDINARY_LINE], device.AppliedConfig);
			Assert.Equal(2, session.ConfigLinesSent);
			Assert.True(spent < _oneSecond);
		}
		else
		{
			Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
		}
	}

	/// <summary>
	/// Verifies that a line the device does echo is accepted without a wait whether or not the check applies to it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithOrdinaryLinesTheDeviceEchoes_CompletesWithoutWaiting()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		TimeSpan spent = await SendAsync(session, transport, ["hostname edge01", "ntp server 10.0.0.1"], [], DefaultOptions);

		// Assert
		Assert.Equal(["hostname edge01", "ntp server 10.0.0.1"], device.AppliedConfig);
		Assert.True(spent < _oneSecond);
	}

	#endregion

	#region The check is off from the matching line on

	/// <summary>
	/// Verifies that a banner line switches the check off for itself and every line behind it: a swallowed line behind it goes through.
	/// </summary>
	/// <param name="bannerPosition">The index of the banner line in the set.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public async Task SendConfigAsync_WithASwallowedLineBehindABannerLine_DoesNotCheckItsEcho(int bannerPosition)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		List<string> lines = ["hostname a", "hostname b"];
		lines.Insert(bannerPosition, "banner motd ^Cx^C");

		// Act
		TimeSpan spent = await SendAsync(session, transport, [.. lines], ["hostname b"], DefaultOptions);

		// Assert
		Assert.Equal(lines.Where(static line => !line.StartsWith("hostname b", StringComparison.Ordinal)), device.AppliedConfig);
		Assert.True(spent < _oneSecond);
	}

	/// <summary>
	/// Verifies that the lines in front of a banner line are checked as usual: a swallowed one fails the send on its echo.
	/// </summary>
	/// <param name="bannerPosition">The index of the banner line in the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task SendConfigAsync_WithASwallowedLineInFrontOfABannerLine_FailsOnTheEcho(int bannerPosition)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		List<string> lines = ["hostname a", "hostname b"];
		lines.Insert(bannerPosition, "banner motd ^Cx^C");

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, [.. lines], ["hostname a"], DefaultOptions);

		// Assert
		Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a swallowed line in a set without a banner line fails.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutABannerLineAndASwallowedLine_FailsOnTheEcho()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, ["hostname a", "hostname b"], ["hostname a"], DefaultOptions);

		// Assert
		Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	#endregion

	#region A custom pattern

	/// <summary>
	/// Verifies which lines a custom pattern switches the check off for: it replaces the default, is searched anywhere in each line, and is case-sensitive unless it says otherwise. The last line is swallowed, so a match on either line covers it.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="bypassed">Whether the call completes.</param>
	[Theory]
	[InlineData("^motd", false)]
	[InlineData("^hostname", true)]
	[InlineData("host", true)]
	[InlineData(".*", true)]
	[InlineData("(?i)^BANNER", true)]
	[InlineData("HOST", false)]
	[InlineData("   ", false)]
	[InlineData("^banner motd ^Cx^C\n", false)]
	public async Task SendConfigAsync_WithACustomPattern_UsesItInsteadOfTheDefault(string pattern, bool bypassed)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		string[] lines = ["banner motd ^Cx^C", ORDINARY_LINE];
		ConfigOptions options = new() { EchoBypassPattern = pattern };

		// Act
		TimeSpan spent = bypassed
			? await SendAsync(session, transport, lines, [ORDINARY_LINE], options)
			: await SendExpectingEchoTimeoutAsync(session, transport, lines, [ORDINARY_LINE], options);

		// Assert
		if (bypassed)
		{
			Assert.Equal(["banner motd ^Cx^C"], device.AppliedConfig);
			Assert.True(spent < _oneSecond);
		}
		else
		{
			Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
		}
	}

	/// <summary>
	/// Verifies that a pattern which cannot be compiled is refused before any line is written, and that the failure does not quote the pattern.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[InlineData("(")]
	[InlineData("[")]
	[InlineData("*")]
	[InlineData("(?<x")]
	public async Task SendConfigAsync_WithAPatternThatDoesNotCompile_FailsBeforeWritingALine(string pattern)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendConfigAsync([ORDINARY_LINE], new ConfigOptions { EchoBypassPattern = pattern }, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, failure.FailureKind);
		Assert.DoesNotContain(pattern, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(transport.Writes.Skip(writesBefore), static write => write.Contains("hostname", StringComparison.Ordinal));
	}

	#endregion

	#region The connection-wide setting

	/// <summary>
	/// Verifies how the connection-wide setting, the setting of the call and the banner rule combine: the connection-wide value wins over the call, and a banner line switches the check off even when the
	/// connection-wide value asks for it.
	/// </summary>
	/// <param name="global">The connection-wide setting.</param>
	/// <param name="perCall">The setting of the call.</param>
	/// <param name="bannerLine">Whether the set holds a banner line.</param>
	/// <param name="bypassPattern">The bypass pattern of the call, or <see langword="null"/> for the default.</param>
	/// <param name="completes">Whether the call completes although the device swallows a line.</param>
	[Theory]
	[InlineData(null, true, false, null, false)]
	[InlineData(null, false, false, null, true)]
	[InlineData(true, true, true, null, true)]
	[InlineData(true, false, false, null, false)]
	[InlineData(false, true, false, null, true)]
	[InlineData(false, true, false, "", true)]
	public async Task SendConfigAsync_WithTheConnectionWideSetting_CombinesItWithTheCallAndTheBannerRule(bool? global, bool perCall, bool bannerLine, string? bypassPattern, bool completes)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenAsync(verifyCommandEchoOverride: global);
		await using DeviceSession scope = session;
		string swallowed = bannerLine ? "banner motd ^Cx^C" : ORDINARY_LINE;
		string[] lines = bannerLine ? [swallowed, "ntp server 10.0.0.1"] : [swallowed];
		ConfigOptions options = new() { VerifyCommandEcho = perCall, EchoBypassPattern = bypassPattern };

		// Act
		TimeSpan spent = completes
			? await SendAsync(session, transport, lines, [swallowed], options)
			: await SendExpectingEchoTimeoutAsync(session, transport, lines, [swallowed], options);

		// Assert
		if (completes)
		{
			Assert.DoesNotContain(swallowed, device.AppliedConfig);
			Assert.True(spent < _oneSecond);
		}
		else
		{
			Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
		}
	}

	#endregion

	#region Timeouts

	/// <summary>
	/// Verifies how long a swallowed line is waited for: the timeout of the call, the connection read timeout for configuration, the default of fifteen seconds, and the override of the connection over all of them.
	/// </summary>
	/// <param name="perCallSeconds">The timeout of the call in seconds, or zero for none.</param>
	/// <param name="connectionSeconds">The configuration read timeout of the connection in seconds, or zero for the default.</param>
	/// <param name="overrideSeconds">The override of the connection in seconds, or zero for none.</param>
	/// <param name="expectedSeconds">The time the call takes to fail.</param>
	[Theory]
	[InlineData(0, 0, 0, 15)]
	[InlineData(7, 0, 0, 7)]
	[InlineData(30, 0, 0, 30)]
	[InlineData(3, 0, 0, 3)]
	[InlineData(0, 5, 0, 5)]
	[InlineData(0, 40, 0, 40)]
	[InlineData(30, 0, 5, 5)]
	public async Task SendConfigAsync_WithASwallowedLine_FailsAfterTheConfigurationReadTimeout(int perCallSeconds, int connectionSeconds, int overrideSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(
			readTimeoutOverride: overrideSeconds == 0 ? null : TimeSpan.FromSeconds(overrideSeconds),
			configReadTimeout: connectionSeconds == 0 ? null : TimeSpan.FromSeconds(connectionSeconds));
		await using DeviceSession scope = session;
		ConfigOptions options = new() { ReadTimeout = perCallSeconds == 0 ? null : TimeSpan.FromSeconds(perCallSeconds) };

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, [ORDINARY_LINE], [ORDINARY_LINE], options);

		// Assert
		TimeSpan expected = TimeSpan.FromSeconds(expectedSeconds);
		Assert.InRange(spent, expected, expected + _oneSecond);
	}

	/// <summary>
	/// Verifies that a connection built without a configuration read timeout waits fifteen seconds, and that a session options object built the same way carries the same default.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAConnectionWithTheDefaultTimeouts_FailsAfterFifteenSeconds()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
		};
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		TimeSpan spent = await SendExpectingEchoTimeoutAsync(session, transport, [ORDINARY_LINE], [ORDINARY_LINE], DefaultOptions);

		// Assert
		Assert.Equal(_defaultTimeout, new NetTillerOptions().ConfigReadTimeout);
		Assert.Equal(_defaultTimeout, options.ConfigReadTimeout);
		Assert.InRange(spent, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	/// <summary>
	/// Verifies that a timeout of zero, on the call or on the connection, is no limit: a swallowed line is waited for until the clock of the test double runs out, instead of failing at a timeout.
	/// </summary>
	/// <param name="onTheCall">Whether the zero is the timeout of the call, otherwise the configuration read timeout of the connection.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendConfigAsync_WithAConfigurationReadTimeoutOfZero_NeverTimesOut(bool onTheCall)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(configReadTimeout: onTheCall ? null : TimeSpan.Zero);
		await using DeviceSession scope = session;
		Swallow(transport, ORDINARY_LINE);
		ConfigOptions options = new() { ReadTimeout = onTheCall ? TimeSpan.Zero : null };
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync([ORDINARY_LINE], options, Ct));

		// Assert
		Assert.True(_time.Elapsed - before > TimeSpan.FromHours(5));
	}

	/// <summary>
	/// Verifies that an echo that comes after the timeout is too late.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnEchoSixteenSecondsLate_FailsAtFifteenSeconds()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(Written(ORDINARY_LINE), [new ScriptChunk(ORDINARY_LINE + "\r\n" + CONFIG_PROMPT, TimeSpan.FromSeconds(16))]);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([ORDINARY_LINE], DefaultOptions, Ct));

		// Assert
		Assert.InRange(_time.Elapsed - before, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	/// <summary>
	/// Verifies that entering configuration mode is not read with the configuration timeout: a device that stays silent there fails after the ordinary read timeout of ten seconds.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceIsSilentAtConfigurationModeEntry_FailsAfterTheOrdinaryReadTimeout()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("configure terminal\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([ORDINARY_LINE], null, Ct));

		// Assert
		TimeSpan ten = TimeSpan.FromSeconds(10);
		Assert.InRange(_time.Elapsed - before, ten, ten + _oneSecond);
	}

	#endregion

	#region Bypassed reads

	/// <summary>
	/// Verifies what ends the read of a line whose echo is not checked: the configuration prompt does, text that comes after a delay and then the prompt is read to the end, and a quiet period does not.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutAnEchoCheck_ReadsTheReplyToTheConfigurationPrompt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(
			Written("banner motd ^Cx^C"),
			[
				new ScriptChunk("Enter the message text, then the delimiter.\r\n"),
				new ScriptChunk(CONFIG_PROMPT, TimeSpan.FromMilliseconds(400)),
			]);
		TimeSpan before = _time.Elapsed;

		// Act
		ConfigResult result = await session.SendConfigAsync(["banner motd ^Cx^C"], DefaultOptions, Ct);

		// Assert
		Assert.Contains("Enter the message text", result.Output, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromMilliseconds(400), _oneSecond);
	}

	/// <summary>
	/// Verifies that a reply without the configuration prompt is not ended by a quiet period: the call fails with the text read so far after the configuration read timeout.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutAnEchoCheckAndNoPromptInTheReply_FailsWithThePartialOutput()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(Written("banner motd ^Cx^C"), "Enter the message text, then the delimiter.\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["banner motd ^Cx^C"], DefaultOptions, Ct));

		// Assert
		Assert.Contains("Enter the message text", failure.PartialOutput, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, _defaultTimeout, _defaultTimeout + _oneSecond);
	}

	#endregion

	#region Shell state

	/// <summary>
	/// Verifies that a timeout in a configuration send leaves the shell in an unknown state and the session unfit for reuse, while the session stays alive.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAnEchoTimeout_LeavesTheShellStateUnknown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		_ = await SendExpectingEchoTimeoutAsync(session, transport, [ORDINARY_LINE], [ORDINARY_LINE], DefaultOptions);

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.False(session.IsReusable);
		Assert.True(transport.IsAlive);
	}

	/// <summary>
	/// Verifies that a line refused before anything is written leaves the shell state known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithALineThatIsRefusedBeforeWriting_LeavesTheShellStateKnown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["hostname edge01\nreload"], null, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	#endregion
}
