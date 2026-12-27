// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests that NETCONF over TLS contributes no secrets of its own: its options hold no secret, and its only secrets, the client certificate and key of the credentials of a call, are masked by Core. So the verb registers no
/// <see cref="ISecretsContributor"/>.
/// </summary>
public sealed class NetConfSecretsContributorTests
{
	private const string LAB = "lab";

	/// <summary>
	/// Verifies that the verb registers no secrets contributor, for the default domain or a keyed one.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseNetConfProtocol_RegistersNoSecretsContributor(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseNetConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetServices<ISecretsContributor>());
		Assert.Empty(provider.GetKeyedServices<ISecretsContributor>(LAB));
	}
}
