// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The feature-verb contract, run against the verbs that NetTiller.Core offers on the session-protocol seam: <c>UseCustomProtocol</c> selects the protocol of a credential domain and <c>UpdateCustomProtocol</c> changes it.
/// </summary>
/// <remarks>
/// <para>
/// The seam is exclusive for each credential domain, so the three scenarios that fit it are run: a selection replaces what the previous selection owned, the domains select independently, and an update of a protocol that
/// is not in force is a problem. The scenarios about <c>Add</c>, <c>Remove</c> and the verbs of the whole container do not fit the seam and are not run.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionProtocolContractTests
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task RunAsync(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new SessionProtocolHarness(), Ct);

	/// <summary>
	/// Verifies that a second selection replaces the first, with the factory it owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned() => RunAsync("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned");

	/// <summary>
	/// Verifies that a selection in one credential domain leaves the selection of another alone.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone() => RunAsync("Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone");

	/// <summary>
	/// Verifies that an update of a protocol that is not in force is a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Update_OfAnAbsentItem_RecordsAProblem() => RunAsync("Update_OfAnAbsentItem_RecordsAProblem");

	private sealed class SessionProtocolHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.SESSION_PROTOCOL,
				Scope = FeatureScope.Domain,
				Keys = ["acme-link", "acme-other"],
				Use = static (builder, key) => builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(key), new LinkFactory(key)),
				Update = static (builder, key) => builder.UpdateCustomProtocol(OWNER, key, static () => { }),
				Owns = static (services, key, domain) => services.Any(descriptor => IsFactoryOf(descriptor, key, domain)),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static bool IsFactoryOf(ServiceDescriptor descriptor, string key, string? domain)
		{
			if (descriptor.ServiceType != typeof(IDeviceTransportFactory) || descriptor.IsKeyedService == (domain is null))
			{
				return false;
			}

			if (domain is not null && !Equals(descriptor.ServiceKey, domain))
			{
				return false;
			}

			object? instance = descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance;
			return instance is IDeviceTransportFactory factory && string.Equals(factory.Name, key, StringComparison.OrdinalIgnoreCase);
		}
	}

	private sealed class LinkFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
