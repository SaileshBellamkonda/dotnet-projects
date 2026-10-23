// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that <see cref="DeviceSession"/> follows the login style of the descriptor of the session protocol, and not what the protocol is like otherwise: a dialog in the session runs the login of the platform and leaves out
/// the scan for an expired password, and a transport that authenticates while it connects runs the scan and no dialog. Every case pairs a protocol with a descriptor that says the opposite.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionLoginStyleTests
{
	private static readonly PlatformDescriptor _lab = CiscoDescriptors.Common with { Name = "lab", AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], DialogLogin = new DialogLoginSpec() };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that an SSH-like protocol that logs in with a dialog runs the login of the platform, and is not scanned for an expired account: the question for a password is the answer of the login to
	/// its own password, reported with the message of the login.
	/// </summary>
	[Fact]
	public async Task CreateAsync_ForAnSshLikeProtocolWithAnInBandDialogDescriptor_RunsTheLoginAndDoesNotScan()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("lab", () => new DescriptorDriver(_lab)).Build();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "router#");
		transport.Emit("Username: ");
		transport.Responder = write => write.TrimEnd('\r', '\n') switch
		{
			"netops" => [new ScriptChunk("Password: ")],
			TestSessions.PASSWORD => [new ScriptChunk("\r\nCurrent password: ")],
			_ => [],
		};
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "lab",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = registry,
			Transport = TransportDescriptor.ForSshLike() with { Login = TransportLoginStyle.InBandDialog },
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.NotEqual(ExpiredPasswordMarkers.MESSAGE, failure.Message);
		Assert.StartsWith("Dialog login failed", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a Telnet-like protocol that authenticates in the transport is scanned for an expired account like a shell session: the open ends at once, and the only write is the Enter key.
	/// </summary>
	[Fact]
	public async Task CreateAsync_ForATelnetLikeProtocolWithATransportAuthenticatedDescriptor_Scans()
	{
		// Arrange
		DeviceDriverRegistry registry = MultiProtocolLinux.Registry();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		_ = transport.On("\n", [new ScriptChunk(ExpiredPasswordSamples.LAB_OUTPUT)]);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "linux",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = registry,
			Transport = TransportDescriptor.ForTelnetLike() with { Login = TransportLoginStyle.TransportAuthenticated },
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal(ExpiredPasswordMarkers.MESSAGE, failure.Message);
		Assert.Equal(["\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies the one rule that says whether a session runs the login dialog of the platform: a login style whose transport authenticates does not, a login style that is a dialog in the session does.
	/// </summary>
	/// <param name="login">The login style of the session protocol.</param>
	/// <param name="runsDialog">Whether the login dialog is run.</param>
	[Theory]
	[InlineData(TransportLoginStyle.TransportAuthenticated, false)]
	[InlineData(TransportLoginStyle.InBandDialog, true)]
	public void RunsLoginDialog_ForAValidLoginStyle_IsTrueForTheDialogOnly(TransportLoginStyle login, bool runsDialog)
	{
		// Act
		bool runs = DeviceSession.RunsLoginDialog(login);

		// Assert
		Assert.Equal(runsDialog, runs);
	}

	/// <summary>
	/// Verifies that a login style that is no style, the unset one and a value outside the enumeration, never takes either path: it is refused with the fixed text of the match, and not taken for a transport that authenticates.
	/// </summary>
	/// <param name="login">The login style that is no style.</param>
	[Theory]
	[InlineData(TransportLoginStyle.Unspecified)]
	[InlineData((TransportLoginStyle)99)]
	public void RunsLoginDialog_ForALoginStyleThatIsNoStyle_IsRefusedWithTheFixedText(TransportLoginStyle login)
	{
		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => DeviceSession.RunsLoginDialog(login));

		// Assert
		Assert.Equal("The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.", failure.Message);
	}
}
