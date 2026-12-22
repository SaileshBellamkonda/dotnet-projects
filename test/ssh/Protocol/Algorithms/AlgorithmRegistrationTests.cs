// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>What a default registration offers, and what a peer gets that offers something else (RFC 9142 sections 3 and 4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlgorithmRegistrationTests
{
	private static readonly string[] _curveMethods =
		[SshKeyExchangeNames.ECDH_SHA2_NISTP256, SshKeyExchangeNames.ECDH_SHA2_NISTP384, SshKeyExchangeNames.ECDH_SHA2_NISTP521];

	// Waits for the ECDH and hybrid methods.
	[Fact]
	[Trait("Case", "TC-KEX-018")]
	[Trait("Category", "Pending")]
	public void DefaultMethods_AreTheHybridsWhereThePlatformHasThem_AndTheCurves()
	{
		using ServiceProvider provider = DefaultServer.Host();
		string[] hybrids = MLKem.IsSupported ? [SshKeyExchangeNames.MLKEM768_NISTP256_SHA256, SshKeyExchangeNames.MLKEM1024_NISTP384_SHA384] : [];

		Assert.Equal(
			((string[])[.. hybrids, .. _curveMethods]).Order(StringComparer.Ordinal),
			TestHost.Registry(provider).KeyExchanges.Names.Order(StringComparer.Ordinal));
	}

	// Waits for the ECDH methods and the text of a disconnect, which the transport leaves empty.
	[Fact]
	[Trait("Case", "TC-KEX-002")]
	[Trait("Category", "Pending")]
	public async Task CurveByItsObjectIdentifier_IsNotMatched()
	{
		using ServiceProvider provider = DefaultServer.Host();

		Assert.DoesNotContain(TestHost.Registry(provider).KeyExchanges.Names, static name => name.Contains("1.2.840", StringComparison.Ordinal));
		await AssertNoCommonMethodAsync(TestHost.Registry(provider), "ecdh-sha2-1.2.840.10045.3.1.7");
	}

	// Waits for the ECDH methods and the text of a disconnect, which the transport leaves empty.
	[Fact]
	[Trait("Case", "TC-KEX-003")]
	[Trait("Category", "Pending")]
	public async Task RemovedCurve_IsNotOffered()
	{
		using ServiceProvider provider = DefaultServer.Host(static scope => scope.RemoveKeyExchange(TestHost.OWNER, SshKeyExchangeNames.ECDH_SHA2_NISTP256));
		TestHost.Start(provider);

		Assert.DoesNotContain(SshKeyExchangeNames.ECDH_SHA2_NISTP256, TestHost.Registry(provider).KeyExchanges.Names);
		await AssertNoCommonMethodAsync(TestHost.Registry(provider), SshKeyExchangeNames.ECDH_SHA2_NISTP256);
	}

	// Waits for the ECDH methods and the text of a disconnect, which the transport leaves empty.
	[Fact]
	[Trait("Case", "TC-KEX-017")]
	[Trait("Category", "Pending")]
	public async Task PeerWithOnlyOtherMethods_GetsAKeyExchangeFailure()
	{
		using ServiceProvider provider = DefaultServer.Host();

		await AssertNoCommonMethodAsync(
			TestHost.Registry(provider),
			"curve25519-sha256",
			"diffie-hellman-group14-sha256",
			"diffie-hellman-group-exchange-sha256",
			"sntrup761x25519-sha512");
	}

	[Theory]
	[InlineData(50)]
	[InlineData(29)]
	[Trait("Case", "TC-KEX-037")]
	public void MethodWithAMessageNumberOutsideTheRange_StopsTheHost(byte number)
	{
		using ServiceProvider provider = DefaultServer.Host(scope => scope.AddKeyExchange(
			TestHost.OWNER,
			new ToyKeyExchange("number@goldbull.test") { Messages = [new SshMessageDeclaration(number, SentByServer: false, MaximumCount: 1)] }));

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	private static Task AssertNoCommonMethodAsync(ISshRegistry registry, params string[] methods) =>
		DefaultServer.AssertRefusesAsync(registry, DefaultServer.Init() with { KeyExchange = methods }, SshAlgorithmCategory.KeyExchange);
}
