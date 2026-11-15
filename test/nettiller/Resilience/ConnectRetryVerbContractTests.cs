// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The feature-verb contract, run against the verbs that select the connect retry policy, an exclusive seam of the credential domain: a selection replaces what the previous selection owned, and the domains select independently.
/// </summary>
/// <remarks>
/// <para>
/// The set offers two verbs on the one seam, the verb of the policy of this package and the generic verb for a policy of the host, so each can replace the other. The registration of the policy of this package is a factory, the one
/// of the host a type, and the probe of what a selection owns tells them apart.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryVerbContractTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a second selection replaces the first, with the registration the first owned, in both directions between the two verbs.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnTheRetrySeam_ReplacesWhatThePreviousSelectionOwned() => FeatureVerbContractScenarios.Find("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned").RunAsync(new RetryHarness(), Ct);

	/// <summary>
	/// Verifies that a selection in one credential domain leaves the selection of another alone.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone() => FeatureVerbContractScenarios.Find("Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone").RunAsync(new RetryHarness(), Ct);

	private sealed class RetryHarness : IFeatureVerbContractHarness
	{
		private const string PACKAGE_POLICY = "ConnectRetryPolicy";

		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.CONNECT_RETRY_POLICY,
				Scope = FeatureScope.Domain,
				Keys = [PACKAGE_POLICY, nameof(HostPolicy)],
				Use = static (builder, key) => _ = key == PACKAGE_POLICY ? builder.UseConnectRetryPolicy() : builder.UseConnectRetryPolicy<HostPolicy>(),
				Owns = static (services, key, domain) => services.Any(descriptor => Owns(descriptor, key, domain)),
			},
		];

		// The registration of this package is a factory and the one of a host a type: a selection owns the registration of the domain that is of the kind its key names.
		private static bool Owns(ServiceDescriptor descriptor, string key, string? domain)
		{
			if (descriptor.ServiceType != typeof(IConnectRetryPolicy) || descriptor.IsKeyedService == (domain is null) || !Equals(descriptor.ServiceKey, domain))
			{
				return false;
			}

			if (key == PACKAGE_POLICY)
			{
				return descriptor.IsKeyedService ? descriptor.KeyedImplementationFactory is not null : descriptor.ImplementationFactory is not null;
			}

			Type? implementation = descriptor.IsKeyedService ? descriptor.KeyedImplementationType : descriptor.ImplementationType;
			return implementation is not null && string.Equals(implementation.Name, key, StringComparison.Ordinal);
		}

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class HostPolicy : IConnectRetryPolicy
	{
		public int MaxAttempts => 1;

		public bool IsTransient(Exception exception) => false;

		public TimeSpan DelayAfter(int attempt, Exception failure) => TimeSpan.Zero;
	}
}
