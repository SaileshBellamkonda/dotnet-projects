// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Builders;

public sealed class CommonDirectoryPathTest
{
	public static TheoryData<CommonDirectoryPath> CommonDirectoryPaths()
	{
		using FileStream fsprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Berth.fsproj"));
		using FileStream vbprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Berth.vbproj"));
		var theoryData = new TheoryData<CommonDirectoryPath>
		{
			CommonDirectoryPath.GetBinDirectory(),
			CommonDirectoryPath.GetGitDirectory(),
			CommonDirectoryPath.GetProjectDirectory(),
			CommonDirectoryPath.GetSolutionDirectory(),
			CommonDirectoryPath.GetCallerFileDirectory(),
			CommonDirectoryPath.GetProjectDirectory(fsprojFileStream.Name),
			CommonDirectoryPath.GetProjectDirectory(vbprojFileStream.Name)
		};
		return theoryData;
	}

	[Theory]
	[MemberData(nameof(CommonDirectoryPaths))]
	public void CommonDirectoryPathExists(CommonDirectoryPath commonDirectoryPath) => Assert.True(Directory.Exists(commonDirectoryPath.DirectoryPath));

	[Fact]
	public void CommonDirectoryPathNotExists()
	{
		string? callerFilePath = Path.GetPathRoot(Directory.GetCurrentDirectory());
		Assert.Throws<DirectoryNotFoundException>(() => CommonDirectoryPath.GetGitDirectory(callerFilePath!));
	}
}
