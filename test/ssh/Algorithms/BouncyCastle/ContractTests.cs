// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;
using GoldBull.Ssh.Testing.Contracts;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>Every key exchange method of the package passes the contract scenarios of the testing library.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractTests
{
	[Theory]
	[InlineData("curve25519-sha256")]
	[InlineData("curve25519-sha256@libssh.org")]
	[InlineData("diffie-hellman-group14-sha256")]
	[InlineData("diffie-hellman-group16-sha512")]
	[InlineData("diffie-hellman-group18-sha512")]
	[InlineData("diffie-hellman-group-exchange-sha256")]
	[InlineData("diffie-hellman-group14-sha1")]
	[InlineData("diffie-hellman-group-exchange-sha1")]
	[InlineData("diffie-hellman-group1-sha1")]
	public async Task KeyExchange_PassesEveryScenario(string name)
	{
		await using ServiceProvider provider = AlgorithmHost.Create();
		ISshKeyExchangeAlgorithm method = AlgorithmHost.KeyExchange(provider, name);
		List<string> failures = [];

		foreach (SshContractScenario<ISshKeyExchangeAlgorithm> scenario in SshKeyExchangeContractScenarios.All)
		{
			Exception? failure = await Record.ExceptionAsync(() => scenario.RunAsync(method, TestContext.Current.CancellationToken));
			if (failure is not null)
			{
				failures.Add($"{scenario.Name}: {failure.Message}");
			}
		}

		Assert.Empty(failures);
	}
}
