// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of what <c>UseCustomProtocol</c> does with the secrets contributors of a credential domain: the contributors of the domain go with the protocol they belonged to, those of every other domain stay, and a contributor that a
/// protocol registers after the selection is kept.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseCustomProtocolSecretsContributorTests
{
	private const string OWNER = "Acme.Links";

	private const string LAB = "lab";

	private const string PROD = "prod";

	private static IEnumerable<ISecretsContributor> ContributorsOf(IServiceProvider provider, string? domain) =>
		domain is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(domain);

	private static string[] SecretsOf(IServiceProvider provider, string? domain) =>
		[.. ContributorsOf(provider, domain).SelectMany(static contributor => contributor.GetSecrets()).Select(static secret => secret ?? string.Empty).Order(StringComparer.Ordinal)];

	private static void Register(IServiceCollection services, string? domain, string secret)
	{
		if (domain is null)
		{
			_ = services.AddSingleton<ISecretsContributor>(new FixedContributor(secret));
		}
		else
		{
			_ = services.AddKeyedSingleton<ISecretsContributor>(domain, new FixedContributor(secret));
		}
	}

	private static StubFactory Stub(string name) => new(name);

	/// <summary>
	/// Verifies that a selection removes the contributors of its own credential domain, whoever registered them, and leaves the contributors of every other domain alone.
	/// </summary>
	/// <param name="domain">The credential domain of the selection: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseCustomProtocol_RemovesTheContributorsOfItsOwnDomainOnly(string? domain)
	{
		// Arrange
		string?[] domains = [null, LAB, PROD];
		ServiceCollection services = new();
		Register(services, null, "default-secret");
		Register(services, LAB, "lab-secret");
		Register(services, PROD, "prod-secret");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("acme-link"), Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(SecretsOf(provider, domain));
		foreach (string? other in domains.Where(candidate => candidate != domain))
		{
			Assert.Single(SecretsOf(provider, other));
		}
	}

	/// <summary>
	/// Verifies that the overload that creates the factory from the container removes the contributors of the domain too.
	/// </summary>
	/// <param name="domain">The credential domain of the selection: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseCustomProtocol_WithAFactoryDelegate_RemovesTheContributorsOfItsOwnDomain(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		Register(services, domain, "stale-secret");

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("acme-link"), _ => Stub("acme-link"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(ContributorsOf(provider, domain));
	}

	/// <summary>
	/// Verifies that a contributor registered after the selection is kept, and that the next selection of the domain replaces it, so a protocol registers its contributor after the verb and a domain never holds the contributors
	/// of two protocols.
	/// </summary>
	/// <param name="domain">The credential domain of the selection: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseCustomProtocol_ThenAnotherSelection_ReplacesTheContributorRegisteredAfterTheFirst(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("acme-link"), Stub("acme-link"));
		Register(services, domain, "first-secret");
		using ServiceProvider afterFirst = services.BuildServiceProvider();
		string[] heldAfterFirst = SecretsOf(afterFirst, domain);
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("acme-other"), Stub("acme-other"));
		using ServiceProvider afterSecond = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["first-secret"], heldAfterFirst);
		Assert.Empty(SecretsOf(afterSecond, domain));
	}

	private sealed class FixedContributor(string secret) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => [secret];
	}

	private sealed class StubFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
