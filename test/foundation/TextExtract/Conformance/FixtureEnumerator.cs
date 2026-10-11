// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Discovers the fixtures in a tree according to section 11.1 of the TextExtract internals specification. A <c>.raw</c> file counts when a <c>.yml</c> of the same name lies
/// next to it and both are exactly two directory levels under the root. There are no other exclusions: the harness scripts at the
/// root and the <c>mocks</c> tree drop out only because they do not follow that layout.
/// </summary>
internal static class FixtureEnumerator
{
	private const string RAW_EXTENSION = ".raw";
	private const string EXPECTED_EXTENSION = ".yml";

	/// <summary>Lists every fixture under a tree, sorted ordinally by platform, then command directory, then name.</summary>
	/// <param name="root">The directory at the top of the fixture tree.</param>
	/// <returns>The fixtures that were found, in that sorted order.</returns>
	/// <exception cref="DirectoryNotFoundException"><paramref name="root"/> does not name an existing directory.</exception>
	internal static IReadOnlyList<ConformanceFixture> Enumerate(string root)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(root);
		if (!Directory.Exists(root))
		{
			throw new DirectoryNotFoundException("The fixture tree '" + root + "' does not exist.");
		}

		List<ConformanceFixture> fixtures = [];
		foreach (string platformDirectory in SortedNames(Directory.EnumerateDirectories(root)))
		{
			foreach (string commandDirectory in SortedNames(Directory.EnumerateDirectories(Path.Combine(root, platformDirectory))))
			{
				string directory = Path.Combine(root, platformDirectory, commandDirectory);
				foreach (string file in SortedNames(Directory.EnumerateFiles(directory)))
				{
					if (!file.EndsWith(RAW_EXTENSION, StringComparison.Ordinal) || file.Length == RAW_EXTENSION.Length)
					{
						continue;
					}

					string name = file[..^RAW_EXTENSION.Length];
					if (File.Exists(Path.Combine(directory, name + EXPECTED_EXTENSION)))
					{
						fixtures.Add(new ConformanceFixture(root, platformDirectory, commandDirectory, name));
					}
				}
			}
		}

		return fixtures;
	}

	/// <summary>Lists the fixtures under a tree whose platform folder is one of the given platform names, in the order of <see cref="Enumerate(string)"/>.</summary>
	/// <param name="root">The directory at the top of the fixture tree.</param>
	/// <param name="platforms">The platform names; a fixture stays when the name of its first directory is one of them exactly. The folder decides, not whether the catalog has an entry for the platform.</param>
	/// <returns>The fixtures of those folders, in sorted order.</returns>
	/// <exception cref="DirectoryNotFoundException"><paramref name="root"/> does not name an existing directory.</exception>
	internal static IReadOnlyList<ConformanceFixture> Enumerate(string root, IReadOnlySet<string> platforms)
	{
		ArgumentNullException.ThrowIfNull(platforms);

		return [.. Enumerate(root).Where(fixture => platforms.Contains(fixture.Platform))];
	}

	private static List<string> SortedNames(IEnumerable<string> paths)
	{
		List<string> names = [.. paths.Select(static path => Path.GetFileName(path))];
		names.Sort(StringComparer.Ordinal);
		return names;
	}
}
