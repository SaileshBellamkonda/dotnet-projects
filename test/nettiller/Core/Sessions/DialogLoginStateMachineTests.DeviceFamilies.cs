// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DialogLoginStateMachineTests
{
	#region Every registered _telnet family reaches a working prompt

	/// <summary>Verifies that <c>cisco_nxos_telnet</c> completes the Telnet login and the NX-OS session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_CiscoNxosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("cisco_nxos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("CiscoNxosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("switch", session.BasePrompt);
	}

	/// <summary>Verifies that <c>cisco_xr_telnet</c> completes the Telnet login and the IOS-XR session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_CiscoXrTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("cisco_xr", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("CiscoXrDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("RP/0/RP0/CPU0:router", session.BasePrompt);
	}

	/// <summary>Verifies that <c>arista_eos_telnet</c> completes the Telnet login and the Arista session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_AristaEosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("arista_eos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("AristaDriver", session.Driver.GetType().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", session.Driver.GetType().Assembly.GetName().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("arista1", session.BasePrompt);
	}

	/// <summary>Verifies that <c>juniper_junos_telnet</c> completes the Telnet login and the Junos session preparation that follows it.</summary>
	[Fact]
	public async Task DialogLoginAsync_JuniperJunosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		RequireDialogLogin(transport, "netops", TestSessions.PASSWORD);
		DeviceConnectionOptions options = TestSessions.Options("juniper_junos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("JuniperJunosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("netops@junos1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a PAN-OS firewall that is still starting answers the password of a Telnet login with its own text: that is a retriable connection failure and no failed login.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PaloAltoPanosStillStarting_ThrowsARetriableConnectionFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "admin@PA-VM> ");
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (!write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			transport.Close();
			return [new ScriptChunk("\r\nCannot connect to management server\r\n")];
		};

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("paloalto_panos", transport, time, TransportDescriptor.ForTelnetLike());

		// Assert
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.Contains("still starting", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <c>paloalto_panos_telnet</c> ends the Telnet login at the first prompt, and that the three setup commands that follow are each answered with an echo and a prompt.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PaloAltoPanosTelnet_CompletesLoginAndReachesThePrompt()
	{
		// Arrange
		const string PROMPT = "admin@PA-VM> ";
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: PROMPT);
		bool loggedIn = false;
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				string line = write.TrimEnd('\r', '\n');
				if (line.Length == 0)
				{
					return [new ScriptChunk("\r\n" + PROMPT)];
				}

				if (line is "set cli scripting-mode on" or "set cli pager off" or "set cli terminal width 500")
				{
					return [new ScriptChunk(line + "\r\n" + PROMPT)];
				}

				return [new ScriptChunk(line + "\r\n" + PROMPT)];
			}

			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\n" + PROMPT)];
			}

			if (write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options("paloalto_panos", time, protocol: TransportDescriptor.ForTelnetLike());

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("PaloAltoPanosDriver", session.Driver.GetType().Name);
		Assert.True(session.IsAlive);
		Assert.Equal("admin@PA-VM", session.BasePrompt);
	}

	/// <summary>Verifies that <c>generic_termserver_telnet</c> (the alternate spelling of the terminal-server driver's Telnet key) also writes nothing during login.</summary>
	[Fact]
	public async Task DialogLoginAsync_GenericTermserverTelnet_AlsoUsesTerminalServerDriverAndWritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		DeviceConnectionOptions options = TestSessions.Options(GENERIC_TERMSERVER, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.IsType<TerminalServerDriver>(session.Driver);
		Assert.True(session.IsAlive);
		Assert.Equal(string.Empty, session.BasePrompt);
		string write = Assert.Single(transport.Writes);
		Assert.Equal("\n", write);
	}

	#endregion
}
