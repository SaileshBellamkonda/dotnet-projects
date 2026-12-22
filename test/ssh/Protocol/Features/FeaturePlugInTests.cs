// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Plug-ins that need services of the host, and the verbs of forwarding, handlers, key stores, secrets and extensions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FeaturePlugInTests
{
	private const string PROTOCOL = "pipe@example.com";

	private const string SESSION = "session";

	[Fact]
	[Trait("Case", "TC-FEAT-041")]
	public void Add_WithAFactory_GivesItTheServicesOfTheHost()
	{
		ServiceCollection services = new();
		services.AddSingleton<FakeRandom>();
		FakeRandom? given = null;
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, "rot@example.com", provider =>
		{
			given = provider.GetRequiredService<FakeRandom>();
			return new FakeCipher("rot@example.com");
		}));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(provider.GetRequiredService<FakeRandom>(), given);
		Assert.Contains("rot@example.com", TestHost.Registry(provider).Ciphers.Names);
		Assert.True(TestHost.Catalog(provider).Has(SshFeatureSeams.CIPHER, "rot@example.com"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-042")]
	public void Add_AFactoryWhoseItemHasAnotherName_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, "rot@example.com", static _ => new FakeCipher("other@example.com")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-043")]
	public void Add_AForwardingProtocolWithItsConnectorAndListener_RegistersAllThree()
	{
		FakeForwardingProtocol protocol = new(PROTOCOL);
		FakeForwardingConnector connector = new(PROTOCOL);
		FakeForwardingListenerFactory listenerFactory = new(PROTOCOL);
		ServiceCollection services = new();
		services.AddSsh().ConfigureForwarding(scope => scope
			.AddForwardingProtocol(TestHost.OWNER, protocol)
			.AddForwardingConnector(TestHost.OWNER, connector)
			.AddForwardingListenerFactory(TestHost.OWNER, listenerFactory));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Contains(protocol, provider.GetServices<ISshForwardingProtocol>());
		Assert.Contains(connector, provider.GetServices<ISshForwardingConnector>());
		Assert.Contains(listenerFactory, provider.GetServices<ISshForwardingListenerFactory>());
		Assert.Equal(
			[SshFeatureSeams.FORWARDING_PROTOCOL, SshFeatureSeams.FORWARDING_CONNECTOR, SshFeatureSeams.FORWARDING_LISTENER],
			TestHost.Catalog(provider).History.Where(record => record.Key == PROTOCOL && record.Owner == TestHost.OWNER).Select(record => record.Seam));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-044")]
	public void Remove_AForwardingProtocol_TakesItsConnectorAndListenerFactoryToo()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureForwarding(scope => scope
			.AddForwardingProtocol(TestHost.OWNER, new FakeForwardingProtocol(PROTOCOL))
			.AddForwardingConnector(TestHost.OWNER, new FakeForwardingConnector(PROTOCOL))
			.AddForwardingListenerFactory(TestHost.OWNER, new FakeForwardingListenerFactory(PROTOCOL))
			.RemoveForwardingProtocol(TestHost.OWNER, PROTOCOL));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.DoesNotContain(provider.GetServices<ISshForwardingProtocol>(), protocol => protocol.Name == PROTOCOL);
		Assert.DoesNotContain(provider.GetServices<ISshForwardingConnector>(), connector => connector.ProtocolName == PROTOCOL);
		Assert.DoesNotContain(provider.GetServices<ISshForwardingListenerFactory>(), factory => factory.ProtocolName == PROTOCOL);
		Assert.DoesNotContain(TestHost.Catalog(provider).Effective, record => record.Key == PROTOCOL);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-045")]
	public void Remove_OneOfTwoForwardingPolicies_LeavesTheOther()
	{
		FakeForwardingPolicy kept = new();
		FakeForwardingPolicy removed = new();
		ServiceCollection services = new();
		services.AddSsh().ConfigureForwarding(scope => scope
			.AddForwardingPolicy(TestHost.OWNER, "kept", kept)
			.AddForwardingPolicy(TestHost.OWNER, "removed", removed)
			.RemoveForwardingPolicy(TestHost.OWNER, "removed"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Contains(kept, provider.GetServices<ISshForwardingPolicy>());
		Assert.DoesNotContain(removed, provider.GetServices<ISshForwardingPolicy>());
		Assert.False(TestHost.Catalog(provider).Has(SshFeatureSeams.FORWARDING_POLICY, "removed"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public void Add_Handlers_AreKeyedServicesOfTheNamedBuilderUnderWhatTheyServe()
	{
		FakeChannelHandler channel = new("pipe@example.com");
		FakeGlobalRequestHandler global = new("ping@example.com");
		FakeChannelRequestHandler request = new(SESSION, "mark@example.com");
		ServiceCollection services = new();
		services.AddSsh("one").ConfigureChannels(scope => scope
			.AddChannelHandler(TestHost.OWNER, channel)
			.AddGlobalRequestHandler(TestHost.OWNER, global)
			.AddChannelRequestHandler(TestHost.OWNER, request));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshFeatureCatalog catalog = TestHost.Catalog(provider);

		Assert.Same(channel, Assert.Single(provider.GetKeyedServices<ISshChannelHandler>("one"), handler => handler.ChannelType == channel.ChannelType));
		Assert.Same(global, Assert.Single(provider.GetKeyedServices<ISshGlobalRequestHandler>("one"), handler => handler.RequestName == global.RequestName));
		Assert.Contains(request, provider.GetKeyedServices<ISshChannelRequestHandler>("one"));
		Assert.True(catalog.Has(SshFeatureSeams.CHANNEL_HANDLER, "pipe@example.com", "one"));
		Assert.True(catalog.Has(SshFeatureSeams.CHANNEL_REQUEST_HANDLER, "session/mark@example.com", "one"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public void Add_AHandlerOfAChannelTypeAnotherPackageServes_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureChannels(scope => scope
			.AddChannelHandler(TestHost.OWNER, new FakeChannelHandler("pipe@example.com"))
			.AddChannelHandler(TestHost.OTHER_OWNER, new FakeChannelHandler("pipe@example.com")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public void Remove_Handlers_TakesThemOut()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureChannels(scope => scope
			.AddChannelHandler(TestHost.OWNER, new FakeChannelHandler("pipe@example.com"))
			.AddGlobalRequestHandler(TestHost.OWNER, new FakeGlobalRequestHandler("ping@example.com"))
			.AddChannelRequestHandler(TestHost.OWNER, new FakeChannelRequestHandler(SESSION, "mark@example.com"))
			.RemoveChannelHandler(TestHost.OWNER, "pipe@example.com")
			.RemoveGlobalRequestHandler(TestHost.OWNER, "ping@example.com")
			.RemoveChannelRequestHandler(TestHost.OWNER, SESSION, "mark@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.DoesNotContain(provider.GetServices<ISshChannelHandler>(), handler => handler.ChannelType == "pipe@example.com");
		Assert.DoesNotContain(provider.GetServices<ISshGlobalRequestHandler>(), handler => handler.RequestName == "ping@example.com");
		Assert.DoesNotContain(provider.GetServices<ISshChannelRequestHandler>(), handler => handler.RequestName == "mark@example.com");
	}

	[Fact]
	[Trait("Case", "TC-FEAT-047")]
	public void Factory_OfAKeyExchange_ResolvesTheRandomSourceOfTheHost()
	{
		FakeRandom hostRandom = new();
		ISshRandom? given = null;
		ServiceCollection services = new();
		services.AddSingleton<ISshRandom>(hostRandom);
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddKeyExchange(TestHost.OWNER, "own@example.com", provider =>
		{
			given = provider.GetRequiredService<ISshRandom>();
			return new FakeKeyExchange("own@example.com");
		}));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(hostRandom, given);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-047")]
	public void AddSsh_WithoutARandomSourceOfTheHost_RegistersOne()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetService<ISshRandom>());
	}

	[Fact]
	[Trait("Case", "TC-FEAT-048")]
	public void Use_TheKeyStores_PutsTheLaterKnownHostStoreInForceAndRecordsIt()
	{
		FakeKnownHostStore later = new();
		FakeAuthorizedKeyStore authorized = new();
		ServiceCollection services = new();
		services.AddSsh().ConfigureAuthentication(scope => scope
			.UseKnownHostStore(TestHost.OWNER, new FakeKnownHostStore())
			.UseKnownHostStore(TestHost.OWNER, later)
			.UseAuthorizedKeyStore(TestHost.OWNER, "keys", _ => authorized));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(later, Assert.Single(provider.GetServices<ISshKnownHostStore>()));
		Assert.Same(authorized, Assert.Single(provider.GetServices<ISshAuthorizedKeyStore>()));
		SshFeatureFinding finding = Assert.Single(TestHost.Catalog(provider).Findings, entry => entry.Seam == SshFeatureSeams.KNOWN_HOST_STORE);
		Assert.Equal(SshFeatureSeverity.Information, finding.Severity);
		Assert.True(TestHost.Catalog(provider).Has(SshFeatureSeams.AUTHORIZED_KEY_STORE, "keys"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-049")]
	public void Remove_OneOfTwoExtensions_LeavesTheOther()
	{
		FakeExtension kept = new("kept@example.com");
		ServiceCollection services = new();
		services.AddSsh().ConfigureTransport(scope => scope
			.AddExtension(TestHost.OWNER, kept)
			.AddExtension(TestHost.OWNER, new FakeExtension("removed@example.com"))
			.RemoveExtension(TestHost.OWNER, "removed@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Contains(kept, provider.GetServices<ISshExtension>());
		Assert.DoesNotContain(provider.GetServices<ISshExtension>(), extension => extension.Name == "removed@example.com");
	}

	[Fact]
	[Trait("Case", "TC-FEAT-049")]
	public void Add_AnExtensionNameAnotherPackageHolds_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureTransport(scope => scope
			.AddExtension(TestHost.OWNER, new FakeExtension("one@example.com"))
			.AddExtension(TestHost.OTHER_OWNER, new FakeExtension("one@example.com")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-050")]
	public void Use_ASecretProvider_RegistersItAndNoneIsThereWithoutTheVerb()
	{
		FakeSecretProvider secrets = new();
		ServiceCollection services = new();
		services.AddSsh("with").ConfigureAuthentication(scope => scope.UseSecretProvider(TestHost.OWNER, secrets));
		services.AddSsh("without");
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(secrets, provider.GetKeyedService<ISshSecretProvider>("with"));
		Assert.Null(provider.GetKeyedService<ISshSecretProvider>("without"));
		Assert.True(TestHost.Catalog(provider).Has(SshFeatureSeams.SECRET_PROVIDER, TestHost.Catalog(provider).History.Single(record => record.Seam == SshFeatureSeams.SECRET_PROVIDER).Key, "with"));
	}
}
