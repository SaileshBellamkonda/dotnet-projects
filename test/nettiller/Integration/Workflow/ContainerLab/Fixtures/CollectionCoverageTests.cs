// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Guards the rule that keeps labs from deploying concurrently inside this process: every test class of the ContainerLab folder (the namespace <c>GoldBull.Integration.NetTiller.ContainerLab</c> and below) belongs to
/// <see cref="ContainerLabCollectionDefinition"/>, the one non-parallel collection. A new test class that forgets the attribute would run in parallel with the others (and with the shared labs), so it fails this test. The
/// other classes of the assembly (the workflow tiers outside the ContainerLab folder) are not in this collection on purpose: xUnit runs a collection that disables parallelization alone, after the parallel ones, so they never overlap a lab.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CollectionCoverageTests
{
	private const string CONTAINER_LAB_NAMESPACE = "GoldBull.Integration.NetTiller.ContainerLab";

	/// <summary>Verifies that every class of the ContainerLab folder with a test method is in the one non-parallel collection.</summary>
	[Fact]
	public void EveryTestClass_IsInTheNonParallelContainerLabCollection()
	{
		// Arrange
		IEnumerable<Type> testClasses = typeof(CollectionCoverageTests).Assembly.GetTypes()
			.Where(static type => type.IsClass && IsInContainerLabNamespace(type) && type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
				.Any(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: true).Length > 0));

		// Act
		string[] outside = [.. testClasses
			.Where(static type => !type.GetCustomAttributes<CollectionAttribute>(inherit: true).Any(static attribute => attribute.Name == ContainerLabCollectionDefinition.NAME))
			.Select(static type => type.FullName ?? type.Name)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Empty(outside);
	}

	private static bool IsInContainerLabNamespace(Type type) =>
		type.Namespace is { } name && (name == CONTAINER_LAB_NAMESPACE || name.StartsWith(CONTAINER_LAB_NAMESPACE + ".", StringComparison.Ordinal));

	/// <summary>Verifies that the collection definition really disables parallelization (the property every other guarantee rests on).</summary>
	[Fact]
	public void TheCollectionDefinition_DisablesParallelization()
	{
		// Arrange / Act
		CollectionDefinitionAttribute? definition = typeof(ContainerLabCollectionDefinition).GetCustomAttribute<CollectionDefinitionAttribute>();

		// Assert
		Assert.NotNull(definition);
		Assert.Equal(ContainerLabCollectionDefinition.NAME, definition.Name);
		Assert.True(definition.DisableParallelization);
	}
}
