// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Logging;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios that the verbs of every package must pass, free of any test framework: the four verbs <c>Use</c>, <c>Add</c>, <c>Remove</c> and <c>Update</c> mean the same thing on every seam.
/// </summary>
/// <remarks>
/// <para>
/// A selection with <c>Use</c> replaces the previous selection of an exclusive seam, and what the previous selection owned goes with it; <c>Add</c> of an item that is already there changes nothing; <c>Remove</c> of an item that
/// is not there is reported as information; <c>Update</c> of an item that is not there is reported as a problem; the credential domains of an exclusive seam select independently; and a verb of the whole container that a keyed
/// builder calls is reported as information, because it applies to every domain. A problem fails the start of a host, information never does.
/// </para>
/// <para>
/// The scenarios read the public <see cref="FeatureCatalog"/>: the features in force, the history and the findings. The library does not compute a finding for a verb, so a scenario that expects one asserts that the verb under
/// test recorded it. Every check is filtered by the seam, the key and the credential domain it is about, so a package that records features of its own registration, or findings about other items, does not disturb it. The
/// catalog shows what a verb recorded and not what it registered, so two checks look at the service collection as well: an <c>Add</c> that is repeated must leave the number of registrations as it was, and, for a set that
/// supplies <see cref="FeatureVerbSet.Owns"/>, a selection must drop what the previous selection owned and register what the new one needs. The scenarios of <see cref="ContainerSeams"/> also tell where the registrations of an
/// item are in the service collection, because the container hands them to the library in that order. The scenarios are applied to each <see cref="FeatureVerbSet"/> of the harness
/// that they fit, and are reported as not applicable when no set fits. The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.
/// </para>
/// <para>
/// The six scenarios of <see cref="All"/> are the ones the adapter runs for every package. <see cref="ContainerSeams"/> lists the scenarios that only the seams of the whole container have, such as the exclusive selection of the
/// container and the items that every credential domain shares; a test class runs them by name with <see cref="Find"/>, and the sets that supply <see cref="FeatureVerbSet.AddOverload"/> and <see cref="FeatureVerbSet.Owner"/> take part
/// in the ones that need them. <see cref="PackageSeams"/> lists the scenario of what goes with the verbs of a package: a block of log-event ids that the package reserves
/// (<see cref="FeatureVerbSet.LogBlock"/>); it too runs by name, on the sets that list that member.
/// </para>
/// </remarks>
public static partial class FeatureVerbContractScenarios
{
	private const string DOMAIN_A = "domain-a";

	private const string DOMAIN_B = "domain-b";

	// The builders a scenario of the container seams is run for: the default one and one of a credential domain.
	private static readonly string?[] _builders = [null, DOMAIN_A];

	// The pairs of builders that make the first and the second selection, in both orders.
	private static readonly (string? First, string? Second)[] _builderPairs = [(null, DOMAIN_A), (DOMAIN_A, null)];

	private static readonly bool[] _routes = [false, true];

	/// <summary>Lists the scenarios of the feature-verb contract.</summary>
	/// <value>The scenarios, in the order of the verbs: use, add, remove, update, then the two about credential domains. <see cref="ContainerSeams"/> lists the others.</value>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> All { get; } =
	[
		new("Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned", "Selecting a second item on an exclusive seam replaces the first: only the new selection is in force, the history keeps both selections, and the second is recorded as selected or replaced; when the set supplies a probe of what an item owns, the first selection owns nothing any more and the second owns something.", Sync(UseReplaces)),
		new("Add_TheSameItemTwice_ChangesNothingTheSecondTime", "Adding an item that the same package added to the same builder before changes nothing that is in force, adds no registration and no record to the history, and is not a problem.", Sync(AddIsIdempotent)),
		new("Remove_OfAnAbsentItem_RecordsInformationNotAProblem", "Removing an item that was never added leaves nothing in force and is reported as information, not as a problem.", Sync(RemoveOfAbsentIsInformation)),
		new("Update_OfAnAbsentItem_RecordsAProblem", "Updating an item that was never added puts nothing in force and is reported as a problem, because a verb the host called must not do nothing without saying so.", Sync(UpdateOfAbsentIsAProblem)),
		new("Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone", "A selection in one credential domain does not displace the selection of another domain, and a second selection in a domain replaces only that domain's first, with the registrations it owned when the set supplies a probe of what an item owns.", Sync(DomainsAreIndependent)),
		new("ContainerVerb_FromAKeyedBuilder_RecordsInformation", "A verb of the whole container that is called from the builder of a credential domain is reported as information, and its effect is in force in every domain.", Sync(ContainerVerbFromKeyedBuilder)),
	];

