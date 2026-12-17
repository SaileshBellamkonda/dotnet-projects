// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Logging;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class FeatureVerbContractScenarios
{
	private static void VerbsRecordTheOwner(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Owner is not null))
		{
			(string first, string second) = KeysOf(set);
			foreach (string? domain in _builders)
			{
				ServiceCollection services = new();
				INetTillerBuilder builder = harness.CreateBuilder(services, domain);

				// Every verb of the set runs, in an order in which each of them writes a record and, where it can, a finding: the item in force, the same item again, the item that is not there, and a selection that another builder made.
				if (set.Use is { } use)
				{
					use(builder, first);
					use(builder, second);
					if (set.Scope == FeatureScope.Container)
					{
						// A selection of a seam of the whole container that a second builder makes is the one that is a problem, so the owner of that finding is checked as well.
						use(harness.CreateBuilder(services, domain is null ? DOMAIN_A : null), first);
					}
				}

				if (set.Add is { } add)
				{
					add(builder, first);
					set.AddOverload?.Invoke(builder, first);
					add(builder, second);
				}

				set.Update?.Invoke(builder, first);
				if (set.Remove is { } remove)
				{
					remove(builder, first);
					remove(builder, first);
				}

				set.Update?.Invoke(builder, first);

				FeatureCatalog catalog = Read(harness, services, set);
				List<(string What, string Key, string Owner)> written =
				[
					.. catalog.History.Where(record => Same(record.Seam, set.Seam) && ItemOf(set, record.Key)).Select(static record => ($"record ({record.Action})", record.Key, record.Owner)),
					.. catalog.Findings.Where(finding => Same(finding.Seam, set.Seam) && ItemOf(set, finding.Key)).Select(static finding => ($"{finding.Severity} finding", finding.Key, finding.Owner)),
				];
				ContractCheck.True(written.Count > 0, $"The verbs of the seam '{set.Seam}' wrote no record and no finding about '{first}' or '{second}' from the {Describe(domain)}, so there is no owner to check.");
				foreach ((string what, string key, string owner) in written)
				{
					ContractCheck.True(string.Equals(owner, set.Owner, StringComparison.Ordinal), $"The {what} about '{key}' on the seam '{set.Seam}' carries the owner '{owner}', but the set names '{set.Owner}': a verb records the name of the assembly of the package that makes the registration.");
				}
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness names its owner.");
	}

	private static void LogBlockIsFreeAndHoldsTheIds(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.LogBlock is not null))
		{
			ContractCheck.True(set.Owner is not null, $"The verb set of the seam '{set.Seam}' lists a log block, but does not name its owner; a block is reserved for the package that owns it.");
			LogEventRange block = set.LogBlock!;
			IReadOnlyList<string> refused = LogEventBlocks.Check(set.Owner!, block);
			ContractCheck.True(refused.Count == 0, $"The log-event block {block.First} to {block.Last} ('{block.Area}') is refused for the owner '{set.Owner}': {string.Join(" ", refused)}");
			ContractCheck.True(LogEventBlocks.Check(set.Owner!, block).Count == 0, $"The log-event block {block.First} to {block.Last} ('{block.Area}') was accepted for the owner '{set.Owner}' and refused the second time: the same reservation again must change nothing.");
			if (set.LogEventIds is { } ids)
			{
				List<int> outside = [.. ids.Where(id => id < block.First || id > block.Last)];
				ContractCheck.True(outside.Count == 0, $"The event ids [{string.Join(", ", outside)}] of the log methods of the package lie outside its block {block.First} to {block.Last}.");
				ContractCheck.True(ids.Distinct().Count() == ids.Count, $"The log methods of the package share an event id: the ids [{string.Join(", ", ids)}] must be used once each.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness lists a log block.");
	}

	// The sets whose Use selects on an exclusive seam of the whole container, where a second key replaces the first: the items of an exclusive-for-each-key seam exclude each other only by key, so they are left out.
	private static List<FeatureVerbSet> ReplacingContainerSets(IFeatureVerbContractHarness harness)
	{
		List<FeatureVerbSet> sets = [];
		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Use is not null && candidate.Scope == FeatureScope.Container))
		{
			SeamKind? kind = FeatureSeams.KindOf(set.Seam);
			RequireExclusive(set, kind, "Use");
			if (kind != SeamKind.ExclusivePerKey)
			{
				sets.Add(set);
			}
		}

		return sets;
	}

	// Where the registrations an item owns are in the service collection. The probe is asked about each registration alone, so it tells which registrations belong to the item; the positions are what the container hands to the library.
	private static List<int> RegistrationsOf(FeatureVerbSet set, ServiceCollection services, string key, string? domain)
	{
		Func<IServiceCollection, string, string?, bool> owns = set.Owns!;
		List<int> positions = [];
		for (int at = 0; at < services.Count; at++)
		{
			if (owns(new ServiceCollection { services[at] }, key, domain))
			{
				positions.Add(at);
			}
		}

		return positions;
	}

	private static void RequireOneInForce(FeatureCatalog catalog, FeatureVerbSet set, string key, string after)
	{
		List<FeatureRecord> inForce = [.. catalog.Effective.Where(record => Same(record.Seam, set.Seam))];
		ContractCheck.True(inForce.Count == 1 && Same(inForce[0].Key, key), $"{after} on the seam '{set.Seam}', the items in force are [{Items(inForce)}], but only '{key}' may be in force: the last selection wins.");
	}

	private static IEnumerable<FeatureFinding> Problems(FeatureCatalog catalog, FeatureVerbSet set, string first, string second) =>
		catalog.Findings.Where(finding => Same(finding.Seam, set.Seam) && (Same(finding.Key, first) || Same(finding.Key, second)) && finding.Severity == FeatureSeverity.Problem);

	private static bool ItemOf(FeatureVerbSet set, string key) => set.Keys.Any(item => Same(item, key));

	private static string Describe(string? domain) => domain is null ? "default builder" : $"builder of the domain '{domain}'";

	private static List<FeatureVerbSet> SetsWhere(IFeatureVerbContractHarness harness, Func<FeatureVerbSet, bool> fits) => [.. harness.VerbSets.Where(fits)];

	// The harness lists two keys for each set, because the scenarios that need a second item must not invent a key the verbs may refuse.
	private static (string First, string Second) KeysOf(FeatureVerbSet set)
	{
		ContractCheck.True(set.Keys.Count >= 2, $"The verb set of the seam '{set.Seam}' lists {set.Keys.Count} key(s); the scenarios need two.");
		ContractCheck.False(Same(set.Keys[0], set.Keys[1]), $"The verb set of the seam '{set.Seam}' lists the key '{set.Keys[0]}' twice; the scenarios need two different items.");
		return (set.Keys[0], set.Keys[1]);
	}

	// The kind is the one that the catalog answers, which only a well-known seam has.
	private static void RequireExclusive(FeatureVerbSet set, SeamKind? kind, string verb) =>
		ContractCheck.True(kind is SeamKind.Exclusive or SeamKind.ExclusivePerKey, $"{verb} selects the item of an exclusive seam, but the seam '{set.Seam}' is {KindName(kind)}; a seam of that kind is changed with Add, Remove and Update.");

	private static void RequireCollection(FeatureVerbSet set, SeamKind? kind, string verb) =>
		ContractCheck.False(kind is SeamKind.Exclusive or SeamKind.ExclusivePerKey, $"{verb} works on the items of a keyed, multiple or ordered seam, but the seam '{set.Seam}' is {KindName(kind)}; an exclusive seam is changed with Use.");

	private static string KindName(SeamKind? kind) => kind?.ToString() ?? "not a well-known seam";

	private static FeatureCatalog Read(IFeatureVerbContractHarness harness, IServiceCollection services, FeatureVerbSet set)
	{
		try
		{
			return harness.ReadCatalog(services);
		}
		catch (InvalidOperationException unavailable)
		{
			throw new ContractViolationException($"The feature catalog could not be read after the verbs of the seam '{set.Seam}' ran: {unavailable.Message} The harness could not build or read the container that the verbs ran against; check how it builds the service collection and how it resolves the catalog.", unavailable);
		}
	}

	// The findings that a call added: the ones about the item and the domain after the call, less the ones that were there before it.
	private static List<FeatureFinding> NewFindings(IFeatureVerbContractHarness harness, IServiceCollection services, FeatureVerbSet set, string key, string? domain, Action call)
	{
		int known = FindingsAbout(Read(harness, services, set), set, key, domain).Count;
		call();
		return [.. FindingsAbout(Read(harness, services, set), set, key, domain).Skip(known)];
	}

	private static List<FeatureFinding> FindingsAbout(FeatureCatalog catalog, FeatureVerbSet set, string key, string? domain) =>
		[.. catalog.Findings.Where(finding => Same(finding.Seam, set.Seam) && Same(finding.Key, key) && string.Equals(finding.Domain, domain, StringComparison.Ordinal))];

	private static List<FeatureRecord> HistoryOf(FeatureCatalog catalog, FeatureVerbSet set, string key) =>
		[.. catalog.History.Where(record => Same(record.Seam, set.Seam) && Same(record.Key, key))];

	private static List<FeatureRecord> InForce(FeatureCatalog catalog, FeatureVerbSet set, string key) =>
		[.. catalog.Effective.Where(record => Same(record.Seam, set.Seam) && Same(record.Key, key))];

	private static string Items(IEnumerable<FeatureRecord> records) => string.Join(", ", records.Select(static record => $"{record.Action} {record.Key}"));

	private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
