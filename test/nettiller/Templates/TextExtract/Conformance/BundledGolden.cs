// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Reads the golden dump of the templates of the vendor packs that the engine tests commit, only as far as the public surface of the engine reaches: the header line of each section and the lines that count things. The engine tests
/// own the files (one for each vendor) and the full comparison; this reader lets the tests of the adapter hold the templates that ship in the packs of the vendors to the same data. The folder of the files is found by walking up from the folder of
/// the test binaries to the solution file, as the engine tests do, because the project file of this test project does not carry it.
/// </summary>
internal static class BundledGolden
{
	private const string SOLUTION_FILE = "dotnet-projects.slnx";
	private const string GOLDEN_DIRECTORY = "test/foundation/TextExtract/Conformance/Golden";
	private const string GOLDEN_FILE_PATTERN = "bundled-templates.*.golden.txt";
	private const string SECTION_PREFIX = "template ";
	private const string RESULT_LINE = "  result: succeeded";

	// The counting lines at the depth of a section; the lines of the fields, states and rules inside it are indented deeper, so each prefix matches one line.
	private static readonly string[] _countedLines = ["  fields: ", "  states: ", "  rules: ", "  backtracking-rules: ", "  diagnostics: "];

	/// <summary>Reads the summary of every section of every golden file, file by file in ordinal order of the file names and in the order of the sections within a file.</summary>
	/// <returns>One summary per template.</returns>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	/// <exception cref="FileNotFoundException">There is no golden file.</exception>
	internal static IReadOnlyList<GoldenTemplateSummary> Read()
	{
		string directory = Path.Combine(FindRepositoryRoot(), GOLDEN_DIRECTORY.Replace('/', Path.DirectorySeparatorChar));
		string[] files = Directory.Exists(directory) ? [.. Directory.EnumerateFiles(directory, GOLDEN_FILE_PATTERN).Order(StringComparer.Ordinal)] : [];
		if (files.Length == 0)
		{
			throw new FileNotFoundException("There is no golden file " + GOLDEN_FILE_PATTERN + " in '" + directory + "'.");
		}

		List<GoldenTemplateSummary> summaries = [];
		foreach (string file in files)
		{
			ReadFile(Utf8Text.ReadAllText(file), summaries);
		}

		return summaries;
	}

	private static void ReadFile(string text, List<GoldenTemplateSummary> summaries)
	{
		string? name = null;
		bool succeeded = false;
		int[] counts = new int[_countedLines.Length];
		foreach (string raw in text.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			if (line.StartsWith(SECTION_PREFIX, StringComparison.Ordinal))
			{
				AddSummary(summaries, name, succeeded, counts);
				name = line[SECTION_PREFIX.Length..];
				succeeded = false;
				Array.Clear(counts);
			}
			else if (name is not null)
			{
				succeeded |= string.Equals(line, RESULT_LINE, StringComparison.Ordinal);
				for (int index = 0; index < _countedLines.Length; index++)
				{
					if (line.StartsWith(_countedLines[index], StringComparison.Ordinal))
					{
						counts[index] = int.Parse(line.AsSpan(_countedLines[index].Length), NumberStyles.None, CultureInfo.InvariantCulture);
					}
				}
			}
		}

		AddSummary(summaries, name, succeeded, counts);
	}

	private static void AddSummary(List<GoldenTemplateSummary> summaries, string? name, bool succeeded, int[] counts)
	{
		if (name is not null)
		{
			summaries.Add(new GoldenTemplateSummary(name, succeeded, counts[0], counts[1], counts[2], counts[3], counts[4]));
		}
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The solution file '" + SOLUTION_FILE + "' was not found above the test binaries.");
	}
}
