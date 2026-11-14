// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Tests that the profiles package reaches the core through its public surface only: the core grants no internals to this package or to its tests.
/// </summary>
/// <remarks>
/// The package validates its records with the public descriptor checks and attaches them with the public owner-taking forms of the drivers scope, so it compiles without a grant; this fails when a grant is added back.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreBoundaryTests
{
	/// <summary>
	/// Verifies that the core grants its internals to its own tests and to nothing that names the profiles package, and that the grants were read at all.
	/// </summary>
	[Fact]
	public void TheCore_GrantsNoInternals_ToTheProfilesPackageOrItsTests()
	{
		// Act
		string[] grants = [.. typeof(PlatformDescriptor).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Select(static attribute => attribute.AssemblyName)];
		string[] toProfiles = [.. grants.Where(static name => name.Contains(".Profiles", StringComparison.Ordinal))];

		// Assert
		Assert.Contains(grants, static name => name.Contains(".Core.Tests", StringComparison.Ordinal));
		Assert.Empty(toProfiles);
	}
}
