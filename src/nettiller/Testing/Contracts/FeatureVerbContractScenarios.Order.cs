// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Logging;

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class FeatureVerbContractScenarios
{
	private static void AddThroughTheOtherOverload(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Add is not null && candidate.AddOverload is not null))
		{
			(string key, _) = KeysOf(set);
			foreach (bool otherRouteFirst in _routes)
			{
				Action<INetTillerBuilder, string> head = otherRouteFirst ? set.AddOverload! : set.Add!;
				Action<INetTillerBuilder, string> tail = otherRouteFirst ? set.Add! : set.AddOverload!;
				string routes = otherRouteFirst ? $"Add('{key}') after the other overload added it" : $"the other overload after Add('{key}') added it";
				ServiceCollection services = new();
				INetTillerBuilder builder = harness.CreateBuilder(services, null);

				head(builder, key);
				FeatureCatalog catalogAfterFirst = Read(harness, services, set);
				RequireCollection(set, catalogAfterFirst.KindOf(set.Seam), "Add");
				List<FeatureRecord> afterFirst = InForce(catalogAfterFirst, set, key);
				ContractCheck.True(afterFirst.Count == 1, $"After the first route added '{key}' it must be in force once on the seam '{set.Seam}', but [{Items(afterFirst)}] is in force.");
				if (set.Owns is not null)
				{
					int owned = RegistrationsOf(set, services, key, builder.Name).Count;
					ContractCheck.True(owned == 1, $"After the first route added '{key}', {owned} registrations of the service collection belong to it on the seam '{set.Seam}', but a route registers an item once.");
				}

				int registrations = services.Count;
				int records = HistoryOf(catalogAfterFirst, set, key).Count;

				tail(builder, key);
				FeatureCatalog catalog = Read(harness, services, set);
				List<FeatureRecord> afterSecond = InForce(catalog, set, key);
				ContractCheck.True(afterFirst.SequenceEqual(afterSecond), $"Adding '{key}' through {routes} changed what is in force on the seam '{set.Seam}': it was [{Items(afterFirst)}] and is [{Items(afterSecond)}]. An item is the same item whichever overload added it.");
				ContractCheck.False(
					FindingsAbout(catalog, set, key, builder.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
					$"Adding '{key}' through {routes} recorded a problem on the seam '{set.Seam}'; the same item from the same package is not a clash.");
				ContractCheck.True(services.Count == registrations, $"Adding '{key}' through {routes} changed the service registrations on the seam '{set.Seam}': there were {registrations} and there are {services.Count}. Registering the same item twice changes nothing.");
				int recordsAdded = HistoryOf(catalog, set, key).Count - records;
				ContractCheck.True(recordsAdded == 0, $"Adding '{key}' through {routes} added {recordsAdded} record(s) about the item to the history of the seam '{set.Seam}'. Adding the same item again must change nothing.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness lists a second overload of Add.");
	}

	private static void AddKeepsTheOrder(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Add is not null))
		{
			(string first, string second) = KeysOf(set);
			(string, string)[] orders = [(first, second), (second, first)];
			foreach ((string head, string tail) in orders)
			{
				ServiceCollection services = new();
				INetTillerBuilder builder = harness.CreateBuilder(services, null);

				set.Add!(builder, head);
				set.Add!(builder, tail);

				FeatureCatalog catalog = Read(harness, services, set);
				RequireCollection(set, catalog.KindOf(set.Seam), "Add");
				List<FeatureRecord> inForce = [.. catalog.Effective.Where(record => Same(record.Seam, set.Seam) && (Same(record.Key, head) || Same(record.Key, tail)))];
				ContractCheck.True(inForce.Count == 2 && Same(inForce[0].Key, head) && Same(inForce[1].Key, tail), $"After Add('{head}') and then Add('{tail}') the items in force on the seam '{set.Seam}' are [{Items(inForce)}], but they must be in force in the order they were added: '{head}' and then '{tail}'.");
				if (set.Owns is not null)
				{
					List<int> headAt = RegistrationsOf(set, services, head, builder.Name);
					List<int> tailAt = RegistrationsOf(set, services, tail, builder.Name);
					ContractCheck.True(headAt.Count > 0 && tailAt.Count > 0, $"After Add('{head}') and then Add('{tail}') the service collection must hold what both items own on the seam '{set.Seam}'.");
					ContractCheck.True(headAt.Max() < tailAt.Min(), $"After Add('{head}') and then Add('{tail}') the registrations that '{head}' owns are at [{string.Join(", ", headAt)}] in the service collection and those of '{tail}' at [{string.Join(", ", tailAt)}] on the seam '{set.Seam}', but the container hands the registrations to the library in that order, so everything '{head}' owns must come before everything '{tail}' owns.");
				}
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add verb.");
	}

	private static void RemoveOfAnItemInForce(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Add is not null && candidate.Remove is not null))
		{
			(string first, string second) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder builder = harness.CreateBuilder(services, null);

			set.Add!(builder, first);
			set.Add!(builder, second);
			set.Remove!(builder, first);

			FeatureCatalog catalog = Read(harness, services, set);
			RequireCollection(set, catalog.KindOf(set.Seam), "Remove");
			ContractCheck.True(InForce(catalog, set, first).Count == 0, $"Remove('{first}') of an item that was in force left [{Items(InForce(catalog, set, first))}] in force on the seam '{set.Seam}'.");
			ContractCheck.True(InForce(catalog, set, second).Count == 1, $"Remove('{first}') left [{Items(InForce(catalog, set, second))}] of '{second}' in force on the seam '{set.Seam}', but '{second}' was not removed and must stay in force once.");
			ContractCheck.True(HistoryOf(catalog, set, first).Exists(static record => record.Action == FeatureAction.Removed), $"Remove('{first}') of an item that was in force recorded no removal in the history of the seam '{set.Seam}'.");
			ContractCheck.False(
				FindingsAbout(catalog, set, first, builder.Name).Exists(static finding => finding.Severity == FeatureSeverity.Problem),
				$"Remove('{first}') of an item that was in force recorded a problem on the seam '{set.Seam}'.");
			if (set.Owns is { } owns)
			{
				ContractCheck.False(owns(services, first, builder.Name), $"After Remove('{first}') the service collection still holds what '{first}' owns on the seam '{set.Seam}': a removal drops the registrations of the item.");
				ContractCheck.True(owns(services, second, builder.Name), $"After Remove('{first}') the service collection no longer holds what '{second}' owns on the seam '{set.Seam}': a removal takes out nothing of the other items.");
			}

			set.Add!(builder, first);

			FeatureCatalog readded = Read(harness, services, set);
			ContractCheck.True(InForce(readded, set, first).Count == 1 && InForce(readded, set, second).Count == 1, $"After Add('{first}') put the removed item back, [{Items(InForce(readded, set, first))}] of '{first}' and [{Items(InForce(readded, set, second))}] of '{second}' are in force on the seam '{set.Seam}', but each must be in force once.");
			if (set.Owns is { } ownsAgain)
			{
				ContractCheck.True(ownsAgain(services, first, builder.Name), $"After Add('{first}') put the removed item back, the service collection holds nothing that '{first}' owns on the seam '{set.Seam}'.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add verb and a Remove verb.");
	}
}
