// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class FeatureVerbContractScenarios
{
	/// <summary>Lists the scenarios of the verbs that open the scope builder of a seam.</summary>
	/// <value>The scenarios: the opener called with a callback that does nothing.</value>
	/// <remarks>
	/// <para>
	/// These scenarios are kept apart from <see cref="All"/>, <see cref="ContainerSeams"/> and <see cref="PackageSeams"/> for the same reason as those lists are kept apart from each other: the guards of the first two pin them to the
	/// tests that run them, and they speak of the verbs of a scope and not of an item. A test class runs them by name with <see cref="Find"/>, on a harness whose sets list <see cref="FeatureVerbSet.Configure"/>, and a scenario that
	/// fits no set is reported as not applicable.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> ScopeOpeners { get; } =
	[
		new("Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged", "The verb that opens the scope builder of a seam, called with a callback that does nothing, changes nothing: the items in force, the history and the findings of the feature log are as they were after the verb that ran before it, and no registration is added to the service collection.", Sync(EmptyConfigureLeavesTheLog)),
	];

	private static void EmptyConfigureLeavesTheLog(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Configure is not null && (candidate.Use is not null || candidate.Add is not null)))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			// One verb runs first, so that the comparison is of a log that holds something and not of an empty log with an empty log.
			Action<INetTillerBuilder, string> first = set.Use ?? set.Add!;
			first(builder, key);
			FeatureCatalog before = Read(harness, services, set);
			ContractCheck.True(before.History.Any(record => Same(record.Seam, set.Seam) && Same(record.Key, key)), $"The verb that ran before the opener recorded nothing about '{key}' on the seam '{set.Seam}', so the opener could not be shown to leave something alone.");
			int registrations = services.Count;
			FeatureRecord[] effective = [.. before.Effective];
			FeatureRecord[] history = [.. before.History];
			FeatureFinding[] findings = [.. before.Findings];

			set.Configure!(builder);

			FeatureCatalog after = Read(harness, services, set);
			ContractCheck.True(effective.SequenceEqual(after.Effective), $"The opener of the seam '{set.Seam}', called with a callback that does nothing, changed the items in force: there were {effective.Length} and there are {after.Effective.Count}.");
			ContractCheck.True(history.SequenceEqual(after.History), $"The opener of the seam '{set.Seam}', called with a callback that does nothing, changed the history of the feature log: it held {history.Length} record(s) and holds {after.History.Count}.");
			ContractCheck.True(findings.SequenceEqual(after.Findings), $"The opener of the seam '{set.Seam}', called with a callback that does nothing, changed the findings of the feature log: there were {findings.Length} and there are {after.Findings.Count}.");
			ContractCheck.True(services.Count == registrations, $"The opener of the seam '{set.Seam}', called with a callback that does nothing, changed the service registrations: there were {registrations} and there are {services.Count}.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness lists the call that opens its scope builder.");
	}
}
