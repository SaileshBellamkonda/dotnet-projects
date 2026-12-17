// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
	/// <summary>
	/// Verifies, on a temporary tree, which files the grants of a project come from: its project file, the props and targets files in its <c>build</c> folder and the C# sources of its own folder that are in the list of tracked files; a source of
	/// another project's folder, of a sibling folder that only starts like the project's folder, a source that is not tracked, a file of another kind and a build file of another project are not read. The names are read bare, without the
	/// assembly name prefix and suffix.
	/// </summary>
	/// <param name="holder">The repository-relative path of the one file that holds the grant, below the root of the temporary tree.</param>
	/// <param name="tracked">Whether the file is in the list of tracked files.</param>
	/// <param name="expected">The grant that the loader must find, or an empty string when it must find none.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/build/Project.props", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/build/Project.targets", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Grants.cs", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Detection/Deep/Grants.cs", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Grants.cs", false, "")]
	[InlineData("src/nettiller/Drivers/Acme/Notes.txt", true, "")]
	[InlineData("src/nettiller/Drivers/Beta/Grants.cs", true, "")]
	[InlineData("src/nettiller/Drivers/Beta/build/Project.props", true, "")]
	[InlineData("src/nettiller/Drivers/AcmeLike/Grants.cs", true, "")]
	[InlineData("src/nettiller/Core/Grants.cs", true, "")]
	public void LoadGrants_OnATemporaryTree_ReadsTheFilesOfTheProjectOnly(string holder, bool tracked, string expected)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(holder);
		ArgumentNullException.ThrowIfNull(expected);
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-grants-");

		try
		{
			const string PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			WriteFile(root, PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, holder, holder.EndsWith(".cs", StringComparison.Ordinal) || holder.EndsWith(".txt", StringComparison.Ordinal) ? SeenGrantSource() : SeenGrantDocument());
			string[] trackedPaths = tracked ? [PROJECT, holder] : [PROJECT];

			// Act
			IReadOnlyList<string> grants = VendorDriverRules.LoadGrants(root.FullName, NodeAt(PROJECT), trackedPaths);

			// Assert
			string[] expectedGrants = expected.Length == 0 ? [] : [expected];
			Assert.Equal(expectedGrants, grants);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the grants of a project are read in the order project file, build files, sources, from all three at once, and that the sources of a project that sits in a folder below it are left out.
	/// </summary>
	[Fact]
	public void LoadGrants_OnAProjectWithAllThreeSourcesAndANestedProject_ReadsEachOnceInOrder()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-grants-");

		try
		{
			const string PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			WriteFile(root, PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><InternalsVisibleTo Include=\"$(AssemblyNamePrefix)First.Tests$(AssemblyNameSuffix)\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.props", "<Project><ItemGroup><InternalsVisibleTo Include=\"Second.Tests\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.targets", "<Project><ItemGroup><InternalsVisibleTo Include=\"Third.Tests\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/Grants.cs", "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Fourth.Tests\")]\r\n");
			WriteFile(root, "src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.Sub.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, "src/nettiller/Drivers/Acme/Sub/Grants.cs", "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Nested.Tests\")]\r\n");
			string[] trackedPaths =
			[
				PROJECT,
				"src/nettiller/Drivers/Acme/Grants.cs",
				"src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.Sub.csproj",
				"src/nettiller/Drivers/Acme/Sub/Grants.cs",
			];

			// Act
			IReadOnlyList<string> grants = VendorDriverRules.LoadGrants(root.FullName, NodeAt(PROJECT), trackedPaths);

			// Assert
			Assert.Equal(["First.Tests", "Second.Tests", "Third.Tests", "Fourth.Tests"], grants);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the grants of a project come from its project items (an <c>InternalsVisibleTo</c> item and an <c>AssemblyAttribute</c> item), from the build files beside it and from the assembly attributes of its sources, in that order, and not
	/// from other attributes.
	/// </summary>
	[Fact]
	public void ReadGrants_OnItemsBuildFilesAndAttributes_ReadsAllThreeInOrder()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<InternalsVisibleTo Include="$(AssemblyNamePrefix)NetTiller.Drivers.Acme.Tests$(AssemblyNameSuffix)" />
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" _Parameter1="Item.Tests" />
					<AssemblyAttribute Include="System.CLSCompliantAttribute" _Parameter1="true" />
				</ItemGroup>
			</Project>
			""");
		XDocument build = XDocument.Parse("<Project><ItemGroup><InternalsVisibleTo Include=\"Build.Tests;Second.Tests\" /></ItemGroup></Project>");
		CSharpSourceFile source = CSharpSourceFile.Parse(
			"src/nettiller/Drivers/Acme/Grants.cs",
			"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Source.Tests\")]\r\n[assembly: System.CLSCompliant(true)]\r\nnamespace X;\r\ninternal static class S { }\r\n");

		// Act
		IReadOnlyList<string> grants = VendorDriverRules.ReadGrants(project, [build], [source]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme.Tests", "Item.Tests", "Build.Tests", "Second.Tests", "Source.Tests"], grants);
	}
}
