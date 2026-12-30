// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>What the verbs of the package register.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RegistrationTests
{
	private static readonly string[] _sha2 =
	[
		"curve25519-sha256", "curve25519-sha256@libssh.org", "diffie-hellman-group16-sha512", "diffie-hellman-group18-sha512",
		"diffie-hellman-group-exchange-sha256", "diffie-hellman-group14-sha256",
	];

	private static readonly string[] _sha1 = ["diffie-hellman-group14-sha1", "diffie-hellman-group-exchange-sha1", "diffie-hellman-group1-sha1"];

	[Fact]
	public void WithoutTheCall_NothingIsRegistered()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = AlgorithmHost.Registry(provider);

		Assert.Empty(registry.KeyExchanges.Names.Intersect([.. _sha2, .. _sha1], StringComparer.Ordinal));
		Assert.DoesNotContain("ssh-ed25519", registry.PublicKeyAlgorithms.Names);
		Assert.False(registry.KeyTypes.TryGet("ssh-ed25519", out _));
	}

	[Fact]
	public void TheMainVerb_AddsNoSha1Method()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddBouncyCastleAlgorithms(AlgorithmHost.OWNER));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = AlgorithmHost.Registry(provider);

		Assert.Equal(_sha2, registry.KeyExchanges.Names.TakeLast(_sha2.Length));
		Assert.Contains("ssh-ed25519", registry.PublicKeyAlgorithms.Names);
		Assert.True(registry.KeyTypes.TryGet("ssh-ed25519", out _));
	}

	[Fact]
	public void TheSha1Methods_AreLast_WhateverIsAddedAfterThem()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope
			.AddBouncyCastleSha1KeyExchanges(AlgorithmHost.OWNER)
			.AddBouncyCastleAlgorithms(AlgorithmHost.OWNER));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(_sha1, AlgorithmHost.Registry(provider).KeyExchanges.Names.TakeLast(_sha1.Length));
	}

	[Fact]
	public void BothSidesOfOneHost_HaveNoProblem()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddBouncyCastleAlgorithms(AlgorithmHost.OWNER));
		services.AddSshClient().ConfigureAlgorithms(static scope => scope.AddBouncyCastleAlgorithms(AlgorithmHost.OWNER));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
