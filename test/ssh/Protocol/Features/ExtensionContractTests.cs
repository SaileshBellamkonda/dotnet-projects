// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Consumer implementations of the extension points, as far as the protocol library can show them: that the verbs
/// register them and the registry hands them on as they are. What needs a connection, the audit pipeline or an
/// authentication method is completed by the tests of the libraries that provide it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionContractTests
{
	private const string CIPHER = "rot@example.com";

	[Fact]
	[Trait("Case", "TC-FEAT-025")]
	public void Replace_EachBuiltInKind_PutsTheConsumerImplementationInItsPlace()
	{
		FakeCipher cipher = new("aes256-ctr");
		FakeMac mac = new("hmac-sha2-256");
		FakeKeyExchange keyExchange = new("ecdh-sha2-nistp256");
		FakePublicKeyAlgorithm publicKey = new("rsa-sha2-256");
		FakeCompression compression = new("zlib");
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.RemoveCipher(TestHost.OWNER, cipher.Name).AddCipher(TestHost.OWNER, cipher)
			.RemoveMac(TestHost.OWNER, mac.Name).AddMac(TestHost.OWNER, mac)
			.RemoveKeyExchange(TestHost.OWNER, keyExchange.Name).AddKeyExchange(TestHost.OWNER, keyExchange)
			.RemovePublicKeyAlgorithm(TestHost.OWNER, publicKey.Name).AddPublicKeyAlgorithm(TestHost.OWNER, publicKey)
			.RemoveCompression(TestHost.OWNER, compression.Name).AddCompression(TestHost.OWNER, compression));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = TestHost.Registry(provider);

		TestHost.Start(provider);

		Assert.Contains(cipher, registry.Ciphers);
		Assert.Contains(mac, registry.Macs);
		Assert.Contains(keyExchange, registry.KeyExchanges);
		Assert.Contains(publicKey, registry.PublicKeyAlgorithms);
		Assert.Contains(compression, registry.Compressions);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-026")]
	public void ConsumerCipher_MovedToTheFront_IsTheFirstOffered()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.AddCipher(TestHost.OWNER, new FakeCipher(CIPHER))
			.UpdateAlgorithmOrder(TestHost.OWNER, SshAlgorithmCategory.Cipher, static names => [CIPHER, .. names.Where(static name => name != CIPHER)]));
		using ServiceProvider provider = services.BuildServiceProvider();

		ISshCipherAlgorithm first = TestHost.Registry(provider).Ciphers[0];

		Assert.Equal((CIPHER, 32, 12, 16), (first.Name, first.KeyLength, first.IvLength, first.BlockSize));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-027")]
	public void ConsumerCipher_AddedOnOneSide_IsUnknownToTheOther()
	{
		ServiceCollection clientServices = new();
		clientServices.AddSsh("client").ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher(CIPHER)));
		ServiceCollection serverServices = new();
		serverServices.AddSsh("server");
		using ServiceProvider client = clientServices.BuildServiceProvider();
		using ServiceProvider server = serverServices.BuildServiceProvider();

		Assert.Contains(CIPHER, client.GetRequiredKeyedService<ISshRegistry>("client").Ciphers.Names);
		Assert.DoesNotContain(CIPHER, server.GetRequiredKeyedService<ISshRegistry>("server").Ciphers.Names);
	}

	// Waits for the ECDH methods: until then there is no built-in of this name.
	[Fact]
	[Trait("Case", "TC-FEAT-028")]
	[Trait("Category", "Pending")]
	public void RemovedAlgorithm_IsNotOffered()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.RemoveKeyExchange(TestHost.OWNER, "ecdh-sha2-nistp256"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.DoesNotContain("ecdh-sha2-nistp256", TestHost.Registry(provider).KeyExchanges.Names);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-029")]
	public void ConsumerAuditSink_IsRegisteredBesideTheOthersUntilItIsRemoved()
	{
		FakeAuditSink kept = new();
		FakeAuditSink removed = new();
		ServiceCollection services = new();
		services.AddSsh().ConfigureGovernance(scope => scope
			.AddAuditSink(TestHost.OWNER, "kept", kept)
			.AddAuditSink(TestHost.OWNER, "removed", removed)
			.RemoveAuditSink(TestHost.OWNER, "removed"));
		using ServiceProvider provider = services.BuildServiceProvider();

		IEnumerable<ISshAuditSink> sinks = provider.GetServices<ISshAuditSink>();

		Assert.Contains(kept, sinks);
		Assert.DoesNotContain(removed, sinks);
	}

	// The refusing and continuing policies and the loss count belong to the audit library, which completes this case.
	[Fact]
	[Trait("Case", "TC-FEAT-030")]
	public void FailingAuditSink_DoesNotStopTheHostFromStarting()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureGovernance(scope => scope.AddAuditSink(TestHost.OWNER, "failing", new FakeAuditSink(fails: true)));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.True(TestHost.Catalog(provider).Has(SshFeatureSeams.AUDIT_SINK, "failing"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-031")]
	public void StandardNames_TheLibrariesDoNotShip_CanBeSupplied()
	{
		FakePublicKeyAlgorithm publicKey = new("ssh-ed25519");
		FakeKeyExchange keyExchange = new("curve25519-sha256");
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.AddPublicKeyAlgorithm(TestHost.OWNER, publicKey)
			.AddKeyExchange(TestHost.OWNER, keyExchange));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Contains(publicKey, TestHost.Registry(provider).PublicKeyAlgorithms);
		Assert.Contains(keyExchange, TestHost.Registry(provider).KeyExchanges);
		Assert.Empty(TestHost.Catalog(provider).Findings);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-033")]
	public void ConsumerCipher_ThatReplacesTheMac_KeepsItsDeclaration()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher(CIPHER) { MacMode = SshCipherMacMode.Integrated }));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.True(TestHost.Registry(provider).Ciphers.TryGet(CIPHER, out ISshCipherAlgorithm? cipher));

		Assert.Equal(SshCipherMacMode.Integrated, cipher.MacMode);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-034")]
	public void ConsumerKeyExchange_WithItsOwnMessages_KeepsItsDeclarations()
	{
		SshMessageDeclaration declaration = new(30, SentByServer: false, MaximumCount: 1);
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddKeyExchange(TestHost.OWNER, new FakeKeyExchange("own@example.com") { Messages = [declaration] }));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.True(TestHost.Registry(provider).KeyExchanges.TryGet("own@example.com", out ISshKeyExchangeAlgorithm? keyExchange));

		Assert.Equal([declaration], keyExchange.Messages);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-035")]
	public void ConsumerMethod_AddedExplicitly_IsPlacedLast()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddKeyExchange(TestHost.OWNER, new FakeKeyExchange("sha1-method@example.com")));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("sha1-method@example.com", TestHost.Registry(provider).KeyExchanges.Names[^1]);
	}

	// The failing connection belongs to the transport; here the failure of one consumer item stays in its container.
	[Fact]
	[Trait("Case", "TC-FEAT-036")]
	public void ConsumerImplementationThatThrows_IsNotSeenByAnotherContainer()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher(CIPHER)));
		ServiceCollection otherServices = new();
		otherServices.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		using ServiceProvider other = otherServices.BuildServiceProvider();

		Assert.True(TestHost.Registry(provider).Ciphers.TryGet(CIPHER, out ISshCipherAlgorithm? cipher));

		Assert.Throws<InvalidOperationException>(() => cipher.CreateEncryptor([], []));
		Assert.DoesNotContain(CIPHER, TestHost.Registry(other).Ciphers.Names);
	}

	// There is no authentication method contract yet; the verb of a method records through the public operations.
	[Fact]
	[Trait("Case", "TC-FEAT-037")]
	public void AuthenticationMethod_UnderAPrivateName_CanBeRecorded()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		bool act = SshFeatureOperations.Add(builder, TestHost.OWNER, SshFeatureSeams.AUTHENTICATION_METHOD, "token@example.com", SshFeatureScope.Builder);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.True(act);
		Assert.True(TestHost.Catalog(provider).Has(SshFeatureSeams.AUTHENTICATION_METHOD, "token@example.com"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-038")]
	public void SubsystemAndForwardingType_UnderPrivateNames_AreRegistered()
	{
		FakeSubsystem subsystem = new("files@example.com");
		FakeForwardingConnector connector = new("pipe@example.com");
		ServiceCollection services = new();
		services.AddSsh()
			.ConfigureChannels(scope => scope.AddSubsystem(TestHost.OWNER, subsystem))
			.ConfigureForwarding(scope => scope.AddForwardingConnector(TestHost.OWNER, connector));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Contains(subsystem, provider.GetServices<ISshSubsystem>());
		Assert.Contains(connector, provider.GetServices<ISshForwardingConnector>());
	}
}
