// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Protocol.NetConf.Live;

/// <summary>
/// Guards the traits that keep the smoke rows out of CI and out of a local run that excludes containers. A smoke class without <c>Category=Docker</c> or <c>Category=ContainerLab</c> would start a
/// container there.
/// </summary>
public sealed class NetConfLiveTraitCoverageTests
{
	/// <summary>Verifies that every smoke class is of both container categories and names its target in exactly one <c>Lab</c> trait.</summary>
	[Fact]
	public void EverySmokeClass_HasTheContainerTraitsAndOneLabTrait()
	{
		// Arrange: a smoke class is one with the server fixture.
		Type[] smoke = [.. typeof(NetConfLiveTraitCoverageTests).Assembly.GetTypes().Where(static type => type is { IsClass: true, IsAbstract: false }
			&& type.GetInterfaces().Contains(typeof(IClassFixture<Netopeer2Target>)))];

		// Act
		string[] problems = [.. smoke.Where(static type => !Values(type, "Category").Contains("Docker", StringComparer.Ordinal)
			|| !Values(type, "Category").Contains("ContainerLab", StringComparer.Ordinal)
			|| Values(type, "Lab").Length != 1).Select(static type => type.Name)];

		// Assert
		Assert.Equal(["Netopeer2NetConfLiveTests"], smoke.Select(static type => type.Name));
		Assert.Empty(problems);
	}

	private static string[] Values(Type type, string name) =>
		[.. type.GetCustomAttributes<TraitAttribute>(inherit: true).Where(trait => trait.Name == name).Select(static trait => trait.Value)];
}
