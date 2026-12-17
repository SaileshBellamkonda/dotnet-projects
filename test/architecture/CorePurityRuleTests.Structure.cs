// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CorePurityRuleTests
{
	/// <summary>
	/// Control: an empty root and a sibling folder that only shares the name prefix fail the scope check.
	/// </summary>
	[Fact]
	public void FindEmptyScanRoot_ShouldFailOnAnEmptyRootAndOnAFolderThatOnlyLooksLikeIt()
	{
		// Arrange / Act
		IReadOnlyList<SourceViolation> forCore = CorePurityRules.FindEmptyScanRoot(["src/nettiller/Core/A.cs"]);
		IReadOnlyList<SourceViolation> forNothing = CorePurityRules.FindEmptyScanRoot([]);
		IReadOnlyList<SourceViolation> forSibling = CorePurityRules.FindEmptyScanRoot(["src/nettiller/Profiles/A.cs", "src/nettiller/CoreX/A.cs"]);

		// Assert
		Assert.Empty(forCore);
		Assert.Equal("src/nettiller/Core", Assert.Single(forNothing).File);
		Assert.Equal("core-purity scope", forNothing[0].Rule);
		Assert.Single(forSibling);
	}

	/// <summary>
	/// Verifies that only the top-level and second-level folders are listed, in ordinal order, and nothing outside the scan
	/// root.
	/// </summary>
	[Fact]
	public void FindFolders_ShouldListTheTopAndSecondLevelFoldersOnly()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Core/Root.cs",
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Drivers/A.cs",
			"src/nettiller/Core/Drivers/Platforms/B.cs",
			"src/nettiller/Core/Drivers/Platforms/Deep/C.cs",
			"src/nettiller/Core/build/Project.props",
			"src/nettiller/Profiles/Elsewhere/D.cs",
		];

		// Act
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(paths);

		// Assert
		Assert.Equal(["Drivers", "Drivers/Platforms", "build"], folders);
	}

	/// <summary>
	/// Control: a folder that is not recorded fails, naming the folder and the check.
	/// </summary>
	[Fact]
	public void CheckFolders_ForANewFolder_ShouldFailNamingTheFolderAndTheCheck()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Engine", null, "The engine.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Drivers", "Engine", "Newcomer"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Newcomer", violation.File);
		Assert.Equal("core-purity folders", violation.Rule);
		Assert.Contains("own project", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded folder that no longer exists fails and asks to remove the entry.
	/// </summary>
	[Fact]
	public void CheckFolders_ForAFolderThatLeft_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Health", null, "The counters.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Drivers"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Health", violation.File);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the recorded folders, in any order, raise no finding.
	/// </summary>
	[Fact]
	public void CheckFolders_ForTheRecordedSet_ShouldPass()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Drivers", null, "The driver kernel."), new("Engine", null, "The engine.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(["Engine", "Drivers"], budget);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a package that is not recorded fails, naming the package and the project file.
	/// </summary>
	[Fact]
	public void CheckPackages_ForAnExtraPackage_ShouldFailNamingThePackageAndTheProject()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Microsoft.Extensions.Options", null, "Options."), new("Probe.Health", "a health project", "Checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(["Microsoft.Extensions.Options", "Probe.Health", "Probe.Extra"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(CorePurityRules.PROJECT_FILE, violation.File);
		Assert.Equal("core-purity packages", violation.Rule);
		Assert.Contains("'Probe.Extra'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded package that is no longer declared fails and asks to remove the entry; ids compare without case.
	/// </summary>
	[Fact]
	public void CheckPackages_ForAPackageThatLeft_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Microsoft.Extensions.Options", null, "Options."), new("Probe.Health", "a health project", "Checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(["microsoft.extensions.options"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'Probe.Health'", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that grant items are read with their property references removed and their lists expanded.
	/// </summary>
	[Fact]
	public void ReadGrants_ShouldStripTheAssemblyNameMacrosAndFindEveryGrant()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<InternalsVisibleTo Include="$(AssemblyNamePrefix)Probe.Tests$(AssemblyNameSuffix)" />
					<InternalsVisibleTo Include="Probe.Other;Probe.Third" />
					<PackageReference Include="Probe.Package" />
				</ItemGroup>
			</Project>
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.ReadGrants(project);

		// Assert
		Assert.Equal(["Probe.Tests", "Probe.Other", "Probe.Third"], grants);
	}

	/// <summary>
	/// Verifies that assembly-level grant attributes are found, qualified or not, with or without the suffix.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldFindGrantsMadeByAnAssemblyAttribute()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			using System.Runtime.CompilerServices;
			[assembly: InternalsVisibleTo("Probe.Tests")]
			[assembly: System.Runtime.CompilerServices.InternalsVisibleToAttribute("Probe.Other")]
			[assembly: CLSCompliant(true)]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Probe.Tests", "Probe.Other"], grants);
	}

	/// <summary>
	/// Verifies that a grant whose argument is not a literal is returned as its source text, so that no budget entry matches
	/// it.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldReturnTheSourceTextOfAnArgumentThatIsNotALiteral()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(Names.Tests)]
			[assembly: System.Runtime.CompilerServices.InternalsVisibleTo]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Names.Tests", string.Empty], grants);
	}

	/// <summary>
	/// Control: attributes with another target, no target or another name are not grants; several grants in one list are all
	/// found.
	/// </summary>
	[Fact]
	public void FindAssemblyGrants_ShouldIgnoreAttributesThatAreNotAssemblyLevelGrants()
	{
		// Arrange
		CSharpSourceFile file = Source(
			"""
			using System.Runtime.CompilerServices;
			[module: InternalsVisibleTo("Probe.Module")]
			[InternalsVisibleTo("Probe.NoTarget")]
			[assembly: global::InternalsVisibleTo("Probe.GlobalName")]
			[assembly: Other.InternalsVisibleToThing("Probe.Other")]
			[assembly: InternalsVisibleTo("Probe.First"), InternalsVisibleTo("Probe.Second")]
			[InternalsVisibleTo("Probe.OnAType")]
			public class A { }
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.FindAssemblyGrants([file]);

		// Assert
		Assert.Equal(["Probe.First", "Probe.Second"], grants);
	}

	/// <summary>
	/// Control: a grant written as an assembly attribute item is read like a grant item, so it cannot bypass the budget.
	/// </summary>
	[Fact]
	public void ReadGrants_ShouldFindGrantsMadeByAnAssemblyAttributeItem()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleTo">
						<_Parameter1>$(AssemblyNamePrefix)Probe.Item$(AssemblyNameSuffix)</_Parameter1>
					</AssemblyAttribute>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" _Parameter1="Probe.Attribute" />
					<AssemblyAttribute Include="System.CLSCompliantAttribute">
						<_Parameter1>true</_Parameter1>
					</AssemblyAttribute>
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" />
				</ItemGroup>
			</Project>
			""");

		// Act
		IReadOnlyList<string> grants = CorePurityRules.ReadGrants(project);

		// Assert
		Assert.Equal(["Probe.Item", "Probe.Attribute"], grants);
	}

	/// <summary>
	/// Control: a grant that is not recorded fails, naming the assembly.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAnExtraGrant_ShouldFailNamingTheAssembly()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Probe.Tests", null, "The tests of the core.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(["Probe.Tests", "Probe.Extra"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-purity grants", violation.Rule);
		Assert.Contains("'Probe.Extra'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the recorded grants hold nothing for the Acme test package, which extends the core through its public surface alone, and a grant that is seeded for it fails the budget, naming the assembly.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAGrantSeededToTheAcmeTestPackage_ShouldFailNamingTheAssembly()
	{
		// Arrange
		string[] recorded = [.. CorePurityAllowList.Grants.Select(static entry => entry.Name)];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants([.. recorded, "NetTiller.Acme.Tests"], CorePurityAllowList.Grants);

		// Assert
		Assert.DoesNotContain(recorded, static name => name.Contains("Acme", StringComparison.Ordinal));
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("core-purity grants", violation.Rule);
		Assert.Contains("'NetTiller.Acme.Tests'", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a recorded grant that is no longer made fails and asks to remove the entry.
	/// </summary>
	[Fact]
	public void CheckGrants_ForAGrantThatWasWithdrawn_ShouldFailAskingToRemoveTheEntry()
	{
		// Arrange
		PurityBudgetEntry[] budget = [new("Probe.Tests", null, "The tests of the core."), new("Probe.Profiles", "a public check", "Shared checks.")];

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(["Probe.Tests"], budget);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("'Probe.Profiles'", violation.Detail, StringComparison.Ordinal);
		Assert.Contains("remove the entry", violation.Detail, StringComparison.Ordinal);
	}
}
