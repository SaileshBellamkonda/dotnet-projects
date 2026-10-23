// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The scenario of what goes with the verbs of a seam (<see cref="FeatureVerbContractScenarios.PackageSeams"/>), run on the built-ins: the core reserves its log-event blocks itself, so the log-block scenario is not applicable to the built-ins;
/// the test says so instead of leaving it unsaid.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInPackageSeamTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the names of the scenarios that do not fit the built-ins.</summary>
	/// <value>The name of the scenario about a log block.</value>
	public static TheoryData<string> NotApplicableScenarios => [.. FeatureVerbContractScenarios.PackageSeams.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that the scenario about a log block is not applicable to the built-ins.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(NotApplicableScenarios))]
	public async Task PackageSeamScenario_AboutALogBlock_IsNotApplicableToTheBuiltIns(string scenario)
	{
		// Act
		Exception? failure = await Record.ExceptionAsync(() => FeatureVerbContractScenarios.Find(scenario).RunAsync(new BuiltInHarness(), Ct));

		// Assert
		_ = Assert.IsType<ContractNotApplicableException>(failure);
	}

	private sealed class BuiltInHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.LEASE_COORDINATOR,
				Scope = FeatureScope.Container,
				Owner = typeof(NetTillerBuilderExtensions).Assembly.GetName().Name!,
				Keys = [nameof(InProcessDeviceLeaseCoordinator), "other-coordinator"],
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
