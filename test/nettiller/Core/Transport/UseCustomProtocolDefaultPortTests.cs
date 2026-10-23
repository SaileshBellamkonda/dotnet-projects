// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of the <c>UseCustomProtocol</c> overload that takes the source of the default port: the port a protocol package reads from its own options replaces the default port of the descriptor, it is read once when the descriptor is
/// first resolved, and the descriptor stays per credential domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseCustomProtocolDefaultPortTests
{
	private const string OWNER = "Acme.Links";

	private const string LAB = "lab";

	private const string LINK = "acme-link";

	private static TransportDescriptor Link(int? defaultPort = null) => TransportDescriptor.ForCustom(LINK) with { DefaultPort = defaultPort };

	/// <summary>
	/// Verifies that a port from the source replaces the default port of the descriptor, in the default domain and in a keyed one, and that the rest of the descriptor is kept.
	/// </summary>
	/// <param name="keyed">Whether the domain has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_WithADefaultPortSource_RegistersTheDescriptorWithThatPort(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		TransportDescriptor declared = Link(4000);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseCustomProtocol(OWNER, declared, static _ => 5000, static _ => new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		TransportDescriptor descriptor = domain is null ? provider.GetRequiredService<TransportDescriptor>() : provider.GetRequiredKeyedService<TransportDescriptor>(domain);
		Assert.Equal(declared with { DefaultPort = 5000 }, descriptor);
		Assert.Null(domain is null ? provider.GetKeyedService<TransportDescriptor>(LAB) : provider.GetService<TransportDescriptor>());
	}

	/// <summary>
	/// Verifies that a source that names no port keeps the default port of the descriptor, and that the descriptor is then the one that was passed.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithADefaultPortSourceThatNamesNone_KeepsTheDefaultPortOfTheDescriptor()
	{
		// Arrange
		ServiceCollection services = new();
		TransportDescriptor declared = Link(4000);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, declared, static _ => null, static _ => new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(declared, provider.GetRequiredService<TransportDescriptor>());
		Assert.Equal(4000, provider.GetRequiredService<TransportDescriptor>().DefaultPort);
	}

	/// <summary>
	/// Verifies that a source that names no port leaves a descriptor without a default port without one.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithADefaultPortSourceThatNamesNone_LeavesAProtocolWithoutADefaultPortWithout()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, Link(), static _ => null, static _ => new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Null(provider.GetRequiredService<TransportDescriptor>().DefaultPort);
	}

	/// <summary>
	/// Verifies that the source is not asked when the verb is called, that it is asked once when the descriptor is first resolved, and that the descriptor keeps that port however often it is resolved afterwards.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_AsksTheDefaultPortSourceOnce_WhenTheDescriptorIsFirstResolved()
	{
		// Arrange
		ServiceCollection services = new();
		int asked = 0;
		int port = 5000;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, Link(4000), _ =>
		{
			asked++;
			return port;
		}, static _ => new StubFactory(LINK));
		int askedByTheVerb = asked;
		using ServiceProvider provider = services.BuildServiceProvider();
		TransportDescriptor first = provider.GetRequiredService<TransportDescriptor>();
		port = 6000;
		TransportDescriptor second = provider.GetRequiredService<TransportDescriptor>();

		// Assert
		Assert.Equal(0, askedByTheVerb);
		Assert.Equal(1, asked);
		Assert.Same(first, second);
		Assert.Equal(5000, second.DefaultPort);
	}

	/// <summary>
	/// Verifies that the source is asked with the service provider of the container, which is how a protocol reads the named options of its credential domain.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_PassesTheServiceProviderToTheDefaultPortSource()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton(new PortHolder(7000));

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseCustomProtocol(OWNER, Link(), static provider => provider.GetRequiredService<PortHolder>().Port, static _ => new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(7000, provider.GetRequiredKeyedService<TransportDescriptor>(LAB).DefaultPort);
	}

	/// <summary>
	/// Verifies that selecting another protocol afterwards replaces the descriptor that carries the port of the source: the domain holds one descriptor, and the source of the first selection is not asked any more.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_AfterADefaultPortSource_ReplacesTheDescriptorOfThatSelection()
	{
		// Arrange
		ServiceCollection services = new();
		int asked = 0;
		TransportDescriptor replacement = TransportDescriptor.ForCustom("other-link");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseCustomProtocol(OWNER, Link(), _ =>
			{
				asked++;
				return 5000;
			}, static _ => new StubFactory(LINK))
			.UseCustomProtocol(OWNER, replacement, new StubFactory("other-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(replacement, Assert.Single(provider.GetServices<TransportDescriptor>()));
		Assert.Equal(0, asked);
	}

	/// <summary>
	/// Verifies that a source that names a port outside 1 to 65535 is refused when the descriptor is resolved, with the fixed text of the descriptor.
	/// </summary>
	/// <param name="port">The port the source names.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(65536)]
	[InlineData(-1)]
	public void UseCustomProtocol_WithADefaultPortOutOfRange_IsRefusedWhenTheDescriptorIsResolved(int port)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol(OWNER, Link(), _ => port, static _ => new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetRequiredService<TransportDescriptor>());

		// Assert
		Assert.Contains("A default port is 1 to 65535.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the guards of the overload.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithADefaultPortSource_RefusesMissingArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => ((INetTillerBuilder)null!).UseCustomProtocol(OWNER, Link(), static _ => 1, static _ => new StubFactory(LINK)));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, null!, static _ => 1, static _ => new StubFactory(LINK)));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, Link(), (Func<IServiceProvider, int?>)null!, static _ => new StubFactory(LINK)));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, Link(), static _ => 1, (Func<IServiceProvider, IDeviceTransportFactory>)null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseCustomProtocol("not valid!", Link(), static _ => 1, static _ => new StubFactory(LINK)));
	}

	private sealed record PortHolder(int Port);

	private sealed class StubFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
