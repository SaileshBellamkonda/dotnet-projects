// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of the two facts that make the Acme project a stand-in for a package outside NetTiller: its owner constant is the full name of its assembly, and the core grants this assembly no internals.
/// </summary>
public sealed class AcmeOwnerTests
{
	/// <summary>
	/// Verifies that the owner constant that the Acme verbs pass is the full name of the assembly of the Acme project, as the owner of every package is.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssembly()
	{
		// Arrange
		string assemblyName = typeof(AcmeVerbs).Assembly.GetName().Name!;

		// Act
		string owner = AcmeVerbs.OWNER;

		// Assert
		Assert.Equal(assemblyName, owner);
		Assert.True(FeatureNames.IsValidName(owner));
	}

	/// <summary>
	/// Verifies that the assembly of the core grants no <see cref="InternalsVisibleToAttribute"/> to this assembly, so that every scenario of the project reaches the core through its public members only.
	/// </summary>
	[Fact]
	public void Core_GrantsNoInternalsToThisAssembly()
	{
		// Arrange
		string thisAssembly = typeof(AcmeVerbs).Assembly.GetName().Name!;
		Assembly core = typeof(FeatureRecording).Assembly;

		// Act
		string[] grants = [.. core.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static attribute => new AssemblyName(attribute.AssemblyName).Name!)];

		// Assert
		Assert.DoesNotContain(thisAssembly, grants);
	}
}
