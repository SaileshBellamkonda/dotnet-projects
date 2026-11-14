// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The feature-verb contract, run against the session protocol verbs of the SSH and the Telnet package together: the seam is exclusive for each credential domain, <c>UseSshProtocol</c> and
/// <c>UseTelnetProtocol</c> select, and <c>UpdateSshProtocol</c> changes the options of SSH.
/// </summary>
/// <remarks>
/// <para>
/// The three scenarios that fit the seam are run: a selection replaces the previous one, the domains select independently, and an update of a protocol that is not in force is a problem. The scenarios about
/// <c>Add</c>, <c>Remove</c> and the verbs of the whole container do not fit the seam and are not run.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshProtocolContractTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task RunAsync(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new SessionProtocolHarness(), Ct);

	/// <summary>
	/// Verifies that selecting Telnet after SSH replaces it.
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
	/// Verifies that an update of SSH while it is not in force is a problem.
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
				Keys = ["ssh", "telnet"],
				Use = static (builder, key) => _ = string.Equals(key, "ssh", StringComparison.Ordinal) ? builder.UseSshProtocol() : builder.UseTelnetProtocol(),
				Update = static (builder, _) => builder.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 3),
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
