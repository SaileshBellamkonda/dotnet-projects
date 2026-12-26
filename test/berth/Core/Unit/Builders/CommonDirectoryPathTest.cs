// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.IO;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Testing;

	using Xunit;

	public sealed class CommonDirectoryPathTest
	{
		public static TheoryData<CommonDirectoryPath> CommonDirectoryPaths()
		{
			using var fsprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Testcontainers.fsproj"));
			using var vbprojFileStream = File.Create(Path.Combine(TestSession.TempDirectoryPath, "Testcontainers.vbproj"));
			var theoryData = new TheoryData<CommonDirectoryPath>();
			theoryData.Add(CommonDirectoryPath.GetBinDirectory());
			theoryData.Add(CommonDirectoryPath.GetGitDirectory());
			theoryData.Add(CommonDirectoryPath.GetProjectDirectory());
			theoryData.Add(CommonDirectoryPath.GetSolutionDirectory());
			theoryData.Add(CommonDirectoryPath.GetCallerFileDirectory());
			theoryData.Add(CommonDirectoryPath.GetProjectDirectory(fsprojFileStream.Name));
			theoryData.Add(CommonDirectoryPath.GetProjectDirectory(vbprojFileStream.Name));
			return theoryData;
		}

		[Theory]
		[MemberData(nameof(CommonDirectoryPaths))]
		public void CommonDirectoryPathExists(CommonDirectoryPath commonDirectoryPath)
		{
			Assert.True(Directory.Exists(commonDirectoryPath.DirectoryPath));
		}

		[Fact]
		public void CommonDirectoryPathNotExists()
		{
			var callerFilePath = Path.GetPathRoot(Directory.GetCurrentDirectory());
			Assert.Throws<DirectoryNotFoundException>(() => CommonDirectoryPath.GetGitDirectory(callerFilePath!));
		}
	}
}
