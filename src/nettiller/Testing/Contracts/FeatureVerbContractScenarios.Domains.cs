// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

public static partial class FeatureVerbContractScenarios
{
	/// <summary>Lists the scenarios of the items that a builder of a credential domain adds and removes.</summary>
	/// <value>The scenarios: an item added to a domain and removed from it, next to the same item of the default builder and an item of another domain.</value>
	/// <remarks>
	/// <para>
	/// These scenarios are kept apart from <see cref="All"/>, which every package runs through the adapter of its test framework, and from <see cref="ContainerSeams"/>, because they speak of the verbs <c>Add</c> and <c>Remove</c> of a seam whose items
	/// belong to a credential domain (<see cref="FeatureScope.Domain"/>), which is a shape that only some sets have. A test class runs them by name with <see cref="Find"/>, and a scenario that fits no set is reported as not
	/// applicable. The selections of such a seam are in <see cref="All"/>, in the scenario about the credential domains.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<ContractScenario<IFeatureVerbContractHarness>> DomainItems { get; } =
	[
		new("Add_AndRemove_InOneDomain_LeaveTheDefaultAndTheOtherDomainsAlone", "An item that the builder of a credential domain adds belongs to that domain: removing it from the domain takes it out of that domain only, so the same item that the default builder added and an item of another domain stay in force, with their registrations when the set supplies a probe of what an item owns.", Sync(DomainItemsStayInTheirDomain)),
	];

	private static void DomainItemsStayInTheirDomain(IFeatureVerbContractHarness harness)
	{
		int exercised = 0;

		foreach (FeatureVerbSet set in SetsWhere(harness, static candidate => candidate.Add is not null && candidate.Remove is not null && candidate.Scope == FeatureScope.Domain))
		{
			(string first, string second) = KeysOf(set);
			ServiceCollection services = new();
			INetTillerBuilder byDefault = harness.CreateBuilder(services, null);
			INetTillerBuilder domainA = harness.CreateBuilder(services, DOMAIN_A);
			INetTillerBuilder domainB = harness.CreateBuilder(services, DOMAIN_B);

			set.Add!(byDefault, first);
			set.Add!(domainA, first);
			set.Add!(domainB, second);

			FeatureCatalog added = Read(harness, services, set);
			ContractCheck.True(added.Has(set.Seam, first, DOMAIN_A), $"'{first}', added in the domain '{DOMAIN_A}' on the seam '{set.Seam}', is not in force there, so a removal there could not be shown to leave anything alone.");
			ContractCheck.True(added.Has(set.Seam, first, null), $"'{first}', added by the default builder on the seam '{set.Seam}', is not in force for the default builder.");
			ContractCheck.True(added.Has(set.Seam, second, DOMAIN_B), $"'{second}', added in the domain '{DOMAIN_B}' on the seam '{set.Seam}', is not in force there.");

			set.Remove!(domainA, first);

			FeatureCatalog removed = Read(harness, services, set);
			ContractCheck.False(removed.Has(set.Seam, first, DOMAIN_A), $"'{first}', removed from the domain '{DOMAIN_A}' on the seam '{set.Seam}', is still in force there.");
			ContractCheck.True(removed.Has(set.Seam, first, null), $"'{first}', added by the default builder, is no longer in force after it was removed from the domain '{DOMAIN_A}' on the seam '{set.Seam}': a removal in a domain must not take away the item of another builder.");
			ContractCheck.True(removed.Has(set.Seam, second, DOMAIN_B), $"'{second}', added in the domain '{DOMAIN_B}', is no longer in force there after a removal in the domain '{DOMAIN_A}' on the seam '{set.Seam}': the domains must not take away each other's items.");
			ContractCheck.False(removed.Has(set.Seam, second, DOMAIN_A), $"'{second}', added in the domain '{DOMAIN_B}', is in force in the domain '{DOMAIN_A}' on the seam '{set.Seam}': an item of one domain must stay in that domain.");

			if (set.Owns is { } owns)
			{
				ContractCheck.False(owns(services, first, DOMAIN_A), $"After '{first}' was removed from the domain '{DOMAIN_A}' on the seam '{set.Seam}', the service collection still holds what it owns there.");
				ContractCheck.True(owns(services, first, null), $"After '{first}' was removed from the domain '{DOMAIN_A}' on the seam '{set.Seam}', the service collection no longer holds what it owns for the default builder.");
				ContractCheck.True(owns(services, second, DOMAIN_B), $"After '{first}' was removed from the domain '{DOMAIN_A}' on the seam '{set.Seam}', the service collection no longer holds what '{second}' owns in the domain '{DOMAIN_B}'.");
			}

			exercised++;
		}

		ContractCheck.Requires(exercised > 0, "No verb set of the harness has an Add and a Remove verb on a seam whose items belong to a credential domain.");
	}
}
