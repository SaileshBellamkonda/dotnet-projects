// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// The committed bundle folders that the test project bakes into its assembly: one value, the full paths of the folders joined with semicolons (with one
/// folder, that path). The tests that check every committed bundle read the folders here, and the tests that compare the output of one platform file with
/// its bundle pick the folder that lies beside that file.
/// </summary>
internal static class BundleFolders
{
	/// <summary>The key of the assembly metadata that holds the folders.</summary>
	internal const string KEY = "TextExtractBundleDirectory";

	/// <summary>Reads the committed bundle folders from the assembly metadata of the test project.</summary>
	/// <returns>The full paths of the folders, in the order of the project file.</returns>
	internal static IReadOnlyList<string> Committed()
	{
		AssemblyMetadataAttribute? attribute = typeof(BundleFolders).Assembly
			.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(static candidate => candidate.Key == KEY);
		Assert.NotNull(attribute);
		Assert.False(string.IsNullOrEmpty(attribute.Value), $"The assembly metadata '{KEY}' is empty.");
		IReadOnlyList<string> folders = [.. Split(attribute.Value).Select(static folder => RepositoryPaths.Rebase(typeof(BundleFolders).Assembly, folder))];
		Assert.All(folders, static folder => Assert.True(Directory.Exists(folder), $"The bundle directory '{folder}' does not exist."));
		return folders;
	}

	/// <summary>Splits the baked value at the semicolons.</summary>
	/// <param name="baked">The baked value.</param>
	/// <returns>The folders in order, trimmed and without empty entries.</returns>
	/// <exception cref="InvalidOperationException">The value names no folder.</exception>
	internal static IReadOnlyList<string> Split(string baked)
	{
		ArgumentNullException.ThrowIfNull(baked);
		string[] folders = baked.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (folders.Length == 0)
		{
			throw new InvalidOperationException($"The assembly metadata '{KEY}' names no folder.");
		}

		return folders;
	}

	/// <summary>Picks the bundle folder that lies beside a platform file: the one whose parent folder is the folder of the file.</summary>
	/// <param name="folders">The committed bundle folders.</param>
	/// <param name="platformsFile">The path of the platform file.</param>
	/// <returns>The folder.</returns>
	/// <exception cref="InvalidOperationException">No folder, or more than one, lies beside the file.</exception>
	internal static string BesidePlatformsFile(IReadOnlyList<string> folders, string platformsFile)
	{
		ArgumentNullException.ThrowIfNull(folders);
		ArgumentException.ThrowIfNullOrWhiteSpace(platformsFile);
		string parent = Path.GetDirectoryName(platformsFile) ?? string.Empty;
		string[] beside = [.. folders.Where(folder => string.Equals(Path.GetDirectoryName(folder), parent, StringComparison.Ordinal))];
		if (beside.Length != 1)
		{
			throw new InvalidOperationException($"Exactly one bundle folder must lie beside the platform file '{platformsFile}', found {beside.Length} of {folders.Count} folders.");
		}

		return beside[0];
	}
}
