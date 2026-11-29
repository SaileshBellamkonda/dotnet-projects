// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Pins that <see cref="ProjectReferenceGraph.IsInExcludedDirectory"/> judges only the part of a path below the
/// repository root.
/// </summary>
/// <remarks>
/// <para>
/// A check over the absolute path would drop every project of a checkout that lives below a folder named <c>bin</c>,
/// <c>obj</c> or <c>node_modules</c>, and every rule over the graph would then pass without checking anything.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProjectReferenceGraphExclusionTests
{
	/// <summary>
	/// Verifies that an excluded folder name above the repository root excludes nothing inside the repository.
	/// </summary>
	/// <param name="folderAboveRoot">The excluded folder name the repository sits below.</param>
	[Theory]
	[InlineData("bin")]
	[InlineData("obj")]
	[InlineData("node_modules")]
	public void RepositoryBelowAnExcludedFolderName_ShouldNotExcludeItsProjects(string folderAboveRoot)
	{
		// Arrange
		string repositoryRoot = Path.Combine(Path.DirectorySeparatorChar.ToString(), "work", folderAboveRoot, "repo");
		string projectFile = Path.Combine(repositoryRoot, "src", "a", "A.csproj");

		// Act
		bool excluded = ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, projectFile);

		// Assert
		Assert.False(excluded);
	}

	/// <summary>
	/// Verifies that an excluded folder inside the repository is still excluded.
	/// </summary>
	/// <param name="folderInsideRoot">The excluded folder name below the repository root.</param>
	[Theory]
	[InlineData("bin")]
	[InlineData("obj")]
	[InlineData("node_modules")]
	public void ExcludedFolderInsideTheRepository_ShouldBeExcluded(string folderInsideRoot)
	{
		// Arrange
		string repositoryRoot = Path.Combine(Path.DirectorySeparatorChar.ToString(), "work", "bin", "repo");
		string projectFile = Path.Combine(repositoryRoot, "src", "a", folderInsideRoot, "A.csproj");

		// Act
		bool excluded = ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, projectFile);

		// Assert
		Assert.True(excluded);
	}
}
