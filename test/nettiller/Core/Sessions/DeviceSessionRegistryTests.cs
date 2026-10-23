// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the driver registry of the connection options: a session, the session factory and the file channel of the factory have no registry of their own to fall back to, so options without one are refused with a fixed text before anything is opened,
/// and the registry that the options carry is the one that decides the driver.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection under test owns the transport and closes it.")]
public sealed class DeviceSessionRegistryTests
{
	private const string NO_REGISTRY = "The connection options carry no driver registry, so the device type cannot be resolved. Set DriverRegistry to the registry that the driver configuration of the host builds.";

	private static readonly DeviceDriverRegistry _stubOnly = DeviceDriverRegistry.CreateEmptyBuilder().Add("stub_os", static () => new DescriptorDriver(StubDescriptor())).Build();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PlatformDescriptor StubDescriptor() => LinuxShell.Descriptor with { Name = "stub_os" };

	// The options are built here, not by the helper of the test kit, so that a registry left out stays left out whatever default that helper has.
	private DeviceConnectionOptions Options(DeviceDriverRegistry? registry) =>
		new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "stub_os",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = registry,
			Transport = TransportDescriptor.ForSshLike(),
		};

	/// <summary>
	/// Verifies that a session built by hand over options without a registry is refused with the fixed text, that nothing is written to the transport, and that the transport is closed.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithOptionsWithoutARegistry_IsRefusedAndClosesTheTransport()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, Options(registry: null), Ct));

		// Assert
		Assert.Equal(NO_REGISTRY, failure.Message);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a session built by hand uses the registry of its options: a registry that holds one stub driver and no built-in one gives the session the stub driver.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithARegistryOfOnlyAStubDriver_UsesTheStubDriver()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "nettiller@linux01:~$ ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(_stubOnly), Ct);

		// Assert
		Assert.Equal("stub_os", session.DeviceType);
		Assert.IsType<DescriptorDriver>(session.Driver);
		Assert.Equal("stub_os", session.Driver.Platform.Name);
	}

	/// <summary>
	/// Verifies that the session factory refuses options without a registry with the fixed text before the transport layer is asked for anything.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_WithOptionsWithoutARegistry_IsRefusedBeforeAnythingIsOpened()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectAsync(Options(registry: null), Ct));

		// Assert
		Assert.Equal(NO_REGISTRY, failure.Message);
		Assert.Empty(ssh.Requests);
	}

	/// <summary>
	/// Verifies that the session factory decides the device type with the registry of the options: a device type that only the stub registry holds is opened, and the request names it.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_WithARegistryOfOnlyAStubDriver_OpensTheStubDevice()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(Options(_stubOnly), Ct);

		// Assert
		Assert.Equal("stub_os", session.DeviceType);
		Assert.IsType<DescriptorDriver>(session.Driver);
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal("stub_os", request.DeviceType);
	}

	/// <summary>
	/// Verifies that the file channel of the session factory refuses options without a registry with the fixed text before the transport layer is asked for anything.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_WithOptionsWithoutARegistry_IsRefusedBeforeAnythingIsOpened()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectFileChannelAsync(Options(registry: null), Ct));

		// Assert
		Assert.Equal(NO_REGISTRY, failure.Message);
		Assert.Empty(ssh.Requests);
	}

	/// <summary>
	/// Verifies that the file channel of the session factory decides the device type with the registry of the options: a device type that only the stub registry holds is opened without a shell.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_WithARegistryOfOnlyAStubDriver_OpensTheStubDevice()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceFileConnection connection = await factory.ConnectFileChannelAsync(Options(_stubOnly), Ct);

		// Assert
		Assert.Equal("stub_os", connection.DeviceType);
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal("stub_os", request.DeviceType);
		Assert.False(request.OpenShell);
	}
}
