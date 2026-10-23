// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Tests of <see cref="NetTillerCapabilityBuilderExtensions.AddCapabilityProvider{TCapability, TProvider}"/> and <see cref="ServiceProviderCapabilityRegistry"/>: registration order, idempotence, and providers that the builder registers and a lease then uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CapabilityRegistrationTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class FirstProvider : IDeviceCapabilityProvider<PlainFacility>
	{
		public ValueTask<PlainFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<PlainFacility?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondProvider : IDeviceCapabilityProvider<PlainFacility>
	{
		public ValueTask<PlainFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<PlainFacility?>(new PlainFacility());
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class OtherProvider : IDeviceCapabilityProvider<OtherFacility>
	{
		public ValueTask<OtherFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<OtherFacility?>(new OtherFacility());
	}

	/// <summary>
	/// Verifies that providers registered through the builder are listed in the order they were registered.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_ListsTheProvidersInRegistrationOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>().AddCapabilityProvider<PlainFacility, SecondProvider>());
		using ServiceProvider provider = services.BuildServiceProvider();
		ServiceProviderCapabilityRegistry registry = new(provider);

		// Act
		IReadOnlyList<IDeviceCapabilityProvider<PlainFacility>> providers = registry.GetProviders<PlainFacility>();

		// Assert
		Assert.Collection(providers, static first => Assert.IsType<FirstProvider>(first), static second => Assert.IsType<SecondProvider>(second));
	}

	/// <summary>
	/// Verifies that the order is the order of registration whatever the names of the types are.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_RegisteredInTheOtherOrder_ListsTheOtherOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, SecondProvider>().AddCapabilityProvider<PlainFacility, FirstProvider>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<IDeviceCapabilityProvider<PlainFacility>> providers = new ServiceProviderCapabilityRegistry(provider).GetProviders<PlainFacility>();

		// Assert
		Assert.Collection(providers, static first => Assert.IsType<SecondProvider>(first), static second => Assert.IsType<FirstProvider>(second));
	}

	/// <summary>
	/// Verifies that registering the same provider again, from the same or another credential domain, adds none: a plugin that is configured once per domain registers its provider once.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_Again_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>().AddCapabilityProvider<PlainFacility, FirstProvider>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<IDeviceCapabilityProvider<PlainFacility>> providers = new ServiceProviderCapabilityRegistry(provider).GetProviders<PlainFacility>();

		// Assert
		_ = Assert.Single(providers);
	}

	/// <summary>
	/// Verifies that the provider is a singleton: every lease asks the same instance.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_RegistersASingleton()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>());
		using ServiceProvider provider = services.BuildServiceProvider();
		ServiceProviderCapabilityRegistry registry = new(provider);

		// Act
		IDeviceCapabilityProvider<PlainFacility> first = registry.GetProviders<PlainFacility>().Single();
		IDeviceCapabilityProvider<PlainFacility> second = registry.GetProviders<PlainFacility>().Single();

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that facilities do not mix: the providers of one facility are not listed for another.
	/// </summary>
	[Fact]
	public void GetProviders_ForAFacilityNobodyProvides_IsEmpty()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<IDeviceCapabilityProvider<OtherFacility>> providers = new ServiceProviderCapabilityRegistry(provider).GetProviders<OtherFacility>();

		// Assert
		Assert.Empty(providers);
	}

	/// <summary>
	/// Verifies that the registry of a client without plugins lists no provider for any facility.
	/// </summary>
	[Fact]
	public void None_ListsNoProvider()
	{
		// Act
		IReadOnlyList<IDeviceCapabilityProvider<PlainFacility>> providers = ServiceProviderCapabilityRegistry.None.GetProviders<PlainFacility>();

		// Assert
		Assert.Empty(providers);
	}

	/// <summary>
	/// Verifies that providers registered through the builder serve a lease built on the registry of the container, which asks them in order: the first declines, the second serves.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The idle transport is a double that holds nothing; the lease does not own it.")]
	public async Task AddCapabilityProvider_RegistersProviders_ThatALeaseAsksInOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<PlainFacility, FirstProvider>().AddCapabilityProvider<PlainFacility, SecondProvider>().AddCapabilityProvider<OtherFacility, OtherProvider>());
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using LeaseCapabilities lease = new(new ServiceProviderCapabilityRegistry(provider), "linux", TransportDescriptor.ForSshLike(), new IdleTransport(), new BoundedCloser(TimeSpan.FromSeconds(5), TimeProvider.System, logger: null, "device.example.com", 22, "linux"));

		// Act
		PlainFacility? plain = await lease.GetAsync<PlainFacility>(Ct);
		OtherFacility? other = await lease.GetAsync<OtherFacility>(Ct);

		// Assert
		Assert.NotNull(plain);
		Assert.NotNull(other);
	}

	/// <summary>
	/// Verifies that the argument is checked.
	/// </summary>
	[Fact]
	public void AddCapabilityProvider_RefusesANullBuilder()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerCapabilityBuilderExtensions.AddCapabilityProvider<PlainFacility, FirstProvider>(null!));
	}
}
