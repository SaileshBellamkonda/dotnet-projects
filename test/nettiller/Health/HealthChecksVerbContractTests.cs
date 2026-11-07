// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The feature-verb contract, run against the pair of verbs that add and remove the NetTiller health checks.
/// </summary>
/// <remarks>
/// <para>
/// The checks belong to the credential domain of the builder that opened the scope, so the scenarios of <c>Add</c> and <c>Remove</c> apply: the same call twice changes nothing the second time, and the removal of
/// checks that are not there is information and not a problem. The verb adds one item, the checks of NetTiller, so the scenarios that ask for a second item do not apply and are not run.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HealthChecksVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that adding the checks twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheChecksTwice_ChangesNothingTheSecondTime() => FeatureVerbContractScenarios.Find(ADD_TWICE).RunAsync(new HealthHarness(), Ct);

	/// <summary>
	/// Verifies that removing checks that are not there records information and not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_TheChecksThatAreNotThere_RecordsInformationNotAProblem() => FeatureVerbContractScenarios.Find(REMOVE_ABSENT).RunAsync(new HealthHarness(), Ct);

	private sealed class HealthHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				// The verb adds one item, the checks of NetTiller, so the second key is only there because the scenarios ask every set for two items; no scenario run here uses it.
				Seam = FeatureSeams.HEALTH_CHECK,
				Scope = FeatureScope.Domain,
				Keys = [NetTillerHealthChecksBuilderExtensions.CHECKS_KEY, "nettiller-unused"],
				Add = static (builder, key) => _ = builder.ConfigureObservability(static observability => observability.AddHealthChecks()),
				Remove = static (builder, key) => _ = builder.ConfigureObservability(static observability => observability.RemoveHealthChecks()),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
