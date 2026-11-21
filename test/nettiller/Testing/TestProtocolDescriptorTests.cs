// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the descriptors of the replay and fake-device protocols: what each declares, how a driver accepts or refuses a session over them by login style, and how the port of a call is decided when a target names none. The protocols are
/// put under a stub factory with the generic selection verb, so what is judged is the descriptor and nothing of a transport.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestProtocolDescriptorTests : IDisposable
{
	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private const string NO_PROTOCOL = "No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.";

	private const string NO_DEFAULT_PORT = "The device port is not configured, and the session protocol of this credential domain has no default port. Set DeviceTarget.Port or NetTillerOptions.Port.";

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TransportDescriptor DescriptorOf(string key) => key switch
	{
		"replay" => ReplayProtocol.Descriptor,
		"fake" => FakeDeviceProtocol.Descriptor,
		_ => throw new ArgumentOutOfRangeException(nameof(key), "The test names a protocol that the package does not have."),
	};

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	private ServiceProvider BuildWith(string key, StubTransportFactory factory, Func<TransportDescriptor, TransportDescriptor>? change = null, Action<NetTillerOptions>? configure = null)
	{
		ServiceCollection services = new();
		TransportDescriptor descriptor = DescriptorOf(key);
		_ = services.AddHost(configure).UseCustomProtocol(Hosts.TEST_OWNER, change is null ? descriptor : change(descriptor), factory);
		return Build(services);
	}

	/// <summary>
	/// Verifies that each descriptor is, member for member, the one that these literals describe: its own key, the transport-authenticated login style, the nominal default port, no user name required, no statement about secrets, the file channel and the connection without a shell off for both protocols (each serves the
	/// interactive channel only), a configuration read that keeps its checks, and the telemetry name equal to the key. The whole record is compared, so a member that this test does not name cannot change unseen.
	/// </summary>
	/// <param name="key">The expected key of the protocol, which is also its telemetry name.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void Descriptor_OfAProtocol_IsTheOneTheLiteralsDescribe(string key)
	{
		// Arrange
		TransportDescriptor expected = new()
		{
			Key = key,
			DefaultPort = 22,
			RequiresUsername = false,
			AcceptedSecrets = TransportSecretKinds.None,
			Login = TransportLoginStyle.TransportAuthenticated,
			SupportsFileChannel = false,
			SupportsShelllessConnection = false,
			TelemetryName = key,
			SkipsConfigPreflight = false,
		};

		// Act
		TransportDescriptor descriptor = DescriptorOf(key);

		// Assert
		Assert.Equal(expected, descriptor);
	}

	/// <summary>
	/// Verifies that a session over a platform that lists the login style of the protocol reaches the factory, on the nominal port, with no credentials configured.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public async Task SendCommandAsync_OverAPlatformThatListsTheLogin_ReachesTheFactoryOnTheNominalPort(string key)
	{
		// Arrange
		StubTransportFactory factory = new(key);
		ServiceProvider provider = BuildWith(key, factory);

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(StubTransportFactory.REACHED, failure.Message);
		Assert.Equal([22], factory.Ports);
	}

	/// <summary>
	/// Verifies that a session over a platform that does not list the login style of the protocol is refused with the fixed text of an unsupported protocol, before the factory is asked for anything.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public async Task SendCommandAsync_OverAPlatformThatDoesNotListTheLogin_IsRefusedBeforeTheFactory(string key)
	{
		// Arrange
		StubTransportFactory factory = new(key);
		ServiceProvider provider = BuildWith(key, factory);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.DIALOG_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NOT_SUPPORTED, refusal.Message);
		Assert.Equal(0, factory.Requests);
	}

	/// <summary>
	/// Verifies that a credential domain that selected no protocol is refused with the fixed text for it, also when the default domain of the same container selected a protocol: a domain never uses the descriptor of another one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_InADomainWithoutADescriptor_IsRefusedAlthoughTheDefaultDomainHasOne()
	{
		// Arrange
		StubTransportFactory factory = new("replay");
		ServiceCollection services = new();
		_ = services.AddHost().UseCustomProtocol(Hosts.TEST_OWNER, ReplayProtocol.Descriptor, factory);
		_ = services.AddNetTiller(configure: null, serviceKey: "lab");
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NO_PROTOCOL, refusal.Message);
		Assert.Equal(0, factory.Requests);
	}

	/// <summary>
	/// Verifies that a target which names no port and a domain whose options name none resolve to the nominal default port of the protocol, through the endpoint resolver of the domain.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void TryResolve_WithNoPortNamed_ReturnsTheNominalDefaultPort(string key)
	{
		// Arrange
		ServiceProvider provider = BuildWith(key, new StubTransportFactory(key));

		// Act
		bool resolved = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 22), endpoint);
	}

	/// <summary>
	/// Verifies that the port of the target wins over both the port of the options and the nominal default port.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void TryResolve_WithAPortOnTheTarget_PrefersItToTheOptionsAndTheDefault(string key)
	{
		// Arrange
		ServiceProvider provider = BuildWith(key, new StubTransportFactory(key), configure: static options => options.Port = 830);

		// Act
		bool resolved = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(Hosts.DEVICE_HOST, Port: 2222), out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 2222), endpoint);
	}

	/// <summary>
	/// Verifies that the port of the options wins over the nominal default port when the target names none.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void TryResolve_WithAPortInTheOptions_PrefersItToTheDefault(string key)
	{
		// Arrange
		ServiceProvider provider = BuildWith(key, new StubTransportFactory(key), configure: static options => options.Port = 830);

		// Act
		bool resolved = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 830), endpoint);
	}

	/// <summary>
	/// Verifies that a descriptor without a default port leaves a call that names no port unresolved and refused with the fixed text for it, before the factory is asked, while a port that is named still resolves.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public async Task SendCommandAsync_WithoutADefaultPort_IsRefusedUnlessAPortIsNamed(string key)
	{
		// Arrange
		StubTransportFactory factory = new(key);
		ServiceProvider provider = BuildWith(key, factory, static descriptor => descriptor with { DefaultPort = null });
		IDeviceEndpointResolver resolver = provider.GetRequiredService<IDeviceEndpointResolver>();

		// Act
		bool unresolved = resolver.TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? none);
		bool named = resolver.TryResolve(new DeviceTarget(Hosts.DEVICE_HOST, Port: 2222), out DeviceEndpoint? endpoint);
		DeviceConnectionException refusal = await Assert.ThrowsAsync<DeviceConnectionException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.False(unresolved);
		Assert.Null(none);
		Assert.True(named);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 2222), endpoint);
		Assert.Equal(NO_DEFAULT_PORT, refusal.Message);
		Assert.Equal(0, factory.Requests);
	}
}
