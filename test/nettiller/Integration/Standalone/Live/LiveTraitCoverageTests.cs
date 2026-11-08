// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Guards the traits that the CI workflow splits this project by: a router class of the live tier carries <c>Category=ContainerLab</c> and one <c>Lab</c> trait, so that the
/// live-lab leg selects it, and <c>Category=Docker</c> as well, so that the hermetic leg (<c>--filter-not-trait Category=Docker</c>) never deploys a lab; the Docker leg excludes
/// <c>Category=ContainerLab</c>. A router class without the traits would fall into the hermetic or the Docker leg by accident.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LiveTraitCoverageTests
{
	private const string CATEGORY = "Category";

	private const string LAB = "Lab";

	/// <summary>Verifies that every class of the ContainerLab category is also of the Docker category and names its lab family in exactly one <c>Lab</c> trait.</summary>
	[Fact]
	public void EveryContainerLabClass_IsADockerClassWithOneLabTrait()
	{
		// Arrange
		Type[] liveClasses = [.. TestClasses().Where(static type => HasCategory(type, "ContainerLab"))];

		// Act
		string[] problems = [.. liveClasses
			.Where(static type => !HasCategory(type, "Docker") || Values(type, LAB).Length != 1 || string.IsNullOrWhiteSpace(Values(type, LAB)[0]))
			.Select(static type => type.FullName ?? type.Name)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.NotEmpty(liveClasses);
		Assert.Empty(problems);
	}

	/// <summary>Verifies that every router class is of the ContainerLab category and in the router-lab collection, and that only those classes carry a <c>Lab</c> trait.</summary>
	[Fact]
	public void EveryRouterClass_IsAContainerLabClassOfTheRouterCollection()
	{
		// Arrange
		Type[] routerClasses = [.. TestClasses().Where(static type => IsRouterClass(type))];

		// Act
		string[] outsideTheCategory = [.. routerClasses.Where(static type => !HasCategory(type, "ContainerLab")).Select(static type => type.Name)];
		string[] outsideTheCollection = [.. routerClasses.Where(static type => type.GetCustomAttribute<CollectionAttribute>()?.Name != RouterLabCollectionDefinition.NAME).Select(static type => type.Name)];
		string[] labTraitElsewhere = [.. TestClasses().Where(static type => Values(type, LAB).Length > 0 && !IsRouterClass(type)).Select(static type => type.Name)];

		// Assert
		Assert.Equal(["Frr", "Gated", "Gated", "MikroTik", "SrLinux", "VyOS"], routerClasses.SelectMany(static type => Values(type, LAB)).Order(StringComparer.Ordinal));
		Assert.Empty(outsideTheCategory);
		Assert.Empty(outsideTheCollection);
		Assert.Empty(labTraitElsewhere);
	}

	/// <summary>
	/// Verifies the opt-in Gated tier: the classes with <c>Lab=Gated</c> are the two account-gated router classes, each is a Docker and ContainerLab class of the router collection, and a router class has the trait exactly when
	/// its lab is a <see cref="GatedRouterLab"/>, whose images are looked for in the local store and never pulled. CI selects no class with the trait (the architecture tests keep the workflow so).
	/// </summary>
	[Fact]
	public void TheGatedClasses_AreTheTwoAccountGatedRouterClassesAndTheirLabsNeverPull()
	{
		// Arrange
		Type[] routerClasses = [.. TestClasses().Where(static type => IsRouterClass(type))];

		// Act
		Type[] gated = [.. routerClasses.Where(static type => Values(type, LAB).Contains("Gated", StringComparer.Ordinal))];
		string[] disagreeing = [.. routerClasses.Where(static type => typeof(GatedRouterLab).IsAssignableFrom(LabOf(type)) != Values(type, LAB).Contains("Gated", StringComparer.Ordinal)).Select(static type => type.Name)];

		// Assert
		Assert.Equal(["AristaEosLiveTests", "CiscoIosLiveTests"], gated.Select(static type => type.Name).Order(StringComparer.Ordinal));
		Assert.All(gated, static type => Assert.True(HasCategory(type, "Docker") && HasCategory(type, "ContainerLab") && type.GetCustomAttribute<CollectionAttribute>()?.Name == RouterLabCollectionDefinition.NAME, type.Name));
		Assert.Empty(disagreeing);
	}

	private static IEnumerable<Type> TestClasses() =>
		typeof(LiveTraitCoverageTests).Assembly.GetTypes().Where(static type => type.IsClass && !type.IsAbstract);

	private static bool IsRouterClass(Type type)
	{
		for (Type? current = type.BaseType; current is not null; current = current.BaseType)
		{
			if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(RouterLiveTests<>))
			{
				return true;
			}
		}

		return false;
	}

	private static Type LabOf(Type type)
	{
		for (Type? current = type.BaseType; current is not null; current = current.BaseType)
		{
			if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(RouterLiveTests<>))
			{
				return current.GetGenericArguments()[0];
			}
		}

		throw new InvalidOperationException($"{type.Name} is not a router class.");
	}

	private static bool HasCategory(Type type, string category) => Values(type, CATEGORY).Contains(category, StringComparer.Ordinal);

	private static string[] Values(Type type, string name) =>
		[.. type.GetCustomAttributes<TraitAttribute>(inherit: true).Where(trait => trait.Name == name).Select(static trait => trait.Value)];
}
