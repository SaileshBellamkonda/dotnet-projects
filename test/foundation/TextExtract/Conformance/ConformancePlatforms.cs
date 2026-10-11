// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Reads the platform file that decides which catalog entries and templates the bundle keeps (section 4 of docs/dev/textextract/converter-spec.md). The upstream fixtures that run
/// are those whose platform folder is one of the listed names: the bundle holds the templates of those platforms only. A line holds a platform name, optionally followed
/// by the marker <c>no-templates</c>; <c>#</c> starts a comment that runs to the end of the line, and blank lines are ignored.
/// </summary>
internal static class ConformancePlatforms
{
	private const char COMMENT_MARK = '#';

	private const string NO_TEMPLATES_MARKER = "no-templates";

	/// <summary>Reads the names of the listed platforms from the platform files of the repository: the shared platform file of the template engine and the one of each vendor folder.</summary>
	/// <returns>The names of all the files as a set, compared ordinally as the folder names of the fixtures are.</returns>
	/// <exception cref="InvalidDataException">A line of a file is neither blank, a comment, a name nor a name with the marker, or a file lists no platform.</exception>
	internal static HashSet<string> Names() => NamesOfFiles(ConformanceLocations.PlatformsFiles);

	/// <summary>Reads the names of the listed platforms from several platform files.</summary>
	/// <param name="files">The paths of the files.</param>
	/// <returns>The names of all the files as a set, compared ordinally.</returns>
	/// <exception cref="InvalidDataException">A line of a file is neither blank, a comment, a name nor a name with the marker, or a file lists no platform.</exception>
	internal static HashSet<string> NamesOfFiles(IEnumerable<string> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		HashSet<string> names = new(StringComparer.Ordinal);
		foreach (string file in files)
		{
			names.UnionWith(Names(File.ReadAllLines(file)));
		}

		return names;
	}

	/// <summary>Reads the names of the listed platforms from the lines of a platform file.</summary>
	/// <param name="lines">The lines of the file.</param>
	/// <returns>The names as a set, compared ordinally.</returns>
	/// <exception cref="InvalidDataException">A line is neither blank, a comment, a name nor a name with the marker, or the lines list no platform.</exception>
	internal static HashSet<string> Names(IEnumerable<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);

		HashSet<string> names = new(StringComparer.Ordinal);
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

			if (tokens.Length > 2 || (tokens.Length == 2 && !string.Equals(tokens[1], NO_TEMPLATES_MARKER, StringComparison.Ordinal)))
			{
				throw new InvalidDataException("Not a platform line: '" + rawLine + "'.");
			}

			names.Add(tokens[0]);
		}

		if (names.Count == 0)
		{
			throw new InvalidDataException("The platform file lists no platform.");
		}

		return names;
	}
}