	/// <summary>Lists the scenarios of the verbs of the seams that belong to the whole container: the exclusive selections of the container and the items of the seams whose items are registered once for every credential domain.</summary>
	/// <value>The scenarios, in the order of the verbs: use from one builder and from two, add through the other overload, add in order, remove of an item in force, then the owner.</value>
	/// <remarks>
	/// <para>
	/// These scenarios are kept apart from <see cref="All"/> because they state what the container seams of a package add to the six clauses of that list, and the adapter that runs that list under a test framework runs exactly those six. A test
	/// class runs them by name with <see cref="Find"/>, on a harness whose sets fit them, and a scenario that fits no set is reported as not applicable. A set that is exclusive for the whole container is checked with two builders: a
	/// second selection from the builder that made the first is information that the later selection won, and a second selection from another builder is a problem, because only the order of the calls settles it. The items of a
	/// seam that is registered once for every domain are checked for the other overload of <c>Add</c> (an item is the same item whichever overload added it), for the order in which they are in force (the order they were added), for what
	/// a removal drops (its registrations, and nothing of the other items), and, for a set that names its owner, for the owner that every record and finding carries, the finding of a selection from a second builder among them. The
/// order of the items is the order of their registrations in the service collection as well as in the catalog, and an item is registered once by each route that adds it.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> ContainerSeams { get; } =
	[
		new("Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation", "Selecting a second item on an exclusive seam of the whole container from the builder that made the first selection replaces it, and the last selection wins in either direction: one item is in force with the scope of the whole container whichever domain the builder belongs to, it is in force in every other domain too, the registrations of the earlier selection are dropped when the set supplies a probe of what an item owns, and the replacement is reported as information and never as a problem.", Sync(UseFromTheSameBuilder)),
		new("Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem", "Selecting a second item on an exclusive seam of the whole container from another builder than the one that made the first selection, the default builder or a keyed one in either order, is reported as a problem about the later selection, because only the order of the calls decides which one wins; the later selection is still the only one in force, and the first selection alone is no problem.", Sync(UseFromAnotherBuilder)),
		new("Add_TheSameItemThroughItsOtherOverload_ChangesNothing", "Adding an item through the overload that the set lists as the other route, after the first route added it and the other way round, changes nothing that is in force, adds no registration and no record to the history, and is not a problem, because an item is identified by its key and not by the way it was added; when the set supplies a probe of what an item owns, the first route registers the item exactly once.", Sync(AddThroughTheOtherOverload)),
		new("Add_TwoItems_AreInForceInTheOrderTheyWereAdded", "Two items added one after the other are in force in the order they were added, whichever of the two comes first, and when the set supplies a probe of what an item owns, everything the first owns is registered in the service collection before everything the second owns, whichever of the two is added first, because the container hands the registrations to the library in that order.", Sync(AddKeepsTheOrder)),
		new("Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers", "Removing an item that is in force takes it out of force, records the removal in the history without a problem, drops what it owns when the set supplies a probe of what an item owns, leaves the other item in force with its registrations, and lets the removed item be added again.", Sync(RemoveOfAnItemInForce)),
		new("Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding", "Every record and every finding that the verbs of a set write about its items, for the default domain and for a keyed one, carries the owner the set names, the name of the assembly of the package that makes the registration, so a registration is never attributed to another package; a selection from a second builder of an exclusive seam of the whole container, which is a problem, is checked too.", Sync(VerbsRecordTheOwner)),
	];

	/// <summary>Lists the scenarios of what goes with the verbs of a seam: a block of log-event ids that a package reserves.</summary>
	/// <value>The scenarios: the log block.</value>
	/// <remarks>
	/// <para>
	/// These scenarios are kept apart from <see cref="All"/> for the same reason as <see cref="ContainerSeams"/>: the adapter that runs that list under a test framework runs exactly those six, and most packages have no log block. A test
	/// class runs them by name with <see cref="Find"/>, on a harness whose sets list <see cref="FeatureVerbSet.LogBlock"/>, and a scenario that fits no set is reported as not applicable.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> PackageSeams { get; } =
	[
		new("LogBlock_OfAPackage_IsFreeAndHoldsTheEventIdsOfThePackage", "The block of log-event ids that a package reserves is accepted for its owner, once and again, which means it overlaps no block of NetTiller.Core and no block that another package reserved, and every event id of the log methods of the package lies inside the block and is used once.", Sync(LogBlockIsFreeAndHoldsTheIds)),
	];

