// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class FeatureVerbContractScenarios
{
	/// <summary>Lists the scenarios of the verbs that supply the packs and the single templates of a template engine: adding a pack, removing a pack, updating a template and removing a template.</summary>
	/// <value>The scenarios, in the order of the four operations of the templates scope: an added pack that is added again, a pack that is removed and is not there, a template that is updated and is not there, a template that is removed and is not there.</value>
	/// <remarks>
	/// <para>
	/// These scenarios are kept apart from <see cref="All"/> for the same reason as <see cref="ContainerSeams"/>: the verbs of the templates scope write no item that is in force on a seam of their own, so the clauses of <see cref="All"/>
	/// that read the items in force do not fit them, and the adapter that runs that list under a test framework runs exactly those six. A test class runs these by name with <see cref="Find"/>, on a harness whose sets are written the way the scenarios read them,
	/// and a scenario that fits no set is reported as not applicable.
	/// </para>
	/// <para>
	/// A set is of the template engine when its seam is <see cref="FeatureSeams.TEMPLATE_ENGINE"/>, and each verb of it is one call of the verb that selects the engine, whose templates callback makes the one operation: a set of <b>packs</b>
	/// lists <see cref="FeatureVerbSet.Add"/> (add a pack with the id of the key) and <see cref="FeatureVerbSet.Remove"/> (remove the pack with the id of the key), and a set of <b>templates</b> lists
	/// <see cref="FeatureVerbSet.Update"/> and <see cref="FeatureVerbSet.Remove"/> (update and remove the template that the key names, the platform, a dot and the template). The key is the key of the finding that the engine writes about the
	/// pack or the template. A set that supplies <see cref="FeatureVerbSet.Owns"/> tells whether a pack is held (the engine serves the platforms of the pack), which is how an <c>Add</c> that does nothing is told from one that adds the pack.
	/// The scenarios read the findings of the feature catalog, filtered by the seam and the key, and the service collection, as the scenarios of <see cref="All"/> do; they cannot see the packs that the engine holds, which belong to the engine.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> TemplateVerbs { get; } =
	[
		new("AddPack_TheSamePackTwice_ChangesNothingTheSecondTime", "Adding a pack that was added before, with the same verb, changes nothing: the pack is held, adding it again is not a problem, writes no finding about the pack, adds no registration and no record to the history; when the set supplies a probe of what a pack owns, the pack is held after the first call and after the second.", Sync(AddPackIsIdempotent)),
		new("RemovePack_OfAnAbsentPack_RecordsInformationNotAProblem", "Removing a pack that was never added leaves no pack held and is reported as information about the pack, not as a problem, because the host ends up as it wanted.", Sync(RemovePackOfAbsentIsInformation)),
		new("UpdateTemplate_OfAnAbsentTemplate_RecordsAProblem", "Updating a template that no pack holds changes nothing and is reported as a problem about the template, because a verb the host called must not do nothing without saying so.", Sync(UpdateTemplateOfAbsentIsAProblem)),
		new("RemoveTemplate_OfAnAbsentTemplate_RecordsInformationNotAProblem", "Removing a template that no pack holds changes nothing and is reported as information about the template, not as a problem, because the host ends up as it wanted.", Sync(RemoveTemplateOfAbsentIsInformation)),
	];

	private static bool IsOfTheTemplateEngine(FeatureVerbSet set) => Same(set.Seam, FeatureSeams.TEMPLATE_ENGINE);

	private static void AddPackIsIdempotent(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => IsOfTheTemplateEngine(candidate) && candidate.Add is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Add!(builder, key);
			FeatureCatalog afterFirst = Read(harness, services, set);
			List<FeatureFinding> findingsAfterFirst = FindingsAbout(afterFirst, set, key, builder.Name);
			ContractCheck.False(findingsAfterFirst.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Add('{key}') recorded a problem about the pack on the seam '{set.Seam}'; adding a pack is not a clash.");
			if (set.Owns is { } owns)
			{
				ContractCheck.True(owns(services, key, builder.Name), $"After Add('{key}') the service collection holds nothing that the pack '{key}' owns on the seam '{set.Seam}': the verb did not add the pack.");
			}

			int registrations = services.Count;
			int records = HistoryOf(afterFirst, set, key).Count;

			set.Add!(builder, key);
			FeatureCatalog afterSecond = Read(harness, services, set);
			List<FeatureFinding> findingsAfterSecond = FindingsAbout(afterSecond, set, key, builder.Name);
			ContractCheck.False(findingsAfterSecond.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Add('{key}') a second time recorded a problem about the pack on the seam '{set.Seam}'; adding the same pack again is not a clash.");
			ContractCheck.True(findingsAfterFirst.SequenceEqual(findingsAfterSecond), $"Add('{key}') a second time wrote {findingsAfterSecond.Count - findingsAfterFirst.Count} finding(s) about the pack on the seam '{set.Seam}'. Adding the same pack again must change nothing.");
			ContractCheck.True(services.Count == registrations, $"Add('{key}') a second time changed the service registrations on the seam '{set.Seam}': there were {registrations} and there are {services.Count}. Adding the same pack again must change nothing.");
			int recordsAdded = HistoryOf(afterSecond, set, key).Count - records;
			ContractCheck.True(recordsAdded == 0, $"Add('{key}') a second time added {recordsAdded} record(s) about the pack to the history of the seam '{set.Seam}'. Adding the same pack again must change nothing.");
			if (set.Owns is { } ownsAgain)
			{
				ContractCheck.True(ownsAgain(services, key, builder.Name), $"After Add('{key}') a second time the service collection holds nothing that the pack '{key}' owns on the seam '{set.Seam}'.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add verb on the seam of the template engine.");
	}

	private static void RemovePackOfAbsentIsInformation(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => IsOfTheTemplateEngine(candidate) && candidate.Add is not null && candidate.Remove is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Remove!(builder, key);

			FeatureCatalog catalog = Read(harness, services, set);
			List<FeatureFinding> findings = FindingsAbout(catalog, set, key, builder.Name);
			ContractCheck.False(findings.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Remove('{key}') of a pack that was never added recorded a problem on the seam '{set.Seam}'; removing an absent pack is information, because the host ends up as it wanted.");
			ContractCheck.True(findings.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Remove('{key}') of a pack that was never added recorded no information finding about it on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that there was nothing to remove.");
			ContractCheck.True(InForce(catalog, set, key).Count == 0, $"Remove('{key}') of a pack that was never added left [{Items(InForce(catalog, set, key))}] in force on the seam '{set.Seam}'.");
			if (set.Owns is { } owns)
			{
				ContractCheck.False(owns(services, key, builder.Name), $"After Remove('{key}') of a pack that was never added the service collection holds what the pack '{key}' owns on the seam '{set.Seam}'.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add and a Remove verb on the seam of the template engine.");
	}

	private static void UpdateTemplateOfAbsentIsAProblem(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => IsOfTheTemplateEngine(candidate) && candidate.Update is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Update!(builder, key);

			FeatureCatalog catalog = Read(harness, services, set);
			ContractCheck.True(
				FindingsAbout(catalog, set, key, builder.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
				$"Update('{key}') of a template that no pack holds recorded no problem about it on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that there was nothing to update.");
			ContractCheck.True(InForce(catalog, set, key).Count == 0, $"Update('{key}') of a template that no pack holds put [{Items(InForce(catalog, set, key))}] in force on the seam '{set.Seam}'; an update changes a template, it does not add one.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Update verb on the seam of the template engine.");
	}

	private static void RemoveTemplateOfAbsentIsInformation(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => IsOfTheTemplateEngine(candidate) && candidate.Update is not null && candidate.Remove is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Remove!(builder, key);

			FeatureCatalog catalog = Read(harness, services, set);
			List<FeatureFinding> findings = FindingsAbout(catalog, set, key, builder.Name);
			ContractCheck.False(findings.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Remove('{key}') of a template that no pack holds recorded a problem on the seam '{set.Seam}'; removing an absent template is information, because the host ends up as it wanted.");
			ContractCheck.True(findings.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Remove('{key}') of a template that no pack holds recorded no information finding about it on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that there was nothing to remove.");
			ContractCheck.True(InForce(catalog, set, key).Count == 0, $"Remove('{key}') of a template that no pack holds left [{Items(InForce(catalog, set, key))}] in force on the seam '{set.Seam}'.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Update and a Remove verb on the seam of the template engine.");
	}
}
