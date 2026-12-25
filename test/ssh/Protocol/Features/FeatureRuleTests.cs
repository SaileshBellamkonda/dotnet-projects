// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Rules of the registration that the verb, selection and plug-in classes do not reach: what a repeated set-up and a late
/// verb leave alone, the order of a list, and what is refused when it was registered without a verb.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRuleTests
{
	private const string FIRST = "first@example.com";

	private const string SECOND = "second@example.com";

	// A package removes what one item of its own registered; a service that other items share stays.
	[Fact]
	[Trait("Case", "TC-FEAT-009")]
	public void Registrations_OfOneItem_AreRemovedWithoutTheSharedOnes()
	{
		ServiceCollection services = new();
		services.AddSingleton<Random>();
		OneItem item = new();
		item.Record(services, static set => set.AddSingleton<StringBuilder>());
		services.AddSingleton(item);

		Assert.Same(item, SshFeatureRegistrations.Find<OneItem>(services));
		Assert.True(SshFeatureRegistrations.Remove<OneItem>(services));

		Assert.Equal(typeof(Random), Assert.Single(services).ServiceType);
		Assert.False(SshFeatureRegistrations.Remove<OneItem>(services));
		Assert.Null(SshFeatureRegistrations.Find<OneItem>(services));
	}

	// A second call for the same name must not register the built-ins again, which would report them as duplicates.
	[Fact]
	[Trait("Case", "TC-FEAT-002")]
	public void AddSsh_ASecondTimeForTheSameName_AddsNothing()
	{
		ServiceCollection services = new();
		services.AddSsh();
		int registrations = services.Count;

		services.AddSsh();

		Assert.Equal(registrations, services.Count);
		using ServiceProvider provider = services.BuildServiceProvider();
		TestHost.Start(provider);
		Assert.Empty(TestHost.Catalog(provider).Findings);
	}

	// The log is read by the running host, so a late verb must leave it as it was.
	[Fact]
	[Trait("Case", "TC-FEAT-016")]
	public void Operation_AfterTheContainerIsBuilt_WritesNothingToTheLog()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		services.MakeReadOnly();
		using ServiceProvider provider = services.BuildServiceProvider();
		int records = TestHost.Catalog(provider).History.Count;

		Assert.Throws<InvalidOperationException>(() => SshFeatureOperations.Add(builder, TestHost.OWNER, SshFeatureSeams.CIPHER, FIRST, SshFeatureScope.Builder));
		Assert.Throws<InvalidOperationException>(() => builder.RequireFeature(SshFeatureSeams.CIPHER, FIRST));

		Assert.Equal(records, TestHost.Catalog(provider).History.Count);
	}

	// An order that names only some items puts them first; the others keep their order behind them.
	[Fact]
	[Trait("Case", "TC-FEAT-010")]
	public void Order_ThatLeavesNamesOut_KeepsThemBehindTheOnesItReturns()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope
			.AddMac(TestHost.OWNER, new FakeMac(FIRST))
			.AddMac(TestHost.OWNER, new FakeMac(SECOND))
			.UpdateAlgorithmOrder(TestHost.OWNER, SshAlgorithmCategory.Mac, static _ => [SECOND, "gone@example.com", SECOND]));
		using ServiceProvider provider = services.BuildServiceProvider();

		IReadOnlyList<string> names = TestHost.Registry(provider).Macs.Names;

		Assert.Equal([SECOND, SshMacNames.HMAC_SHA2_512, SshMacNames.HMAC_SHA2_256, FIRST], names);
	}

	// A SHA-1 method stays at the end even when another method is added after it.
	[Fact]
	[Trait("Case", "TC-NEG-022")]
	public void Sha1Method_AddedBeforeAnother_StillGoesLast()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope
			.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(FIRST) { Hash = ToyHash.Sha1 })
			.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(SECOND)));
		using ServiceProvider provider = services.BuildServiceProvider();

		IReadOnlyList<string> names = TestHost.Registry(provider).KeyExchanges.Names;

		Assert.Equal([SECOND, FIRST], names.TakeLast(2));
	}

	// The built-ins in force, strongest first. Key exchange methods are not compared here.
	[Fact]
	[Trait("Case", "TC-NEG-021")]
	public void BuiltIns_AreRegisteredStrongestFirst()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = TestHost.Registry(provider);

		TestHost.Start(provider);

		Assert.Equal(
			[
				SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP521, SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP384, SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP256,
				SshPublicKeyAlgorithmNames.RSA_SHA2_512, SshPublicKeyAlgorithmNames.RSA_SHA2_256,
			],
			registry.PublicKeyAlgorithms.Names);
		Assert.Equal(
			[
				SshCipherNames.AEAD_AES_256_GCM, "aes256-gcm@openssh.com", SshCipherNames.AEAD_AES_128_GCM, "aes128-gcm@openssh.com",
				SshCipherNames.AES256_CTR, SshCipherNames.AES192_CTR, SshCipherNames.AES128_CTR,
			],
			registry.Ciphers.Names);
		Assert.Equal([SshMacNames.HMAC_SHA2_512, SshMacNames.HMAC_SHA2_256], registry.Macs.Names);
		Assert.Equal([SshCompressionNames.NONE], registry.Compressions.Names);
		Assert.Equal(4, registry.KeyTypes.Count);
	}

	// A registration made without a verb passes no check of a verb, so the start-up check looks at the names itself.
	[Theory]
	[InlineData("a b")]
	[InlineData(SshMacNames.HMAC_SHA2_256)]
	[Trait("Case", "TC-FEAT-004")]
	public void MacRegisteredWithoutAVerb_WithARefusedName_StopsTheHost(string name)
	{
		ServiceCollection services = new();
		services.AddSsh();
		services.AddSingleton<ISshMacAlgorithm>(new FakeMac(name));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Contains(failure.Failures, text => text.Contains(SshFeatureSeams.MAC, StringComparison.Ordinal) && text.Contains(name, StringComparison.Ordinal));
	}

	// Nothing would ever use a connector of a protocol that is not registered.
	[Fact]
	[Trait("Case", "TC-FEAT-043")]
	public void Connector_WithoutItsProtocol_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureForwarding(static scope => scope.AddForwardingConnector(TestHost.OWNER, new FakeForwardingConnector("pipe@example.com")));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Contains("pipe@example.com", Assert.Single(failure.Failures), StringComparison.Ordinal);
	}

	// A public key algorithm verifies with keys of one type; without that type nothing can read such a key.
	[Fact]
	[Trait("Case", "TC-FEAT-018")]
	public void PublicKeyAlgorithm_WithoutItsKeyType_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddPublicKeyAlgorithm(TestHost.OWNER, new FakePublicKeyAlgorithm(FIRST) { KeyType = SECOND }));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		string text = Assert.Single(failure.Failures);
		Assert.Contains(FIRST, text, StringComparison.Ordinal);
		Assert.Contains(SECOND, text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-018")]
	public void KeyType_RemovedWhileItsAlgorithmsStay_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.RemoveKeyType(TestHost.OWNER, "ssh-rsa"));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Equal(2, failure.Failures.Count());
		Assert.All(failure.Failures, static text => Assert.Contains("rsa-sha2-", text, StringComparison.Ordinal));
	}

	// Such a cipher protects nothing by itself, so without a MAC it cannot be used.
	[Fact]
	[Trait("Case", "TC-NEG-031")]
	public void SeparateCipher_WithoutAnyMac_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope
			.AddCipher(TestHost.OWNER, new FakeCipher(FIRST))
			.RemoveMac(TestHost.OWNER, SshMacNames.HMAC_SHA2_512)
			.RemoveMac(TestHost.OWNER, SshMacNames.HMAC_SHA2_256));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Contains(failure.Failures, text => text.Contains(SshFeatureSeams.CIPHER, StringComparison.Ordinal) && text.Contains(FIRST, StringComparison.Ordinal));
	}

	private sealed class OneItem : SshFeatureRegistrations;
}
