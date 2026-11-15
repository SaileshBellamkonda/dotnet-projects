// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests that the Telnet protocol contributes no secrets of its own: its options hold no secret, so selecting it registers no <see cref="ISecretsContributor"/>, and it removes the contributors that the protocol it replaces
/// had registered for the credential domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetSecretsContributorTests
{
	private const string LAB = "lab";

	private static ISecretsContributor[] ContributorsOf(IServiceProvider provider, string? domain) =>
		[.. domain is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(domain)];

	/// <summary>
	/// Verifies that selecting Telnet registers no secrets contributor, for the default domain or a keyed one.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseTelnetProtocol_RegistersNoSecretsContributor(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol(o => o.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(ContributorsOf(provider, null));
		Assert.Empty(ContributorsOf(provider, LAB));
	}

	/// <summary>
	/// Verifies that selecting Telnet removes the contributor that a protocol registered earlier for the same domain and leaves those of the other domains.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseTelnetProtocol_RemovesTheContributorsOfTheProtocolItReplaces(string? domain)
	{
		// Arrange
		string? other = domain is null ? LAB : null;
		ServiceCollection services = new();
		Register(services, domain);
		Register(services, other);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol(o => o.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(ContributorsOf(provider, domain));
		_ = Assert.Single(ContributorsOf(provider, other));
	}

	private static void Register(IServiceCollection services, string? domain)
	{
		if (domain is null)
		{
			_ = services.AddSingleton<ISecretsContributor>(new Contributor());
		}
		else
		{
			_ = services.AddKeyedSingleton<ISecretsContributor>(domain, new Contributor());
		}
	}

	private sealed class Contributor : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => ["some-secret-value"];
	}
}
