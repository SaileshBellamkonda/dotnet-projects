// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests that the default groups are no part of the public surface: the group, the class that holds the groups of the core and takes contributions, and the latch that applies the groups are used by NetTiller.Core alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultGroupSurfaceTests
{
	private static readonly Assembly _core = typeof(NetTillerClient).Assembly;

	/// <summary>
	/// Verifies that the group is a sealed record of the core that the assembly does not export.
	/// </summary>
	[Fact]
	public void DefaultGroup_IsAnInternalSealedRecordOfTheCore()
	{
		// Arrange
		Type type = typeof(DefaultGroup);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);
		bool isRecord = type.GetMethod("<Clone>$", BindingFlags.Instance | BindingFlags.Public) is not null;

		// Assert
		Assert.False(exported);
		Assert.False(type.IsVisible);
		Assert.True(type.IsSealed);
		Assert.True(isRecord);
	}

	/// <summary>
	/// Verifies that the class of the groups is not exported and that its contribution is not public.
	/// </summary>
	[Fact]
	public void DefaultGroups_AndItsContribution_AreInternal()
	{
		// Arrange
		Type type = typeof(DefaultGroups);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);
		MethodInfo contribute = Assert.Single(type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly), static method => method.Name == "Contribute");

		// Assert
		Assert.False(exported);
		Assert.False(type.IsVisible);
		Assert.True(contribute.IsAssembly);
	}

	/// <summary>
	/// Verifies that the latch that applies the groups stays internal, with the other types that only the core reads.
	/// </summary>
	[Fact]
	public void DefaultSet_StaysInternal()
	{
		// Arrange
		Type type = typeof(DefaultSet);

		// Act
		bool visible = type.IsVisible;

		// Assert
		Assert.False(visible);
	}
}
