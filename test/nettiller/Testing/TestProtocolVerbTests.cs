// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the verbs that select the replay and the fake-device protocol for a credential domain: what they register, the credential domain they register it for, what the feature log records, and what they replace.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestProtocolVerbTests : IDisposable
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private const string NO_MANUAL_CLOCK = "The replay protocol needs a ManualTimeProvider as the TimeProvider of the container.";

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

	private static INetTillerBuilder Select(INetTillerBuilder builder, string key) => key switch
	{
		"replay" => builder.UseReplayProtocol(),
		"fake" => builder.UseFakeDeviceProtocol(),
		_ => throw new ArgumentOutOfRangeException(nameof(key), "The test names a verb that the package does not have."),
	};

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies that the verb on the default builder registers the descriptor of its protocol and a factory named by its key, one of each, for the default domain.
	/// </summary>
	/// <param name="key">The key of the protocol the verb selects.</param>
	/// <param name="port">The nominal default port of the protocol.</param>
	[Theory]
	[InlineData("replay", 22)]
	[InlineData("fake", 22)]
	public void Use_OnTheDefaultBuilder_RegistersItsDescriptorAndAFactoryNamedByItsKey(string key, int port)
	{
		// Arrange
		ServiceCollection services = new();
		_ = Select(services.AddHost(), key);

		// Act
		ServiceProvider provider = Build(services);
		TransportDescriptor descriptor = Assert.Single(provider.GetServices<TransportDescriptor>());
		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());

		// Assert
		Assert.Equal((key, (int?)port, TransportLoginStyle.TransportAuthenticated), (descriptor.Key, descriptor.DefaultPort, descriptor.Login));
		Assert.Equal(key, factory.Name);
	}

	/// <summary>
	/// Verifies that the verb on a builder with a service key registers for that key only: the default domain and another keyed domain get no descriptor and no factory.
	/// </summary>
	/// <param name="key">The key of the protocol the verb selects.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void Use_OnAKeyedBuilder_RegistersForItsKeyOnly(string key)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost();
		_ = services.AddNetTiller(configure: null, serviceKey: "other");
		_ = Select(services.AddNetTiller(configure: null, serviceKey: "lab"), key);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(key, provider.GetRequiredKeyedService<TransportDescriptor>("lab").Key);
		Assert.Equal(key, provider.GetRequiredKeyedService<IDeviceTransportFactory>("lab").Name);
		Assert.Null(provider.GetService<TransportDescriptor>());
		Assert.Null(provider.GetService<IDeviceTransportFactory>());
		Assert.Null(provider.GetKeyedService<TransportDescriptor>("other"));
		Assert.Null(provider.GetKeyedService<IDeviceTransportFactory>("other"));
	}

	/// <summary>
	/// Verifies that the verb records one selection on the session-protocol seam, for the credential domain of its builder, under the owner of the package, with the key of the protocol.
	/// </summary>
	/// <param name="key">The key of the protocol the verb selects.</param>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData("replay", null)]
	[InlineData("fake", null)]
	[InlineData("replay", "lab")]
	[InlineData("fake", "lab")]
	public void Use_OnABuilder_RecordsTheSelectionForItsDomainUnderTheOwnerOfThePackage(string key, string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		_ = Select(domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain), key);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureRecord record = Assert.Single(Hosts.Records(provider, FeatureSeams.SESSION_PROTOCOL));
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, key, FeatureAction.Selected, FeatureScope.Domain, domain, PACKAGE), record);
	}

	/// <summary>
	/// Verifies that the verb replaces the protocol that the domain had, with its factory and descriptor, so the domain holds one of each, and records the replacement.
	/// </summary>
	/// <param name="key">The key of the protocol the verb selects.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void Use_AfterAnotherProtocol_ReplacesItAndRecordsTheReplacement(string key)
	{
		// Arrange
		TransportDescriptor earlier = ReplayProtocol.Descriptor with { Key = "earlier", DefaultPort = 4444 };
		ServiceCollection services = new();
		_ = Select(services.AddHost().UseCustomProtocol(Hosts.TEST_OWNER, earlier, new StubTransportFactory("earlier")), key);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(key, Assert.Single(provider.GetServices<TransportDescriptor>()).Key);
		Assert.Equal(key, Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, key, FeatureAction.Replaced, FeatureScope.Domain, null, PACKAGE), Assert.Single(Hosts.Records(provider, FeatureSeams.SESSION_PROTOCOL)));
	}

	/// <summary>
	/// Verifies that the verb selects the protocol of the last call when it is called twice on one builder, so the domain still holds one descriptor and one factory.
	/// </summary>
	[Fact]
	public void Use_OfTheOtherProtocolAfterOne_LeavesTheOtherAsTheOnlyProtocol()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost().UseReplayProtocol().UseFakeDeviceProtocol();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal("fake", Assert.Single(provider.GetServices<TransportDescriptor>()).Key);
		Assert.Equal("fake", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
	}

	/// <summary>
	/// Verifies that a call over the replay protocol in a container whose clock is not a manual clock is refused by its factory with the fixed text that says so, after the driver accepted the protocol, and that nothing else is raised.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverTheReplayProtocolOnTheSystemClock_IsRefusedByItsFactory()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Select(services.AddHost(), "replay");
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NO_MANUAL_CLOCK, refusal.Message);
	}

	/// <summary>
	/// Verifies that both verbs refuse a <see langword="null"/> builder with an argument exception that names the parameter.
	/// </summary>
	/// <param name="key">The key of the protocol the verb selects.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void Use_WithANullBuilder_Throws(string key)
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => Select(builder, key));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}
}
