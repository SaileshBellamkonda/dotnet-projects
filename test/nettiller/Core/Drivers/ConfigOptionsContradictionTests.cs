// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the options that contradict each other or the platform, and are refused before anything is sent: <see cref="ConfigOptions.DiscardCandidateOnError"/>
/// (a platform that cannot discard, no commit, staying in configuration mode, no error pattern, no lines) and <see cref="ConfigOptions.SaveAfter"/> together with
/// <see cref="ConfigOptions.EnterConfigMode"/> and without <see cref="ConfigOptions.ExitConfigMode"/>.
/// </summary>
/// <remarks>
/// Both are checked by the session before it touches the device (so a driver that does something ahead of the engine does not either), and by
/// <see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/> before a client connects.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigOptionsContradictionTests
{
	private static readonly string[] _lines = ["set something"];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions ValidDiscard() => new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "syntax error" };

	#region DiscardCandidateOnError

	/// <summary>
	/// Verifies that a platform that cannot discard its candidate refuses the option, naming the option and the device type.
	/// </summary>
	/// <param name="deviceType">A device type whose driver cannot discard.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	[InlineData("fortinet")]
	[InlineData("frr")]
	[InlineData("linux")]
	[InlineData("generic")]
	public void ThrowIfConfigOptionsInvalid_WithDiscardOnAPlatformThatCannotDiscard_ThrowsUnsupported(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, ValidDiscard()));

		// Assert
		Assert.Contains("DiscardCandidateOnError", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that each of the other requirements of the option is refused on its own, on a platform that can discard, and that the complete set passes.
	/// </summary>
	/// <param name="deviceType">A device type whose driver can discard.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public void ThrowIfConfigOptionsInvalid_WithDiscard_RequiresACommitAnExitAndAnErrorPattern(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		DeviceUnsupportedException withoutCommit = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, ValidDiscard() with { CommitAfter = false }));
		DeviceUnsupportedException staging = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, ValidDiscard() with { ExitConfigMode = false }));
		DeviceUnsupportedException withoutPattern = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, ValidDiscard() with { ErrorPattern = string.Empty }));
		Exception? valid = Record.Exception(() => Preflight.ThrowIfConfigRequestInvalid(driver, deviceType, _lines, ValidDiscard()));

		// Assert
		Assert.Contains("CommitAfter", withoutCommit.Message, StringComparison.Ordinal);
		Assert.Contains("ExitConfigMode", staging.Message, StringComparison.Ordinal);
		Assert.Contains("ErrorPattern", withoutPattern.Message, StringComparison.Ordinal);
		Assert.Null(valid);
	}

	/// <summary>
	/// Verifies that a commit-only call with the option is refused: the commit would activate what is pending, which is not the change of that call, and a discard would remove it.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithDiscardAndNoLines_ThrowsUnsupported()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "juniper_junos", [], ValidDiscard()));
		Exception? withLines = Record.Exception(() => Preflight.ThrowIfConfigWouldNotPersist(driver, "juniper_junos", _lines, ValidDiscard()));

		// Assert
		Assert.Contains("DiscardCandidateOnError", failure.Message, StringComparison.Ordinal);
		Assert.Contains("without configuration lines", failure.Message, StringComparison.Ordinal);
		Assert.Null(withLines);
	}

	/// <summary>
	/// Verifies that the one-shot pre-connect guard refuses the option on a platform that cannot discard, before a client would connect.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithDiscardOnCiscoIos_ThrowsUnsupported()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", _lines, ValidDiscard()));

		// Assert
		Assert.Contains("DiscardCandidateOnError", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the session refuses the option before it writes anything, declares the refusal harmless for the shell state, and reports no line as sent.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDiscardOnCiscoIos_RefusesBeforeAnyWrite()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_lines, ValidDiscard(), Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the session refuses a send with the option and no lines before it writes anything.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDiscardAndNoLines_RefusesBeforeAnyWrite()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync([], ValidDiscard(), Ct));

		// Assert
		Assert.Contains("without configuration lines", failure.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region A rejected line that could not be detected

	private static ScriptedDeviceTransport PlainShell(ManualTimeProvider time)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "host$ ");
		_ = transport.Emit("host$ ");
		transport.Responder = static write =>
		{
			string command = write.TrimEnd('\r', '\n');
			return [new ScriptChunk(command + "\r\nbash: " + command + ": command not found\r\nhost$ ")];
		};
		return transport;
	}

	/// <summary>
	/// Verifies that a session refuses a send with lines and no error pattern on a platform that has no default one before it writes anything, with the shell state left known.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public async Task SendConfigAsync_WithNoPatternOnAPlatformWithoutADefault_RefusesBeforeAnyWrite(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = PlainShell(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_lines, new ConfigOptions(), Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Contains("ErrorPattern", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(_lines[0], failure.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the explicit empty string is the way to accept a send that cannot detect a rejection: the same send then runs, and the line that the device refused reads as accepted.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	public async Task SendConfigAsync_WithAnExplicitEmptyPattern_SendsAndReadsARefusedLineAsAccepted(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = PlainShell(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(_lines, new ConfigOptions { ErrorPattern = string.Empty, EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a pattern of the caller's own makes the refused line a rejection on such a platform.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	public async Task SendConfigAsync_WithAPattern_ReadsTheRefusedLineAsARejection(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = PlainShell(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_lines, new ConfigOptions { ErrorPattern = "command not found", EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Equal(0, failure.LineIndex);
	}

	/// <summary>
	/// Verifies that a send with no lines is not refused on such a platform: there is no line to reject.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNoLinesAndNoPatternOnAPlatformWithoutADefault_IsNotRefused()
	{
		// Arrange
		ScriptedDeviceTransport transport = PlainShell(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the one-shot client refuses the same send before a connection is made: no credentials are asked for, no transport is created, no device is tracked.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public async Task ClientSendConfigAsync_WithNoPatternOnAPlatformWithoutADefault_RefusesBeforeConnecting(string deviceType)
	{
		// Arrange
		FakeDeviceSessionFactory factory = new(_ => new ScriptedDeviceTransport(_time));
		RecordingCredentialProvider credentials = new(null);
		using ClientRig rig = new(options => options.DeviceType = deviceType, credentials, sessions: factory, time: _time);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST), _lines, new ConfigOptions(), Ct));

		// Assert
		Assert.Contains("ConfigOptions.ErrorPattern", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.Empty(factory.Connections);
		Assert.Empty(factory.Transports);
		Assert.Empty(credentials.Requests);
	}

	#endregion

	#region SaveAfter with ExitConfigMode off

	/// <summary>
	/// Verifies that a save requested from a configuration mode that the same send stays in is refused before anything is written, naming both options; the session
	/// stays untouched and the shell state stays known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfterAndExitConfigModeOff_RefusesBeforeAnyWrite()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true, ExitConfigMode = false }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Contains("SaveAfter", failure.Message, StringComparison.Ordinal);
		Assert.Contains("ExitConfigMode", failure.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Empty(device.AppliedConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the one-shot pre-connect guard refuses the same combination, on a platform with a save command, before a client would connect.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithSaveAfterAndExitConfigModeOff_ThrowsUnsupported()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(
			() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", _lines, new ConfigOptions { SaveAfter = true, ExitConfigMode = false }));

		// Assert
		Assert.Contains("SaveAfter", failure.Message, StringComparison.Ordinal);
		Assert.Contains("cisco_ios", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the save-only idiom is not affected: with both the entering and the leaving of configuration mode off, a save is not sent from a configuration prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveOnlyOptions_StillSaves()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		DeviceDriver driver = session.Driver;

		// Act
		Exception? guard = Record.Exception(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }));
		ConfigResult result = await session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.Null(guard);
		Assert.True(result.Saved);
	}

	/// <summary>
	/// Verifies that leaving configuration mode on (the default) and saving is fine, and that staying in configuration mode without a save is fine too.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithEitherOptionAlone_Passes()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		// Act
		Exception? saveAndExit = Record.Exception(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", _lines, new ConfigOptions { SaveAfter = true }));
		Exception? stay = Record.Exception(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", _lines, new ConfigOptions { ExitConfigMode = false }));

		// Assert
		Assert.Null(saveAndExit);
		Assert.Null(stay);
	}

	#endregion
}
