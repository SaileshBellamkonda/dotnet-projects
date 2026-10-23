// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of the descriptor that <c>UseCustomProtocol</c> registers with the factory: it is registered for the credential domain of the builder only (keyed, with no fallback), a selection replaces the descriptor of the domain together
/// with the factory, and a client reads the descriptor of its own domain and carries it on the connections it opens.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseCustomProtocolDescriptorTests : IDisposable
{
	private const string OWNER = "Acme.Links";

	private const string LAB = "lab";

	private const string PROD = "prod";

	private static readonly DeviceTarget _target = new("device.example.com", Port: 2222, DeviceType: "generic");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="UseCustomProtocolDescriptorTests"/> class.</summary>
	public UseCustomProtocolDescriptorTests()
	{
		_farm = new ScriptedDeviceFarm(_time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "generic";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
	}

	private static StubFactory Stub(string name) => new(name);

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	#region Registering

	/// <summary>
	/// Verifies that a selection in the default domain registers the descriptor without a key, and none for a keyed domain.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InTheDefaultDomain_RegistersTheDescriptorUnkeyed()
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor descriptor = TransportDescriptor.ForCustom("acme-link");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, descriptor, Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(descriptor, provider.GetRequiredService<TransportDescriptor>());
		Assert.Null(provider.GetKeyedService<TransportDescriptor>(LAB));
	}

	/// <summary>
	/// Verifies that a selection from the builder of a keyed domain registers the descriptor for that key only: the default domain has none, and no fallback reaches the keyed domain from it.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InAKeyedDomain_RegistersTheDescriptorForThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor descriptor = TransportDescriptor.ForCustom("acme-link");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseCustomProtocol(OWNER, descriptor, Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(descriptor, provider.GetRequiredKeyedService<TransportDescriptor>(LAB));
		Assert.Null(provider.GetService<TransportDescriptor>());
		Assert.Null(provider.GetKeyedService<TransportDescriptor>(PROD));
	}

	/// <summary>
	/// Verifies that the overload that creates the factory from the container registers the same descriptor, at once and not when the container creates the factory.
	/// </summary>
	/// <param name="keyed">Whether the domain has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_WithAFactoryDelegate_RegistersTheDescriptor(bool keyed)
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor descriptor = TransportDescriptor.ForCustom("acme-link");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: keyed ? LAB : null).UseCustomProtocol(OWNER, descriptor, _ => Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(descriptor, keyed ? provider.GetRequiredKeyedService<TransportDescriptor>(LAB) : provider.GetRequiredService<TransportDescriptor>());
	}

	/// <summary>
	/// Verifies that selecting the same protocol again leaves one descriptor, the last one, and that selecting another protocol replaces the descriptor with the factory, so a domain never holds two.
	/// </summary>
	/// <param name="keyed">Whether the domain has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_Again_LeavesOneDescriptorOfTheLastSelection(bool keyed)
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor first = TransportDescriptor.ForCustom("acme-link");
		TransportDescriptor again = first with { RequiresUsername = true };
		TransportDescriptor other = TransportDescriptor.ForCustom("acme-other");
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: keyed ? LAB : null);

		// Act
		_ = builder.UseCustomProtocol(OWNER, first, Stub("acme-link")).UseCustomProtocol(OWNER, again, Stub("acme-link"));
		using ServiceProvider afterAgain = services.BuildServiceProvider();
		TransportDescriptor[] heldAfterAgain = [.. DescriptorsOf(afterAgain, keyed ? LAB : null)];
		_ = builder.UseCustomProtocol(OWNER, other, Stub("acme-other"));
		using ServiceProvider afterOther = services.BuildServiceProvider();
		TransportDescriptor[] heldAfterOther = [.. DescriptorsOf(afterOther, keyed ? LAB : null)];

		// Assert
		Assert.Same(again, Assert.Single(heldAfterAgain));
		Assert.Same(other, Assert.Single(heldAfterOther));
	}

	/// <summary>
	/// Verifies that a selection in one credential domain leaves the descriptor of every other domain alone.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InOneDomain_LeavesTheDescriptorOfOtherDomainsAlone()
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		TransportDescriptor other = TransportDescriptor.ForCustom("acme-link");
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, ssh, Stub("ssh"));
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomProtocol(OWNER, telnet, Stub("telnet"));

		// Act
		_ = services.AddNetTiller(serviceKey: PROD).UseCustomProtocol(OWNER, other, Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(ssh, provider.GetRequiredService<TransportDescriptor>());
		Assert.Same(telnet, provider.GetRequiredKeyedService<TransportDescriptor>(LAB));
		Assert.Same(other, provider.GetRequiredKeyedService<TransportDescriptor>(PROD));
	}

	#endregion

	#region The client reads the descriptor of its domain

	/// <summary>
	/// Verifies that the client of the default domain carries the descriptor of the active protocol on the connection it opens.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_OfTheDefaultDomain_CarriesTheDescriptorOfTheActiveProtocolOnTheConnection()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, descriptor, Stub("ssh"));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(descriptor, _farm.Factory.Connections.Single().Transport);
	}

	/// <summary>
	/// Verifies that the client of a keyed domain carries the descriptor of its own protocol, that a second domain carries another one, and that a keyed domain which selected no protocol is refused and does not fall back to the default
	/// domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_OfEachDomain_CarriesTheDescriptorOfItsOwnProtocol_WithNoFallback()
	{
		// Arrange
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, ssh, Stub("ssh"));
		_ = services.AddNetTiller(Domain, LAB).UseCustomProtocol(OWNER, telnet, Stub("telnet"));
		_ = services.AddNetTiller(Domain, PROD);
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>(LAB).SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredKeyedService<INetTillerClient>(PROD).SendCommandAsync(_target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(2, _farm.Factory.Connections.Count);
		Assert.Same(ssh, _farm.Factory.Connections[0].Transport);
		Assert.Same(telnet, _farm.Factory.Connections[1].Transport);
		Assert.Equal(ProtocolSupport.NO_PROTOCOL, failure.Message);
	}

	/// <summary>
	/// Verifies that switching the protocol of a domain switches the descriptor its client carries: the last selection is the active one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_AfterTheProtocolWasSwitched_CarriesTheDescriptorOfTheLastSelection()
	{
		// Arrange
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, ssh, Stub("ssh")).UseCustomProtocol(OWNER, telnet, Stub("telnet"));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(telnet, _farm.Factory.Connections.Single().Transport);
	}

	/// <summary>
	/// Verifies that a domain with a factory that was registered in the service collection directly, with no verb, has no descriptor, and that its client refuses a call with the fixed text before a connection is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_WithoutASelectedProtocol_IsRefusedBeforeAConnectionIsOpened()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain);
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(ProtocolSupport.NO_PROTOCOL, failure.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	#endregion

	private static IEnumerable<TransportDescriptor> DescriptorsOf(IServiceProvider provider, string? domain) =>
		domain is null ? provider.GetServices<TransportDescriptor>() : provider.GetKeyedServices<TransportDescriptor>(domain);

	private sealed class StubFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
