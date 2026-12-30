// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Collection;

/// <summary>
/// The reader of the committed bundle folders that the test project bakes: the value is split at the semicolons, every listed folder is read, and the
/// folder that a platform file belongs to is the one beside it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleFoldersTests
{
	/// <summary>The baked value of one or several folders is split at the semicolons, in order, without blanks around an entry and without empty entries.</summary>
	/// <param name="baked">The baked value.</param>
	/// <param name="expected">The expected folders, joined with a vertical bar.</param>
	[Theory]
	[InlineData("/one", "/one")]
	[InlineData("/one;/two", "/one|/two")]
	[InlineData(" /one ; /two ", "/one|/two")]
	[InlineData("/one;;/two;", "/one|/two")]
	[InlineData("/one;/two;/three", "/one|/two|/three")]
	public void Split_BakedValue_GivesTheFoldersInOrder(string baked, string expected)
	{
		// Arrange & Act
		IReadOnlyList<string> folders = BundleFolders.Split(baked);

		// Assert
		Assert.Equal(expected, string.Join('|', folders));
	}

	/// <summary>A baked value without a folder is an error, because the checks over the committed bundles would run over nothing.</summary>
	/// <param name="baked">The baked value.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData(";")]
	[InlineData(" ; ")]
	public void Split_ValueWithoutAFolder_Throws(string baked)
	{
		// Arrange & Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BundleFolders.Split(baked));

		// Assert
		Assert.Contains("names no folder", error.Message, StringComparison.Ordinal);
	}

	/// <summary>The folders that the test project bakes exist: the folder of each vendor package that has templates, and no folder of the template engine, which holds none.</summary>
	[Fact]
	public void Committed_FoldersOfTheTestProject_AreReadAndExist()
	{
		// Arrange & Act
		IReadOnlyList<string> folders = BundleFolders.Committed();

		// Assert
		Assert.NotEmpty(folders);
		Assert.All(folders, static folder => Assert.True(Directory.Exists(folder)));
	}

	/// <summary>Of two folders the one beside the platform file is picked, whichever position it has in the list.</summary>
	[Fact]
	public void BesidePlatformsFile_TwoFolders_PicksTheOneBesideTheFile()
	{
		// Arrange
		string[] folders = [Path.Combine("root", "one", "templates"), Path.Combine("root", "two", "templates")];

		// Act
		string first = BundleFolders.BesidePlatformsFile(folders, Path.Combine("root", "one", "bundle-platforms.txt"));
		string second = BundleFolders.BesidePlatformsFile(folders, Path.Combine("root", "two", "bundle-platforms.txt"));

		// Assert
		Assert.Equal(Path.Combine("root", "one", "templates"), first);
		Assert.Equal(Path.Combine("root", "two", "templates"), second);
	}

	/// <summary>
	/// The platform file of the repository that the test project bakes is the shared platform file of the template engine, which holds no template: none of the committed folders lies beside it, the nine folders are those of the vendor packages,
	/// and the platform file of each vendor lies inside its folder, so a vendor folder is never the folder that a comparison with the shared platform file runs against.
	/// </summary>
	[Fact]
	public void BesidePlatformsFile_RealPlatformFileAndCommittedFolders_FindsNoFolderBesideTheSharedFile()
	{
		// Arrange
		string platformsFile = RepositoryPaths.Rebase(
			typeof(BundleFoldersTests).Assembly,
			typeof(BundleFoldersTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(static attribute => attribute.Key == "BundlePlatformsFile").Value!);
		IReadOnlyList<string> folders = BundleFolders.Committed();

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => BundleFolders.BesidePlatformsFile(folders, platformsFile));

		// Assert
		Assert.True(File.Exists(platformsFile), $"The platform file '{platformsFile}' does not exist.");
		Assert.Contains("found 0 of 9 folders", error.Message, StringComparison.Ordinal);
		Assert.Equal(9, folders.Count);
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/MikroTik/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/PaloAlto/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Juniper/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Fortinet/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Huawei/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Linux/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Vyos/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Arista/templates", StringComparison.Ordinal));
		Assert.Contains(folders, static folder => folder.Replace('\\', '/').EndsWith("/Drivers/Cisco/templates", StringComparison.Ordinal));
		Assert.All(folders, static folder => Assert.True(File.Exists(Path.Combine(folder, "bundle-platforms.txt")), $"The folder '{folder}' holds no platform file."));
	}

	/// <summary>A platform file with no folder beside it, or with two, is an error: the comparison would otherwise run against a folder that does not belong to the file.</summary>
	[Fact]
	public void BesidePlatformsFile_NoFolderOrTwoFoldersBesideTheFile_Throws()
	{
		// Arrange
		string[] folders = [Path.Combine("root", "one", "templates"), Path.Combine("root", "one", "other"), Path.Combine("root", "two", "templates")];

		// Act
		InvalidOperationException none = Assert.Throws<InvalidOperationException>(() => BundleFolders.BesidePlatformsFile(folders, Path.Combine("root", "three", "bundle-platforms.txt")));
		InvalidOperationException several = Assert.Throws<InvalidOperationException>(() => BundleFolders.BesidePlatformsFile(folders, Path.Combine("root", "one", "bundle-platforms.txt")));

		// Assert
		Assert.Contains("found 0 of 3 folders", none.Message, StringComparison.Ordinal);
		Assert.Contains("found 2 of 3 folders", several.Message, StringComparison.Ordinal);
	}
}
