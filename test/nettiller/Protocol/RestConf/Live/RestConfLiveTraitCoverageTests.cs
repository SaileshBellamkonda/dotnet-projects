// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>
/// Guards the traits that keep the smoke rows out of CI. The CI step of this project excludes <c>Category=Docker</c> and <c>Category=ContainerLab</c>: a smoke class without <c>Category=Docker</c> would
/// start a container there, and a containerlab class of a vendor image without <c>Lab=Gated</c> would not be excluded by the filters that select the lab tier.
/// </summary>
public sealed class RestConfLiveTraitCoverageTests
{
	/// <summary>Verifies that every smoke class is of the Docker category and names its target in exactly one <c>Lab</c> trait.</summary>
	[Fact]
	public void EverySmokeClass_IsADockerClassWithOneLabTrait()
	{
		// Arrange
		Type[] smoke = [.. SmokeClasses()];

		// Act
		string[] problems = [.. smoke.Where(static type => !Values(type, "Category").Contains("Docker", StringComparer.Ordinal) || Values(type, "Lab").Length != 1).Select(static type => type.Name)];

		// Assert
		Assert.Equal(["CeosRestConfLiveTests", "ClixonRestConfLiveTests"], smoke.Select(static type => type.Name).Order(StringComparer.Ordinal));
		Assert.Empty(problems);
	}

	/// <summary>Verifies that the class of the containerlab target is of the ContainerLab category and of the Gated tier, and that the container of Clixon is not a lab.</summary>
	[Fact]
	public void OnlyTheCeosClass_IsAGatedContainerLabClass()
	{
		// Arrange
		Type[] smoke = [.. SmokeClasses()];

		// Act
		string[] labs = [.. smoke.Where(static type => Values(type, "Category").Contains("ContainerLab", StringComparer.Ordinal)).Select(static type => type.Name)];
		string[] gated = [.. smoke.Where(static type => Values(type, "Lab").Contains("Gated", StringComparer.Ordinal)).Select(static type => type.Name)];

		// Assert
		Assert.Equal(["CeosRestConfLiveTests"], labs);
		Assert.Equal(["CeosRestConfLiveTests"], gated);
	}

	// A smoke class is one with a target fixture, however it is derived.
	private static IEnumerable<Type> SmokeClasses() =>
		typeof(RestConfLiveTraitCoverageTests).Assembly.GetTypes().Where(static type => type is { IsClass: true, IsAbstract: false }
			&& type.GetInterfaces().Any(static item => item.IsGenericType && item.GetGenericTypeDefinition() == typeof(IClassFixture<>)
				&& item.GetGenericArguments()[0].IsAssignableTo(typeof(RestConfLiveTarget))));

	private static string[] Values(Type type, string name) =>
		[.. type.GetCustomAttributes<TraitAttribute>(inherit: true).Where(trait => trait.Name == name).Select(static trait => trait.Value)];
}
