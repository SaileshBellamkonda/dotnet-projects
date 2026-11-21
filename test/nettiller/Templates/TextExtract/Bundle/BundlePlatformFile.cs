// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Reads the platform file that decides which catalog rows and templates the bundle keeps, as the test project copies it next to the test assembly. A line holds a platform name, optionally followed by the marker
/// <c>no-templates</c>; <c>#</c> starts a comment that runs to the end of the line, and blank lines are ignored.
/// </summary>
internal static class BundlePlatformFile
{
	/// <summary>The name of the platform file.</summary>
	internal const string FILE_NAME = "bundle-platforms.txt";

	/// <summary>The marker that follows a platform name to say that the bundle has no template for that platform on purpose.</summary>
	internal const string NO_TEMPLATES_MARKER = "no-templates";

	private const char COMMENT_MARK = '#';

	/// <summary>Reads the platforms of the file in the order of the file.</summary>
	/// <returns>The listed platforms.</returns>
	internal static IReadOnlyList<ListedPlatform> Read()
	{
		string path = Path.Combine(AppContext.BaseDirectory, FILE_NAME);
		Assert.True(File.Exists(path), "The test output holds no copy of the platform file '" + FILE_NAME + "'.");

		return Parse(File.ReadAllLines(path));
	}

	/// <summary>Reads the platforms from the lines of a platform file, in the order of the lines.</summary>
	/// <param name="lines">The lines of the file, without their line breaks.</param>
	/// <returns>The listed platforms.</returns>
	internal static IReadOnlyList<ListedPlatform> Parse(IEnumerable<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);

		List<ListedPlatform> platforms = [];
		foreach (string rawLine in lines)
		{
			string line = rawLine;
			int comment = line.IndexOf(COMMENT_MARK, StringComparison.Ordinal);
			if (comment >= 0)
			{
				line = line[..comment];
			}

			string[] tokens = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
			if (tokens.Length == 0)
			{
				continue;
			}

			Assert.True(tokens.Length <= 2 && (tokens.Length == 1 || string.Equals(tokens[1], NO_TEMPLATES_MARKER, StringComparison.Ordinal)), "Not a platform line: '" + rawLine + "'.");
			platforms.Add(new ListedPlatform(tokens[0], tokens.Length == 2));
		}

		return platforms;
	}

	/// <summary>Reads the names of the listed platforms.</summary>
	/// <returns>The names as a set; the comparison is ordinal, as the folder names of the fixtures are compared.</returns>
	internal static HashSet<string> Names() => [.. Read().Select(static platform => platform.Name)];
}
