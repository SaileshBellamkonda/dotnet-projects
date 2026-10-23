// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureOwners"/>: the owner that the verbs of NetTiller.Core pass is the full name of the assembly that defines them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureOwnersTests
{
	/// <summary>
	/// Verifies that the constant is the name of the assembly that defines the verbs, because the owner is not read from the assembly at run time, and that the name is a valid owner.
	/// </summary>
	[Fact]
	public void Core_IsTheNameOfTheAssemblyThatDefinesTheVerbs()
	{
		// Arrange
		string assembly = typeof(FeatureOperations).Assembly.GetName().Name!;

		// Act and Assert
		Assert.Equal(FeatureOwners.CORE, assembly);
		Assert.True(FeatureNames.IsValidName(FeatureOwners.CORE));
	}
}
