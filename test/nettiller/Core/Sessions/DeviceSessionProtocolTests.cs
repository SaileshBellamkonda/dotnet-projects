// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests that a session is only opened over a session protocol that the options name and whose login style the platform of the driver accepts: <see cref="DeviceSession.CreateAsync"/> and the session factory refuse options
/// without a descriptor, and a protocol that logs in the way the platform does not accept, with a fixed text, whatever the protocol is called, and they close the transport they were given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionProtocolTests
{
	private const string NO_PROTOCOL = "No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.";

	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private DeviceConnectionOptions Options(string deviceType, TransportDescriptor? transport) =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = deviceType,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			Transport = transport,
		};

	/// <summary>
	/// Verifies that options without a descriptor of the session protocol are refused with the fixed text, that nothing is written to the transport, and that the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithoutADescriptor_IsRefusedAndClosesTheTransport()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		DeviceConnectionOptions options = Options("linux", transport: null);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal(NO_PROTOCOL, failure.Message);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a protocol whose login style the platform does not accept is refused with the fixed text, and that the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAProtocolWhoseLoginStyleThePlatformDoesNotAccept_IsRefusedAndClosesTheTransport()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		DeviceConnectionOptions options = Options("linux", TransportDescriptor.ForTelnetLike());

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal(NOT_SUPPORTED, failure.Message);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a device type with a protocol suffix is an unsupported device type, and that the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithADeviceTypeThatCarriesAProtocolSuffix_IsRefusedAsAnUnsupportedDeviceType()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		DeviceConnectionOptions options = Options("linux_ssh", TransportDescriptor.ForSshLike());

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal("Unsupported device type 'linux_ssh'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", failure.Message);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the protocol of the session is the descriptor it was given and not a protocol read from the device type, and that a protocol of a name of its own that logs in as SSH does is accepted by a platform that accepts that login style.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithACustomProtocolThatLogsInInTheTransport_OpensAndReportsTheKindOfTheDescriptor()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		TransportDescriptor replay = TransportDescriptor.ForCustom("replay");
		DeviceConnectionOptions options = Options("linux", replay);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("replay", session.Protocol.Key);
	}

	/// <summary>
	/// Verifies that the name of the protocol plays no part in the match: a protocol named like Telnet that logs in in the transport is accepted by a platform that accepts only that login style, and the protocol of the session is
	/// the descriptor.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAProtocolNamedTelnetThatLogsInInTheTransport_IsAcceptedByAPlatformThatAcceptsTheTransportLoginOnly()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		DeviceConnectionOptions options = Options("linux", TransportDescriptor.ForCustom("telnet"));

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Assert
		Assert.Equal("telnet", session.Protocol.Key);
	}

	/// <summary>
	/// Verifies that the name of the protocol plays no part in the refusal either: a protocol named like SSH whose login is a dialog is refused by a platform that accepts only the login of a transport, with the fixed text,
	/// before anything is written, and the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAProtocolNamedSshWhoseLoginIsADialog_IsRefusedByAPlatformThatAcceptsTheTransportLoginOnly()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");
		DeviceConnectionOptions options = Options("linux", TransportDescriptor.ForCustom("ssh") with { Login = TransportLoginStyle.InBandDialog });

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal(NOT_SUPPORTED, failure.Message);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the session factory refuses options without a descriptor before it opens a transport, and a protocol whose login style the platform does not accept before it too.
	/// </summary>
	/// <param name="telnet">Whether the options carry the Telnet-like descriptor; otherwise none.</param>
	/// <param name="expected">The fixed text of the refusal.</param>
	[Theory]
	[InlineData(false, NO_PROTOCOL)]
	[InlineData(true, NOT_SUPPORTED)]
	public async Task ConnectAsync_WithoutAProtocolThePlatformAccepts_IsRefusedBeforeATransportIsOpened(bool telnet, string expected)
	{
		// Arrange
		ScriptedTransportFactory factory = new(TestProtocols.SSH, _time, new EventLog());
		DeviceSessionFactory sessions = new([factory]);
		DeviceConnectionOptions options = Options("linux", telnet ? TransportDescriptor.ForTelnetLike() : null);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => sessions.ConnectAsync(options, Ct));
		DeviceUnsupportedException fileFailure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => sessions.ConnectFileChannelAsync(options, Ct));

		// Assert
		Assert.Equal(expected, failure.Message);
		Assert.Equal(expected, fileFailure.Message);
	}
}
