// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of sending configuration lines, configuration retrieval, and their options on <see cref="DeviceSession"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionConfigTests
{
	private const string ERROR_PATTERN = "% Invalid input.*$";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(bool privileged = true)
	{
		CiscoIosScript device = new("router", startPrivileged: privileged);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport, device);
	}

	#region Sending

	/// <summary>
	/// Verifies the happy path: enter configuration mode, send each line with echo verification, and leave.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SendsEveryCommandBetweenEnterAndExit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], null, Ct);

		// Assert
		Assert.Equal(["interface Gi0/1", "description uplink", "shutdown"], device.AppliedConfig);
		Assert.False(device.InConfig);
		Assert.Contains("configure terminal\n", transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["\n", "configure terminal\n", "\n", "interface Gi0/1\n"], transport.Writes.Skip(writesAfterOpen).Take(4));
		Assert.Contains("interface Gi0/1", result.Output, StringComparison.Ordinal);
		Assert.Contains("router(config-if)#", result.Output, StringComparison.Ordinal);
		Assert.False(result.ErrorDetected);
		Assert.False(result.Saved);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies that entering and exiting configuration mode can be disabled for multi-step flows.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEnterAndExitDisabled_StaysInConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.SendConfigAsync(["hostname edge02"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.Equal(["hostname edge02"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a custom configuration-mode command is used.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigModeCommand_UsesItToEnterConfigurationMode()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("conf t\n", "conf t\r\nEnter configuration commands, one per line.  End with CNTL/Z.\r\nrouter(config)#");

		// Act
		await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { ConfigModeCommand = "conf t" }, Ct));

		// Assert
		Assert.Contains("conf t\n", transport.Writes);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that the trailing prompt is removed from the output only when requested.
	/// </summary>
	[Theory]
	[InlineData(false, "router#")]
	[InlineData(true, "router(config-if)#end")]
	public async Task SendConfigAsync_StripPromptOption_ControlsTheTrailingPromptLine(bool stripPrompt, string expectedLastLine)
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Gi0/1"], new ConfigOptions { StripPrompt = stripPrompt }, Ct);

		// Assert
		string lastLine = result.Output.Split('\n')[^1];
		Assert.Equal(expectedLastLine, lastLine);
	}

	#endregion

	#region ConfigLinesSent

	/// <summary>
	/// Verifies that every configuration line the device received is counted, with and without command echo verification, and that entering and leaving
	/// configuration mode is not counted.
	/// </summary>
	/// <param name="verifyEcho">Whether each command echo is verified.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendConfigAsync_WithLines_CountsEveryLineItWrote(bool verifyEcho)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int before = session.ConfigLinesSent;

		// Act
		await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], new ConfigOptions { VerifyCommandEcho = verifyEcho }, Ct);

		// Assert
		Assert.Equal(0, before);
		Assert.Equal(3, session.ConfigLinesSent);
		Assert.Equal(["interface Gi0/1", "description uplink", "shutdown"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that each call starts from zero, so the count is the one of the most recent call.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnASecondCall_ResetsTheCount()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], null, Ct);

		// Act
		await session.SendConfigAsync(["hostname edge01"], null, Ct);

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a failure before the first line (configuration mode could not be entered) leaves the count at zero, even after an earlier call
	/// counted lines: a caller must be able to tell that nothing reached the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenConfigurationModeCannotBeEntered_LeavesTheCountAtZero()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["hostname edge01", "ntp server 10.0.0.1"], null, Ct);
		transport.On("conf t\n", "conf t\r\nEnter configuration commands, one per line.  End with CNTL/Z.\r\nrouter(config)#");

		// Act
		await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { ConfigModeCommand = "conf t" }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal(["hostname edge01", "ntp server 10.0.0.1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a read timeout while entering configuration mode (nothing written yet) leaves the count at zero.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceIsSilentWhileEnteringConfigurationMode_LeavesTheCountAtZero()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("configure terminal\n", string.Empty);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["hostname edge01"], null, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the rejected line counts (the device received it) and the lines after it do not.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_CountsTheLinesUpToAndIncludingIt()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname edge01", "bogus command", "shutdown"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(2, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a save-only call (no lines) counts nothing.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNoLines_CountsNothing()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["hostname edge01"], null, Ct);

		// Act
		await session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	#endregion

	#region Bypass commands

	/// <summary>
	/// Verifies that a banner line does not make the send wait for an echo: the device takes the text of a banner in without echoing it, so the reply is read to the configuration prompt instead, and the
	/// send does not wait for a quiet period.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithBannerCommand_BypassesEchoVerificationByDefault()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("banner motd ^Ctext^C\n", "router(config)#");
		TimeSpan before = _time.Elapsed;

		// Act
		await session.SendConfigAsync(["banner motd ^Ctext^C", "hostname edge01"], null, Ct);

		// Assert
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
		Assert.Equal(2, session.ConfigLinesSent);
		Assert.True(_time.Elapsed - before < TimeSpan.FromSeconds(1), "The reply is read to the prompt, without a quiet period.");
	}

	/// <summary>
	/// Verifies that an empty bypass pattern forces echo verification even for banners: the same swallowed banner line then fails for want of an echo.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEmptyBypassPattern_VerifiesEchoForBanners()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("banner motd ^Ctext^C\n", "router(config)#");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync(["banner motd ^Ctext^C", "hostname edge01"], new ConfigOptions { EchoBypassPattern = string.Empty }, Ct));

		// Assert
		Assert.Contains("echo", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(device.AppliedConfig);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(16));
	}

	#endregion

	#region Save, commit, timeouts

	/// <summary>
	/// Verifies that requesting a commit on a platform without one fails before the device is touched.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterOnIos_FailsBeforeTouchingTheDevice()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act & Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { CommitAfter = true }, Ct));
		Assert.Equal(writes, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a silent device fails with a read timeout that honors the configured configuration timeout.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceGoesSilent_ThrowsTimeoutAfterTheConfigReadTimeout()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("hostname mute\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		Task<ConfigResult> send = session.SendConfigAsync(["hostname mute"], new ConfigOptions { ReadTimeout = TimeSpan.FromSeconds(7) }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(8));
	}

	#endregion

	/// <summary>
	/// Verifies that lines from a lazy sequence (a file) are sent like a list.
	/// </summary>
	[Fact]
	public async Task SendConfigFromFileAsync_WithLazyLines_SendsThemInOrder()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		IEnumerable<string> Lines()
		{
			yield return "hostname edge01\n";
			yield return "ntp server 10.0.0.1\n";
		}

		// Act
		await session.SendConfigAsync(Lines(), null, Ct);

		// Assert
		Assert.Equal(["hostname edge01", "ntp server 10.0.0.1"], device.AppliedConfig);
	}
}
