// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Builders;

public sealed class CommonDirectoryPathTest
{
	public static TheoryData<string, string> CommonDirectoryPaths()
	{
		using FileStream fsprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Berth.fsproj"));
		using FileStream vbprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Berth.vbproj"));
		TheoryData<string, string> theoryData =
		[
			new("bin", CommonDirectoryPath.GetBinDirectory().DirectoryPath),
			new("git", CommonDirectoryPath.GetGitDirectory().DirectoryPath),
			new("project", CommonDirectoryPath.GetProjectDirectory().DirectoryPath),
			new("solution", CommonDirectoryPath.GetSolutionDirectory().DirectoryPath),
			new("caller file", CommonDirectoryPath.GetCallerFileDirectory().DirectoryPath),
			new("fsproj", CommonDirectoryPath.GetProjectDirectory(fsprojFileStream.Name).DirectoryPath),
			new("vbproj", CommonDirectoryPath.GetProjectDirectory(vbprojFileStream.Name).DirectoryPath)
		];
		return theoryData;
	}

	[Theory]
	[MemberData(nameof(CommonDirectoryPaths))]
	public void CommonDirectoryPathExists(string lookup, string directoryPath) => Assert.True(Directory.Exists(directoryPath), lookup);

	[Fact]
	public void CommonDirectoryPathNotExists()
	{
		string? callerFilePath = Path.GetPathRoot(Directory.GetCurrentDirectory());
		Assert.Throws<DirectoryNotFoundException>(() => CommonDirectoryPath.GetGitDirectory(callerFilePath!));
	}
}
