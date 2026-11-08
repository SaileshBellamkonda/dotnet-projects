// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Guards the trait that the CI workflow splits the ContainerLab tier by: every live class (<c>Category=ContainerLab</c>) names its lab family in a <c>Lab</c> trait. The workflow runs the heavy families
/// (<c>VyOS</c>, <c>Mixed</c>, <c>SrLinux</c>, <c>MikroTik</c>) in jobs of their own by that trait and everything else in one more job that excludes those four, so a live class without the trait would fall into the last job by
/// accident and a misspelled family would silently stay out of its own job.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LabTraitCoverageTests
{
	private const string CATEGORY_TRAIT = "Category";

	private const string CONTAINER_LAB_CATEGORY = "ContainerLab";

	private const string LAB_TRAIT = "Lab";

	/// <summary>The families the CI workflow runs in jobs of their own; the tests of the workflow's filters name them literally.</summary>
	private static readonly string[] _heavyFamilies = ["MikroTik", "Mixed", "SrLinux", "VyOS"];

	/// <summary>Verifies that every live class carries exactly one <c>Lab</c> trait with a non-empty value.</summary>
	[Fact]
	public void EveryContainerLabClass_NamesItsLabFamilyInOneLabTrait()
	{
		// Arrange
		IEnumerable<Type> liveClasses = LiveClasses();

		// Act
		string[] problems = [.. liveClasses
			.Select(static type => (Type: type, Labs: type.GetCustomAttributes<TraitAttribute>(inherit: true).Where(static trait => trait.Name == LAB_TRAIT).Select(static trait => trait.Value).ToArray()))
			.Where(static entry => entry.Labs.Length != 1 || string.IsNullOrWhiteSpace(entry.Labs[0]))
			.Select(static entry => $"{entry.Type.FullName}: {entry.Labs.Length} Lab traits")
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>Verifies that the four heavy families the workflow splits out are really used, and that no class carries a <c>Lab</c> trait without the <c>ContainerLab</c> category (the workflow's filter for the last job needs both).</summary>
	[Fact]
	public void TheHeavyFamilies_AreUsedAndTheLabTraitOnlyMarksLiveClasses()
	{
		// Arrange
		Type[] liveClasses = [.. LiveClasses()];
		HashSet<string> families = [.. liveClasses.SelectMany(static type => type.GetCustomAttributes<TraitAttribute>(inherit: true).Where(static trait => trait.Name == LAB_TRAIT).Select(static trait => trait.Value))];
		string[] labTraitOutsideTheCategory = [.. typeof(LabTraitCoverageTests).Assembly.GetTypes()
			.Where(static type => type.IsClass && type.GetCustomAttributes<TraitAttribute>(inherit: true).Any(static trait => trait.Name == LAB_TRAIT)
				&& !type.GetCustomAttributes<TraitAttribute>(inherit: true).Any(static trait => trait.Name == CATEGORY_TRAIT && trait.Value == CONTAINER_LAB_CATEGORY))
			.Select(static type => type.FullName ?? type.Name)
			.Order(StringComparer.Ordinal)];

		// Act / Assert
		Assert.All(_heavyFamilies, family => Assert.Contains(family, families));
		Assert.Empty(labTraitOutsideTheCategory);
	}

	private static IEnumerable<Type> LiveClasses() =>
		typeof(LabTraitCoverageTests).Assembly.GetTypes()
			.Where(static type => type.IsClass && type.GetCustomAttributes<TraitAttribute>(inherit: true).Any(static trait => trait.Name == CATEGORY_TRAIT && trait.Value == CONTAINER_LAB_CATEGORY));
}
