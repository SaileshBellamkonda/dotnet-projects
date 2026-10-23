// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>A facility built on the channel provider, standing for a protocol client such as NETCONF.</summary>
internal interface ISubsystemClient
{
	/// <summary>Gets the name of the subsystem the client talks to.</summary>
	string Name { get; }
}

/// <summary>
/// Tests of the capability seam: that providers register and resolve as closed generics (plain and keyed), that the first provider that applies wins, that one facility can be built on another,
/// and that a provider can reach the transport of its own package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CapabilityProviderTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Creates the provider the SSH package would register: it applies to its own transport only.</summary>
	private static OwnTransportSshProvider SshProvider() => new(new SshChannelCapabilities { SupportsSubsystem = false, MaxConcurrentChannels = 4 });

	/// <summary>
	/// Verifies that providers are resolved from the service collection as closed generics, in registration order, with no type lookup.
	/// </summary>
	[Fact]
	public void Providers_RegisteredAsClosedGenerics_ResolveInRegistrationOrder()
	{
		// Arrange
		ServiceCollection services = new();
		DecliningProvider declining = new();
		OwnTransportSshProvider ssh = SshProvider();
		services.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(declining);
		services.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(ssh);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceCapabilityProvider<ISshChannelProvider>[] resolved = [.. provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>()];

		// Assert
		Assert.Equal(2, resolved.Length);
		Assert.Same(declining, resolved[0]);
		Assert.Same(ssh, resolved[1]);
	}

	/// <summary>
	/// Verifies that keyed registrations separate alternatives, for example by transport, and are found by key.
	/// </summary>
	[Fact]
	public void Providers_RegisteredWithAKey_ResolveByKey()
	{
		// Arrange
		ServiceCollection services = new();
		OwnTransportSshProvider ssh = SshProvider();
		services.AddKeyedSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>("ssh", ssh);
		services.AddKeyedSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>("telnet", new DecliningProvider());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceCapabilityProvider<ISshChannelProvider> resolved = provider.GetRequiredKeyedService<IDeviceCapabilityProvider<ISshChannelProvider>>("ssh");

		// Assert
		Assert.Same(ssh, resolved);
		Assert.IsType<DecliningProvider>(provider.GetRequiredKeyedService<IDeviceCapabilityProvider<ISshChannelProvider>>("telnet"));
		Assert.Empty(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
	}

	/// <summary>
	/// Verifies that the first provider that returns a facility wins and a provider that does not apply is skipped, the way a lease resolves a facility.
	/// </summary>
	[Fact]
	public async Task GetCapability_SkipsProvidersThatDeclineAndReturnsTheFirstFacility()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(new DecliningProvider());
		services.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(SshProvider());
		using ServiceProvider provider = services.BuildServiceProvider();
		await using OwnTransport transport = new();
		FakeCapabilityContext context = new(provider, transport);

		// Act
		ISshChannelProvider? channels = await context.GetCapabilityAsync<ISshChannelProvider>(Ct);

		// Assert
		Assert.NotNull(channels);
		Assert.Equal(4, channels.Capabilities.MaxConcurrentChannels);
	}

	/// <summary>
	/// Verifies that a provider downcasts the transport of the lease to the type of its own package, and declines a transport it did not create.
	/// </summary>
	[Fact]
	public async Task Provider_RecognizesTheTransportOfItsOwnPackageAndDeclinesAnyOther()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(SshProvider());
		using ServiceProvider provider = services.BuildServiceProvider();
		await using OwnTransport ownTransport = new();
		await using ForeignTransport foreignTransport = new();
		FakeCapabilityContext own = new(provider, ownTransport);
		FakeCapabilityContext foreign = new(provider, foreignTransport);

		// Act
		ISshChannelProvider? fromOwn = await own.GetCapabilityAsync<ISshChannelProvider>(Ct);
		ISshChannelProvider? fromForeign = await foreign.GetCapabilityAsync<ISshChannelProvider>(Ct);

		// Assert
		Assert.NotNull(fromOwn);
		Assert.Null(fromForeign);
	}

	/// <summary>
	/// Verifies that one facility is built on another of the same lease: a provider that needs a subsystem asks the context for the channel provider and declines when the carrier cannot open one.
	/// </summary>
	[Fact]
	public async Task Provider_CanBuildOnAnotherFacilityOfTheSameLease()
	{
		// Arrange
		ServiceCollection withoutSubsystem = new();
		withoutSubsystem.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(SshProvider());
		withoutSubsystem.AddSingleton<IDeviceCapabilityProvider<ISubsystemClient>>(new SubsystemClientProvider());
		ServiceCollection withSubsystem = new();
		withSubsystem.AddSingleton<IDeviceCapabilityProvider<ISshChannelProvider>>(new OwnTransportSshProvider(new SshChannelCapabilities { SupportsSubsystem = true, MaxConcurrentChannels = 4 }));
		withSubsystem.AddSingleton<IDeviceCapabilityProvider<ISubsystemClient>>(new SubsystemClientProvider());
		using ServiceProvider without = withoutSubsystem.BuildServiceProvider();
		using ServiceProvider with = withSubsystem.BuildServiceProvider();

		await using OwnTransport transport = new();

		// Act
		ISubsystemClient? declined = await new FakeCapabilityContext(without, transport).GetCapabilityAsync<ISubsystemClient>(Ct);
		ISubsystemClient? built = await new FakeCapabilityContext(with, transport).GetCapabilityAsync<ISubsystemClient>(Ct);

		// Assert
		Assert.Null(declined);
		Assert.NotNull(built);
		Assert.Equal("netconf", built.Name);
	}

	/// <summary>
	/// Verifies that a facility nobody provides is reported as <see langword="null"/>, not as an exception.
	/// </summary>
	[Fact]
	public async Task GetCapability_WithoutAProvider_ReturnsNull()
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		await using OwnTransport transport = new();
		FakeCapabilityContext context = new(provider, transport);

		// Act
		ISubsystemClient? missing = await context.GetCapabilityAsync<ISubsystemClient>(Ct);

		// Assert
		Assert.Null(missing);
	}

	/// <summary>
	/// Verifies that every abstract member of the context is public and its constructor protected, so a lease implementation and a test fake can live in another assembly.
	/// </summary>
	[Fact]
	public void Context_CanBeDerivedFromAnotherAssembly()
	{
		// Arrange
		Type type = typeof(DeviceCapabilityContext);

		// Act
		MethodInfo[] hidden = [.. type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Where(static method => method.IsAbstract && !method.IsPublic)];

		// Assert
		Assert.Empty(hidden);
		Assert.All(type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public), static constructor => Assert.True(constructor.IsFamily));
	}

	private sealed class SubsystemClient : ISubsystemClient
	{
		public string Name => "netconf";
	}

	private sealed class SubsystemClientProvider : IDeviceCapabilityProvider<ISubsystemClient>
	{
		public async ValueTask<ISubsystemClient?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			ISshChannelProvider? channels = await context.GetCapabilityAsync<ISshChannelProvider>(cancellationToken);
			return channels is { Capabilities.SupportsSubsystem: true } ? new SubsystemClient() : null;
		}
	}

	private sealed class DecliningProvider : IDeviceCapabilityProvider<ISshChannelProvider>
	{
		public ValueTask<ISshChannelProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshChannelProvider?>(null);
	}

	private sealed class OwnTransportSshProvider(SshChannelCapabilities capabilities) : IDeviceCapabilityProvider<ISshChannelProvider>
	{
		public ValueTask<ISshChannelProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshChannelProvider?>(context.DeviceTransport is OwnTransport ? new StubChannelProvider(capabilities) : null);
	}

	private sealed class StubChannelProvider(SshChannelCapabilities capabilities) : ISshChannelProvider
	{
		public SshChannelCapabilities Capabilities { get; } = capabilities;

		public ValueTask<ISshChannel> OpenExecAsync(string command, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<ISshChannel> OpenSubsystemAsync(string subsystem, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<ISshChannel> OpenDirectTcpIpAsync(string host, int port, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private class StubTransport : IDeviceTransport
	{
		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class OwnTransport : StubTransport;

	private sealed class ForeignTransport : StubTransport;

	private sealed class FakeCapabilityContext(IServiceProvider services, IDeviceTransport transport) : DeviceCapabilityContext
	{
		public override string DeviceType => "cisco_ios";

		public override TransportDescriptor Transport { get; } = TransportDescriptor.ForSshLike();

		public override IDeviceTransport DeviceTransport { get; } = transport;

		public override async ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
			where TCapability : class
		{
			foreach (IDeviceCapabilityProvider<TCapability> provider in services.GetServices<IDeviceCapabilityProvider<TCapability>>())
			{
				TCapability? capability = await provider.TryProvideAsync(this, cancellationToken);
				if (capability is not null)
				{
					return capability;
				}
			}

			return null;
		}
	}
}
