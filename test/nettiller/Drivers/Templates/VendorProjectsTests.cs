// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests of the discovery of the vendor projects: which projects of a closure count as vendor projects, and that the closure is followed through the project files.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorProjectsTests
{
	private const string ROOT = "src/nettiller/Drivers";

	/// <summary>Verifies that the closure follows references through a project in between and finds each vendor project once, in the order of the vendor names.</summary>
	[Fact]
	public void InClosureOf_FollowsReferencesThroughOtherProjects_AndFindsEachVendorOnce()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("test/Start.csproj", "<Project><ItemGroup><ProjectReference Include=\"..\\" + ROOT.Replace('/', '\\') + "\\Umbrella.csproj\" /><ProjectReference Include=\"..\\" + ROOT.Replace('/', '\\') + "\\Zeta\\NetTiller.Drivers.Zeta.csproj\" /></ItemGroup></Project>");
		_ = directory.WriteText(ROOT + "/Umbrella.csproj", "<Project><ItemGroup><ProjectReference Include=\"Acme\\NetTiller.Drivers.Acme.csproj\" /><ProjectReference Include=\"Zeta\\NetTiller.Drivers.Zeta.csproj\" /></ItemGroup></Project>");
		_ = directory.WriteText(ROOT + "/Acme/NetTiller.Drivers.Acme.csproj", "<Project />");
		_ = directory.WriteText(ROOT + "/Zeta/NetTiller.Drivers.Zeta.csproj", "<Project><ItemGroup><ProjectReference Include=\"..\\Umbrella.csproj\" /></ItemGroup></Project>");

		// Act
		IReadOnlyList<VendorProject> vendors = VendorProjects.InClosureOf(Path.Combine(directory.FullPath, "test", "Start.csproj"), VendorFolderLayout.Combine(directory.FullPath, ROOT));

		// Assert
		Assert.Equal(["Acme", "Zeta"], vendors.Select(static vendor => vendor.Name));
		Assert.Equal(["NetTiller.Drivers.Acme", "NetTiller.Drivers.Zeta"], vendors.Select(static vendor => vendor.ProjectName));
		Assert.Equal(Path.Combine(directory.FullPath, "src", "nettiller", "Drivers", "Acme"), vendors[0].ProjectDirectory);
	}

	/// <summary>Verifies that the umbrella project, a project with two segments after the prefix, and a project outside the vendor root are not vendor projects.</summary>
	[Fact]
	public void InClosureOf_SkipsTheUmbrellaProjectLongerNamesAndProjectsOutsideTheRoot()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("test/Start.csproj", "<Project><ItemGroup><ProjectReference Include=\"..\\src\\nettiller\\Drivers\\NetTiller.Drivers.csproj\" /><ProjectReference Include=\"..\\src\\nettiller\\Drivers\\Acme\\NetTiller.Drivers.Acme.Extra.csproj\" /><ProjectReference Include=\"..\\src\\elsewhere\\NetTiller.Drivers.Other.csproj\" /></ItemGroup></Project>");
		_ = directory.WriteText(ROOT + "/NetTiller.Drivers.csproj", "<Project />");
		_ = directory.WriteText(ROOT + "/Acme/NetTiller.Drivers.Acme.Extra.csproj", "<Project />");
		_ = directory.WriteText("src/elsewhere/NetTiller.Drivers.Other.csproj", "<Project />");

		// Act
		IReadOnlyList<VendorProject> vendors = VendorProjects.InClosureOf(Path.Combine(directory.FullPath, "test", "Start.csproj"), VendorFolderLayout.Combine(directory.FullPath, ROOT));

		// Assert
		Assert.Empty(vendors);
	}

	/// <summary>Verifies that a reference to a project file that does not exist is an error, not a project that is skipped.</summary>
	[Fact]
	public void InClosureOf_AMissingProjectFile_Throws()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("test/Start.csproj", "<Project><ItemGroup><ProjectReference Include=\"Missing.csproj\" /></ItemGroup></Project>");

		// Act
		FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => VendorProjects.InClosureOf(Path.Combine(directory.FullPath, "test", "Start.csproj"), VendorFolderLayout.Combine(directory.FullPath, ROOT)));

		// Assert
		Assert.EndsWith("Missing.csproj", error.FileName, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the disk scan finds the vendor projects at any depth below the root in the order of the vendor names, and finds none for a root that does not exist.</summary>
	[Fact]
	public void OnDisk_FindsTheVendorProjectsBelowTheRoot()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText(ROOT + "/NetTiller.Drivers.csproj", "<Project />");
		_ = directory.WriteText(ROOT + "/Zeta/NetTiller.Drivers.Zeta.csproj", "<Project />");
		_ = directory.WriteText(ROOT + "/Acme/Nested/NetTiller.Drivers.Acme.csproj", "<Project />");

		// Act
		IReadOnlyList<VendorProject> found = VendorProjects.OnDisk(VendorFolderLayout.Combine(directory.FullPath, ROOT));
		IReadOnlyList<VendorProject> none = VendorProjects.OnDisk(VendorFolderLayout.Combine(directory.FullPath, "absent"));

		// Assert
		Assert.Equal(["Acme", "Zeta"], found.Select(static vendor => vendor.Name));
		Assert.Empty(none);
	}
}
