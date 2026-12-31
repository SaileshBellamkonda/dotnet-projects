// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Where the conformance tests find their data: the converted bundle, the curated fixtures and the platform file, whose absolute paths the test
/// project bakes into the assembly, and the full fixture tree, which the environment variable <c>NTC_TEMPLATES_TESTS_DIR</c> names.
/// </summary>
internal static class ConformanceLocations
{
	/// <summary>The name of the environment variable that names the <c>tests</c> directory of the full fixture tree.</summary>
	internal const string UPSTREAM_VARIABLE = "NTC_TEMPLATES_TESTS_DIR";

	/// <summary>The reason given when a test that needs the full fixture tree is skipped.</summary>
	internal const string UPSTREAM_SKIP_REASON = "The environment variable NTC_TEMPLATES_TESTS_DIR is not set; it names the tests directory of the full fixture tree.";

	private const string BUNDLE_KEY = "TextExtractBundleDirectory";
	private const string CURATED_KEY = "CuratedFixturesDirectory";
	private const string PLATFORMS_KEY = "BundlePlatformsFile";

	/// <summary>
	/// Gets the directories of the converted bundles (section 4 of docs/dev/textextract/converter-spec.md), one for each folder of vendored templates that the test
	/// project lists, in the order it lists them. The project bakes them as one value, the full paths joined with semicolons; with one folder the value is that path.
	/// </summary>
	internal static IReadOnlyList<string> BundleDirectories { get; } = SplitDirectories(ReadMetadata(BUNDLE_KEY));

	/// <summary>Gets the root of the curated fixture tree that the repository keeps (section 11.1).</summary>
	internal static string CuratedFixturesDirectory { get; } = ReadMetadata(CURATED_KEY);

	/// <summary>
	/// Gets the paths of the platform files that list the platforms whose templates the bundles keep (section 4 of docs/dev/textextract/converter-spec.md), the shared platform file of the template engine and one for the folder of each vendor. The project bakes them as one
	/// value, the full paths joined with semicolons; with one file the value is that path.
	/// </summary>
	internal static IReadOnlyList<string> PlatformsFiles { get; } = SplitFiles(ReadMetadata(PLATFORMS_KEY));

	/// <summary>Gets the root of the full fixture tree, or <see langword="null"/> when the environment variable is not set.</summary>
	internal static string? UpstreamFixturesDirectory
	{
		get
		{
			string? configured = Environment.GetEnvironmentVariable(UPSTREAM_VARIABLE);
			string? directory;
			if (string.IsNullOrWhiteSpace(configured))
			{
				directory = null;
			}
			else
			{
				directory = configured;
			}

			return directory;
		}
	}

	/// <summary>Splits the baked value of the bundle directories at the semicolons.</summary>
	/// <param name="baked">The value, the full paths of the directories joined with semicolons.</param>
	/// <returns>The directories in order, trimmed and without empty entries.</returns>
	/// <exception cref="InvalidOperationException">The value names no directory.</exception>
	internal static IReadOnlyList<string> SplitDirectories(string baked)
	{
		ArgumentNullException.ThrowIfNull(baked);
		string[] directories = baked.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (directories.Length == 0)
		{
			throw new InvalidOperationException("The assembly metadata '" + BUNDLE_KEY + "' names no directory.");
		}

		return directories;
	}

	/// <summary>Splits the baked value of the platform files at the semicolons.</summary>
	/// <param name="baked">The value, the full paths of the files joined with semicolons.</param>
	/// <returns>The files in order, trimmed and without empty entries.</returns>
	/// <exception cref="InvalidOperationException">The value names no file.</exception>
	internal static IReadOnlyList<string> SplitFiles(string baked)
	{
		ArgumentNullException.ThrowIfNull(baked);
		string[] files = baked.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (files.Length == 0)
		{
			throw new InvalidOperationException("The assembly metadata '" + PLATFORMS_KEY + "' names no file.");
		}

		return files;
	}

	private static string ReadMetadata(string key)
	{
		foreach (AssemblyMetadataAttribute attribute in typeof(ConformanceLocations).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
		{
			if (string.Equals(attribute.Key, key, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(attribute.Value))
			{
				// A list is split by the caller, so each of its paths is moved by itself here.
				return string.Join(';', attribute.Value.Split(';').Select(static path => RepositoryPaths.Rebase(typeof(ConformanceLocations).Assembly, path)));
			}
		}

		throw new InvalidOperationException("The test assembly declares no AssemblyMetadata attribute '" + key + "'.");
	}
}
