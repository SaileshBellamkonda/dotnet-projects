// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_ios</c> and <c>cisco_xe</c> drivers that read nothing of the internals of the core: the sending of a command, the refusal of the configuration mode from the user mode, the refusal of a commit, the close in each mode, and the Telnet session.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for sending a command and logging out. The tests that read the driver or the base prompt that the session found, or the privileged, configuration-mode and save entry points of the session, are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Sending a command

	/// <summary>
	/// Verifies that the prompt is re-detected (one Enter) before the command is written.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowVersion_WritesEnterThenCommandAndReturnsCleanOutput()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show version"] = ["Cisco IOS Software, Version 15.2", "router uptime is 3 days"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Cisco IOS Software, Version 15.2\nrouter uptime is 3 days", result.Output);
		Assert.Equal("router#", result.Prompt);
		Assert.Equal("show version", result.Command);
	}

	/// <summary>
	/// Verifies that disabling prompt re-detection skips the extra Enter.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutRefreshPrompt_WritesOnlyTheCommand()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { RefreshPrompt = false }, Ct);

		// Assert
		Assert.Equal(["show clock\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("12:00:00 UTC", result.Output);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies that entering configuration mode from user mode fails with a mode exception.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_FromUserMode_ThrowsDeviceModeException()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	#endregion

	#region Save and commit

	/// <summary>
	/// Verifies that IOS has no commit model.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnIos_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the privileged mode, logs out with <c>exit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InPrivilegedMode_WritesExitAtOnce()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing while in configuration mode leaves it before logging out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigMode_LeavesConfigModeThenLogsOut()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(device.InConfig);
		Assert.Contains("end\n", transport.Writes);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
	}

	#endregion

	/// <summary>
	/// Verifies that a telnet device type writes the Enter key of the platform, a line feed, like the SSH form; the Telnet transport turns it into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoIosTelnet_WritesTheEnterOfThePlatform()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal("\n", transport.Writes[0]);
		Assert.Equal("terminal width 511\n", transport.Writes[1]);
	}
}