	/// <summary>Finds a scenario by its name, in <see cref="All"/>, in <see cref="ContainerSeams"/>, in <see cref="PackageSeams"/>, in <see cref="ScopeOpeners"/>, in <see cref="DomainItems"/> and in <see cref="TemplateVerbs"/>.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IFeatureVerbContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IFeatureVerbContractHarness> scenario in Lists.SelectMany(static list => list))
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no feature-verb contract scenario named '{name}'.", nameof(name));
	}

	// Every list of scenarios, for Find: a list that another part of the class adds is named here.
	private static IEnumerable<IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>>> Lists => [All, ContainerSeams, PackageSeams, ScopeOpeners, DomainItems, TemplateVerbs];

	private static Func<IFeatureVerbContractHarness, CancellationToken, Task> Sync(Action<IFeatureVerbContractHarness> scenario) =>
		(harness, _) =>
		{
			scenario(harness);
			return Task.CompletedTask;
		};

	private static void UseReplaces(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Use is not null))
		{
			(string first, string second) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Use!(builder, first);
			set.Use!(builder, second);

			FeatureCatalog catalog = Read(harness, services, set);
			SeamKind? kind = catalog.KindOf(set.Seam);
			RequireExclusive(set, kind, "Use");
			if (kind == SeamKind.ExclusivePerKey && set.Scope == FeatureScope.Container)
			{
				// The items of such a seam exclude each other only by key, so a second key does not replace the first.
				continue;
			}

			List<FeatureRecord> inForce = [.. catalog.Effective.Where(record => Same(record.Seam, set.Seam))];
			ContractCheck.True(inForce.Count == 1 && Same(inForce[0].Key, second), $"After '{first}' and then '{second}' were selected on the seam '{set.Seam}', the items in force are [{Items(inForce)}], but only '{second}' may be in force: a selection replaces the previous one.");
			ContractCheck.Equal(set.Scope, inForce[0].Scope, $"the scope of the selection on the seam '{set.Seam}'");

			List<FeatureRecord> history = [.. catalog.History.Where(record => Same(record.Seam, set.Seam))];
			int firstAt = history.FindIndex(record => Same(record.Key, first));
			int secondAt = history.FindLastIndex(record => Same(record.Key, second));
			ContractCheck.True(firstAt >= 0 && secondAt > firstAt, $"The history of the seam '{set.Seam}' must keep both selections in call order, but it holds [{Items(history)}].");
			ContractCheck.True(history[secondAt].Action is FeatureAction.Selected or FeatureAction.Replaced, $"The second selection on the seam '{set.Seam}' was recorded as {history[secondAt].Action}; a selection is recorded as Selected or Replaced.");

			ContractCheck.False(
				FindingsAbout(catalog, set, first, builder.Name).Concat(FindingsAbout(catalog, set, second, builder.Name)).Any(static finding => finding.Severity == FeatureSeverity.Problem),
				$"Selecting a second item on the seam '{set.Seam}' from the same builder recorded a problem; replacing a selection of the same builder is not a clash.");

			if (set.Owns is { } owns)
			{
				ContractCheck.False(owns(services, first, builder.Name), $"After '{first}' and then '{second}' were selected on the seam '{set.Seam}', the service collection still holds what the previous selection '{first}' owns: a selection drops what the previous selection owned.");
				ContractCheck.True(owns(services, second, builder.Name), $"After '{second}' was selected on the seam '{set.Seam}', the service collection holds nothing that '{second}' owns: a selection registers what the new item needs.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has a Use verb on a seam that a second selection replaces.");
	}

	private static void AddIsIdempotent(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Add is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Add!(builder, key);
			FeatureCatalog catalogAfterFirst = Read(harness, services, set);
			RequireCollection(set, catalogAfterFirst.KindOf(set.Seam), "Add");
			List<FeatureRecord> afterFirst = InForce(catalogAfterFirst, set, key);
			ContractCheck.True(afterFirst.Count == 1, $"After Add('{key}') the item must be in force once on the seam '{set.Seam}', but [{Items(afterFirst)}] is in force.");
			ContractCheck.Equal(set.Scope, afterFirst[0].Scope, $"the scope of the item added on the seam '{set.Seam}'");
			int registrations = services.Count;
			int records = HistoryOf(catalogAfterFirst, set, key).Count;

			set.Add!(builder, key);
			FeatureCatalog catalog = Read(harness, services, set);
			List<FeatureRecord> afterSecond = InForce(catalog, set, key);
			ContractCheck.True(afterFirst.SequenceEqual(afterSecond), $"Add('{key}') a second time changed what is in force on the seam '{set.Seam}': it was [{Items(afterFirst)}] and is [{Items(afterSecond)}]. Adding the same item again must change nothing.");
			ContractCheck.False(
				FindingsAbout(catalog, set, key, builder.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
				$"Add('{key}') a second time recorded a problem on the seam '{set.Seam}'; adding the same item again from the same package is not a clash.");
			ContractCheck.True(services.Count == registrations, $"Add('{key}') a second time changed the service registrations on the seam '{set.Seam}': there were {registrations} and there are {services.Count}. Adding the same item again must change nothing.");
			int recordsAdded = HistoryOf(catalog, set, key).Count - records;
			ContractCheck.True(recordsAdded == 0, $"Add('{key}') a second time added {recordsAdded} record(s) about the item to the history of the seam '{set.Seam}'. Adding the same item again must change nothing.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add verb.");
	}

	private static void RemoveOfAbsentIsInformation(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Remove is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Remove!(builder, key);

			FeatureCatalog catalog = Read(harness, services, set);
			RequireCollection(set, catalog.KindOf(set.Seam), "Remove");
			List<FeatureFinding> findings = FindingsAbout(catalog, set, key, builder.Name);
			ContractCheck.False(findings.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Remove('{key}') of an item that was never added recorded a problem on the seam '{set.Seam}'; removing an absent item is information, because the host ends up as it wanted.");
			ContractCheck.True(findings.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Remove('{key}') of an item that was never added recorded no information finding about it on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that there was nothing to remove.");
			ContractCheck.True(InForce(catalog, set, key).Count == 0, $"Remove('{key}') of an item that was never added left [{Items(InForce(catalog, set, key))}] in force on the seam '{set.Seam}'.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has a Remove verb.");
	}

	private static void UpdateOfAbsentIsAProblem(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Update is not null))
		{
			(string key, _) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Update!(builder, key);

			FeatureCatalog catalog = Read(harness, services, set);
			ContractCheck.True(
				FindingsAbout(catalog, set, key, builder.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
				$"Update('{key}') of an item that was never added recorded no problem about it on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that there was nothing to update.");
			ContractCheck.True(InForce(catalog, set, key).Count == 0, $"Update('{key}') of an item that was never added put [{Items(InForce(catalog, set, key))}] in force on the seam '{set.Seam}'; an update changes an item, it does not add one.");
			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Update verb.");
	}

	private static void DomainsAreIndependent(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Use is not null && candidate.Scope == FeatureScope.Domain))
		{
			(string first, string second) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder domainA = harness.CreateBuilder(services, DOMAIN_A);
			INetTillerBuilder domainB = harness.CreateBuilder(services, DOMAIN_B);

			set.Use!(domainA, first);
			set.Use!(domainB, first);
			set.Use!(domainB, second);

			FeatureCatalog catalog = Read(harness, services, set);
			RequireExclusive(set, catalog.KindOf(set.Seam), "Use");
			ContractCheck.True(catalog.Has(set.Seam, first, DOMAIN_A), $"'{first}', selected in the domain '{DOMAIN_A}', is not in force there after the domain '{DOMAIN_B}' made its own selections on the seam '{set.Seam}': the domains must not displace each other.");
			ContractCheck.True(catalog.Has(set.Seam, second, DOMAIN_B), $"'{second}', selected in the domain '{DOMAIN_B}', is not in force there on the seam '{set.Seam}'.");
			ContractCheck.False(catalog.Has(set.Seam, second, DOMAIN_A), $"'{second}', selected in the domain '{DOMAIN_B}', is in force in the domain '{DOMAIN_A}' on the seam '{set.Seam}': a selection of one domain must stay in that domain.");
			ContractCheck.False(catalog.Has(set.Seam, first, DOMAIN_B), $"'{first}' is still in force in the domain '{DOMAIN_B}' after that domain selected '{second}' on the seam '{set.Seam}': a second selection must replace the first of its own domain.");

			if (set.Owns is { } owns)
			{
				ContractCheck.True(owns(services, first, DOMAIN_A), $"After the domain '{DOMAIN_B}' made its own selections on the seam '{set.Seam}', the service collection no longer holds what '{first}' owns in the domain '{DOMAIN_A}': the domains must not drop each other's registrations.");
				ContractCheck.False(owns(services, first, DOMAIN_B), $"After the domain '{DOMAIN_B}' selected '{second}' on the seam '{set.Seam}', the service collection still holds what '{first}' owns in that domain: a second selection must drop what the first owned.");
				ContractCheck.True(owns(services, second, DOMAIN_B), $"After '{second}' was selected in the domain '{DOMAIN_B}' on the seam '{set.Seam}', the service collection holds nothing that '{second}' owns there.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has a Use verb on a seam whose features belong to a credential domain.");
	}

	private static void ContainerVerbFromKeyedBuilder(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Scope == FeatureScope.Container && candidate.Add is not null))
		{
			(string first, string second) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder keyed = harness.CreateBuilder(services, DOMAIN_A);
			INetTillerBuilder shared = harness.CreateBuilder(services, null);

			set.Add!(keyed, first);

			FeatureCatalog catalog = Read(harness, services, set);
			RequireCollection(set, catalog.KindOf(set.Seam), "Add");
			List<FeatureFinding> added = FindingsAbout(catalog, set, first, DOMAIN_A);
			ContractCheck.True(added.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Add('{first}') from the builder of the domain '{DOMAIN_A}' recorded no information finding for that domain on the seam '{set.Seam}': the seam belongs to the whole container, so the call applies to every domain and the verb must say so.");
			ContractCheck.False(added.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Add('{first}') from the builder of the domain '{DOMAIN_A}' recorded a problem on the seam '{set.Seam}'; a container verb called from a keyed builder is information.");
			ContractCheck.True(catalog.Has(set.Seam, first, null) && catalog.Has(set.Seam, first, DOMAIN_B), $"'{first}', added from the builder of the domain '{DOMAIN_A}', is not in force in the other domains on the seam '{set.Seam}'.");

			set.Add!(shared, second);
			ContractCheck.Equal(0, FindingsAbout(Read(harness, services, set), set, second, null).Count, $"the findings about '{second}', added from the builder of the default domain on the seam '{set.Seam}'");

			Action<INetTillerBuilder, string>? update = set.Update;
			if (update is not null)
			{
				List<FeatureFinding> updated = NewFindings(harness, services, set, second, DOMAIN_A, () => update(keyed, second));
				ContractCheck.True(updated.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Update('{second}') from the builder of the domain '{DOMAIN_A}' recorded no information finding for that domain on the seam '{set.Seam}'.");
				ContractCheck.False(updated.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Update('{second}') of an item that is in force, from the builder of the domain '{DOMAIN_A}', recorded a problem on the seam '{set.Seam}'.");
			}

			Action<INetTillerBuilder, string>? remove = set.Remove;
			if (remove is not null)
			{
				List<FeatureFinding> removed = NewFindings(harness, services, set, second, DOMAIN_A, () => remove(keyed, second));
				ContractCheck.True(removed.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Remove('{second}') from the builder of the domain '{DOMAIN_A}' recorded no information finding for that domain on the seam '{set.Seam}'.");
				ContractCheck.False(removed.Exists(static finding => finding.Severity == FeatureSeverity.Problem), $"Remove('{second}') of an item that is in force, from the builder of the domain '{DOMAIN_A}', recorded a problem on the seam '{set.Seam}'.");
				ContractCheck.False(Read(harness, services, set).Has(set.Seam, second, null), $"'{second}' is still in force on the seam '{set.Seam}' after the builder of the domain '{DOMAIN_A}' removed it.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add verb on a seam that belongs to the whole container.");
	}

	private static void UseFromTheSameBuilder(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in ReplacingContainerSets(harness))
		{
			(string first, string second) = KeysOf(set);
			foreach (string? domain in _builders)
			{
				string caller = domain is null ? "the default builder" : $"the builder of the domain '{domain}'";
				ServiceCollection services = new();
				INetTillerBuilder builder = harness.CreateBuilder(services, domain);

				set.Use!(builder, first);
				set.Use!(builder, second);

				FeatureCatalog catalog = Read(harness, services, set);
				RequireOneInForce(catalog, set, second, $"After '{first}' and then '{second}' were selected from {caller}");
				ContractCheck.Equal(FeatureScope.Container, catalog.Effective.Single(record => Same(record.Seam, set.Seam)).Scope, $"the scope of the selection that {caller} made on the seam '{set.Seam}'");
				ContractCheck.True(catalog.Has(set.Seam, second, domain is null ? DOMAIN_B : null), $"'{second}', selected from {caller}, is not in force in the other domains on the seam '{set.Seam}': the seam belongs to the whole container.");
				List<FeatureFinding> about = FindingsAbout(catalog, set, second, builder.Name);
				ContractCheck.False(Problems(catalog, set, first, second).Any(), $"Selecting '{second}' after '{first}' from {caller} recorded a problem on the seam '{set.Seam}'; replacing a selection of the same builder is not a clash.");
				ContractCheck.True(about.Exists(static finding => finding.Severity == FeatureSeverity.Information), $"Selecting '{second}' after '{first}' from {caller} recorded no information finding about '{second}' on the seam '{set.Seam}': the library records no finding for a verb, so the verb must report that it replaced the earlier selection.");

				if (set.Owns is { } owns)
				{
					ContractCheck.False(owns(services, first, builder.Name), $"After '{second}' replaced '{first}' on the seam '{set.Seam}', the service collection still holds what '{first}' owns: a selection drops what the previous selection owned.");
					ContractCheck.True(owns(services, second, builder.Name), $"After '{second}' was selected on the seam '{set.Seam}', the service collection holds nothing that '{second}' owns.");
				}

				set.Use!(builder, first);

				FeatureCatalog again = Read(harness, services, set);
				RequireOneInForce(again, set, first, $"After '{first}', '{second}' and then '{first}' were selected from {caller}");
				ContractCheck.False(Problems(again, set, first, second).Any(), $"Selecting '{first}' again from {caller} recorded a problem on the seam '{set.Seam}'; the last selection of the same builder wins without a clash.");
				if (set.Owns is { } ownsAgain)
				{
					ContractCheck.True(ownsAgain(services, first, builder.Name) && !ownsAgain(services, second, builder.Name), $"After '{first}' was selected again on the seam '{set.Seam}', the service collection must hold what '{first}' owns and nothing that '{second}' owns.");
				}
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has a Use verb on an exclusive seam of the whole container.");
	}

	private static void UseFromAnotherBuilder(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in ReplacingContainerSets(harness))
		{
			(string first, string second) = KeysOf(set);
			foreach ((string? firstDomain, string? secondDomain) in _builderPairs)
			{
				string order = $"from the {Describe(firstDomain)} and then '{second}' from the {Describe(secondDomain)}";
				ServiceCollection services = new();
				INetTillerBuilder byFirst = harness.CreateBuilder(services, firstDomain);
				INetTillerBuilder bySecond = harness.CreateBuilder(services, secondDomain);

				set.Use!(byFirst, first);
				ContractCheck.False(Problems(Read(harness, services, set), set, first, second).Any(), $"The first selection of '{first}' on the seam '{set.Seam}' recorded a problem; a selection that replaces nothing is no clash.");

				set.Use!(bySecond, second);

				FeatureCatalog catalog = Read(harness, services, set);
				ContractCheck.True(
					FindingsAbout(catalog, set, second, bySecond.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
					$"After '{first}' was selected {order} on the seam '{set.Seam}', no problem is recorded about '{second}': the seam belongs to the whole container, so a selection from a second builder is a conflict that only the order of the calls settles, and the verb must report it.");
				RequireOneInForce(catalog, set, second, $"After '{first}' was selected {order}");
				if (set.Owns is { } owns)
				{
					ContractCheck.True(owns(services, second, bySecond.Name) && !owns(services, first, byFirst.Name), $"After '{second}' replaced '{first}' {order} on the seam '{set.Seam}', the service collection must hold what '{second}' owns and nothing that '{first}' owns: the later selection wins.");
				}
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has a Use verb on an exclusive seam of the whole container.");
	}
}
