// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Tests the repository root lookup of <see cref="RepositoryFiles"/> on temporary folders.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RepositoryFilesTests
{
	[Fact]
	public void FindRoot_BelowTheSolutionFile_ReturnsTheFolderThatHoldsIt()
	{
		DirectoryInfo root = Directory.CreateTempSubdirectory();
		try
		{
			File.WriteAllText(Path.Combine(root.FullName, "dotnet-projects.slnx"), string.Empty);
			DirectoryInfo start = root.CreateSubdirectory(Path.Combine("test", "bin"));

			Assert.Equal(root.FullName, RepositoryFiles.FindRoot(start.FullName));
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	[Fact]
	public void FindRoot_WithoutASolutionFileAbove_NamesTheFileAndTheStartFolder()
	{
		DirectoryInfo start = Directory.CreateTempSubdirectory();
		try
		{
			DirectoryNotFoundException error = Assert.Throws<DirectoryNotFoundException>(() => RepositoryFiles.FindRoot(start.FullName));

			Assert.Contains("dotnet-projects.slnx", error.Message, StringComparison.Ordinal);
			Assert.Contains(start.FullName, error.Message, StringComparison.Ordinal);
		}
		finally
		{
			start.Delete(recursive: true);
		}
	}
}
