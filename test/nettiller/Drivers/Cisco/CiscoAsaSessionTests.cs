// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_asa</c> driver that read nothing of the internals of the core: the count of configuration lines after the opening, the failed login and the failed enable, the lines of a configuration set, the commit refusal, the configuration read, the close in each mode, and the template platform.
/// </summary>
/// <remarks>
/// The expected write sequences are the commands of the ASA CLI for the configuration, the read of the configuration and the logout. The tests that read the driver or the base prompt that the session found, or the privileged, configuration-mode and save entry points of the session, are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that the terminal width the ASA driver sets from configuration mode while it prepares the session is not counted as a configuration line of
	/// the caller: a session starts with <see cref="DeviceSession.ConfigLinesSent"/> at zero, so a first failure before any line reads as "nothing sent".
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoAsa_LeavesConfigLinesSentAtZero()
	{
		// Arrange
		AsaScript device = new("ciscoasa");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.Contains("terminal width 511\n", transport.Writes);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a login that never reaches privileged mode fails with an authentication exception that carries no inner exception and no credentials. The firewall asks for the user name again after the
	/// refusal, which ends the dialogue, so one user name and one password are typed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoAsaWhenLoginIsRejected_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		AsaScript device = new("ciscoasa", loginUser: "netops", loginPassword: TestSessions.PASSWORD) { RejectLogin = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_asa", _time, secret: null);

		// Act
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(transport, options));

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(TestSessions.PASSWORD, exception.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(static write => write == "netops\n"));
		Assert.Equal(1, transport.Writes.Count(static write => write == TestSessions.PASSWORD + "\n"));
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a wrong enable secret is reported as a non-retriable enable mode failure without chaining a timeout, whose message
	/// would carry the read pattern. Retrying a wrong secret only risks locking the account.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoAsaWithWrongSecret_ThrowsAnEnableModeException()
	{
		// Arrange
		AsaScript device = new("ciscoasa", enableSecret: "different");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.Null(exception.InnerException);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(TestSessions.SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.False(device.Privileged);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set: enter, each command, exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommands_EntersSendsAndExitsConfigMode()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["interface GigabitEthernet0/0", "description inside"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface GigabitEthernet0/0\n", "description inside\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["interface GigabitEthernet0/0", "description inside"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a matched error pattern stops the send, leaves configuration mode, and reports the offending line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsDeviceConfigExceptionAndLeavesConfigMode()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "ERROR:" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface GigabitEthernet0/0", "bogus command", "description never sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("ERROR:", exception.MatchedError);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that the ASA has no commit model.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnAsa_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
	}

	/// <summary>
	/// Verifies that the running and startup configurations are retrieved with the Cisco commands.
	/// </summary>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public async Task GetConfigAsync_WithSource_SendsTheShowCommand(ConfigSource source, string command)
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		device.ShowOutputs[command] = [": Saved", "hostname ciscoasa"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		string config = await session.GetConfigAsync(source, Ct);

		// Assert
		Assert.Equal(": Saved\nhostname ciscoasa", config);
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
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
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
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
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

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every ASA device type is <c>cisco_asa</c>.
	/// </summary>
	[Theory]
	[InlineData("cisco_asa")]
	public void GetTemplatePlatform_WithAsaDeviceType_ReturnsCiscoAsa(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("cisco_asa", platform);
	}

	#endregion
}
