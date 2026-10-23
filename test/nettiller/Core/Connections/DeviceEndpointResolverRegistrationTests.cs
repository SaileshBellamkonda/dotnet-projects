// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the registration of <see cref="IDeviceEndpointResolver"/>: every credential domain has a resolver over its own options and the descriptor of its own protocol, the default domain and a keyed one do not
/// share them, and a client that was replaced by the host does not take the resolver with it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceEndpointResolverRegistrationTests
{
	private const string LAB = "lab";

	private const string OWNER = "Acme.Tests";

	private static readonly DeviceTarget _portless = new("device.example.com", DeviceType: "linux");

	private static int? PortOf(IDeviceEndpointResolver resolver) => resolver.TryResolve(_portless, out DeviceEndpoint? endpoint) ? endpoint.Port : null;

	/// <summary>
	/// Verifies that <c>AddNetTiller</c> alone registers a resolver for the default domain and for a keyed one, that each is one instance, and that a domain without a protocol has no default port.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersAResolverForEachDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceEndpointResolver defaults = provider.GetRequiredService<IDeviceEndpointResolver>();
		IDeviceEndpointResolver keyed = provider.GetRequiredKeyedService<IDeviceEndpointResolver>(LAB);

		// Assert
		Assert.NotSame(defaults, keyed);
		Assert.Same(defaults, provider.GetRequiredService<IDeviceEndpointResolver>());
		Assert.Same(keyed, provider.GetRequiredKeyedService<IDeviceEndpointResolver>(LAB));
		Assert.Null(PortOf(defaults));
		Assert.Null(PortOf(keyed));
	}

	/// <summary>
	/// Verifies that each domain resolves the default port of the protocol it selected, and that a keyed domain which selected none does not fall back to the protocol of the default domain.
	/// </summary>
	[Fact]
	public void TryResolve_UsesTheDescriptorOfTheOwnDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForTelnetLike(), new StubFactory("telnet"));
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(serviceKey: "prod").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), new StubFactory("ssh"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(23, PortOf(provider.GetRequiredService<IDeviceEndpointResolver>()));
		Assert.Null(PortOf(provider.GetRequiredKeyedService<IDeviceEndpointResolver>(LAB)));
		Assert.Equal(22, PortOf(provider.GetRequiredKeyedService<IDeviceEndpointResolver>("prod")));
	}

	/// <summary>
	/// Verifies that each domain applies its own <see cref="NetTillerOptions.Port"/> and host, and that the port of the options wins over the default port of the protocol.
	/// </summary>
	[Fact]
	public void TryResolve_UsesTheOptionsOfTheOwnDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Port = 2200).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), new StubFactory("ssh"));
		_ = services.AddNetTiller(static options => options.Host = "lab.example.com", serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), new StubFactory("ssh"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		bool defaults = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(string.Empty), out DeviceEndpoint? fromDefault);
		bool keyed = provider.GetRequiredKeyedService<IDeviceEndpointResolver>(LAB).TryResolve(new DeviceTarget(string.Empty), out DeviceEndpoint? fromKeyed);

		// Assert
		Assert.False(defaults);
		Assert.Null(fromDefault);
		Assert.True(keyed);
		Assert.Equal(new DeviceEndpoint("lab.example.com", 22), fromKeyed);
		Assert.Equal(2200, PortOf(provider.GetRequiredService<IDeviceEndpointResolver>()));
	}

	/// <summary>
	/// Verifies that the default port the resolver reports is the one of the descriptor as the container resolves it, so a default port that a protocol reads from its options reaches the resolver.
	/// </summary>
	[Fact]
	public void TryResolve_ReportsTheDefaultPortThatTheProtocolReadsFromItsOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), static _ => 2222, static _ => new StubFactory("ssh"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(2222, PortOf(provider.GetRequiredService<IDeviceEndpointResolver>()));
	}

	/// <summary>
	/// Verifies that a resolver the host registered itself is kept, as every registration of <c>AddNetTiller</c> is.
	/// </summary>
	[Fact]
	public void AddNetTiller_KeepsAResolverTheHostRegistered()
	{
		// Arrange
		ServiceCollection services = new();
		IDeviceEndpointResolver own = new FixedResolver();
		_ = services.AddSingleton(own);
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Same(own, provider.GetRequiredService<IDeviceEndpointResolver>());
	}

	/// <summary>
	/// Verifies that a client the host replaced with its own does not stop the resolver from being registered: the resolver is built from the options, the registry and the descriptor, not from the client.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAReplacedClient_StillRegistersTheResolver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<INetTillerClient>(new FakeClient());
		_ = services.AddNetTiller().UseCustomProtocol(OWNER, TransportDescriptor.ForTelnetLike(), new StubFactory("telnet"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(23, PortOf(provider.GetRequiredService<IDeviceEndpointResolver>()));
	}

	/// <summary>A client that is not the client of NetTiller: every member is unsupported.</summary>
	private sealed class FakeClient : INetTillerClient
	{
		public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class FixedResolver : IDeviceEndpointResolver
	{
		public bool TryResolve(DeviceTarget target, [NotNullWhen(true)] out DeviceEndpoint? endpoint)
		{
			endpoint = new DeviceEndpoint("fixed.example.com", 1);
			return true;
		}
	}

	private sealed class StubFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
