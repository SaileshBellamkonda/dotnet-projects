// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.RegularExpressions;

using GoldBull.Apps.Cli.TextExtract.Import;
using GoldBull.TextExtract.Reading;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Decides which entries of a converted catalog stay when the platform file of <c>--platforms</c> is given, and writes the
/// catalog text that holds them.
/// </summary>
/// <remarks>
/// <para>
/// An entry stays when its platform pattern matches the whole of at least one listed platform name. The match is the one the
/// catalog's own lookup makes: the pattern is wrapped as <c>\A(?:pattern)\z</c> and built by the engine's regex factory (the
/// ordinary backtracking engine, case-sensitive, with the match timeout of the catalog options), so a platform name keeps an
/// entry exactly when the lookup of that platform would reach it. A listed name that matches no entry is a problem unless it
/// carries the <c>no-templates</c> marker, and a marked name that matches an entry is a problem as well.
/// </para>
/// <para>
/// The catalog text keeps every comment line and the entries that stay, in their order. A blank line is kept as it is, except
/// that the blank lines around entries that were removed shrink to one blank line, and the blank lines that would end the
/// catalog are dropped, so that removing the entries of a platform leaves no run of blank lines behind. The change notice stays
/// four comment lines and a blank line: its second line, which says what was changed, gets a clause that says that the entries
/// of the other platforms were removed.
/// </para>
/// </remarks>
internal static class PlatformFilter
{
	private const string WRAP_PREFIX = @"\A(?:";

	private const string WRAP_SUFFIX = @")\z";

	/// <summary>
	/// Matches the listed platforms against the entries of a catalog.
	/// </summary>
	/// <param name="entries">The entries of the converted catalog, in catalog order.</param>
	/// <param name="platforms">The listed platforms, in the order of the platform file.</param>
	/// <param name="matchTimeout">The match timeout of the catalog options.</param>
	/// <returns>The entries that stay, the entries that do not, and the problems of the platform file.</returns>
	internal static PlatformSelection Select(IReadOnlyList<CatalogEntry> entries, IReadOnlyList<PlatformEntry> platforms, TimeSpan matchTimeout)
	{
		ArgumentNullException.ThrowIfNull(entries);
		ArgumentNullException.ThrowIfNull(platforms);

		Dictionary<string, Regex> regexes = new(StringComparer.Ordinal);
		bool[] kept = new bool[entries.Count];
		List<PlatformProblem> problems = [];

		foreach (PlatformEntry platform in platforms)
		{
			CatalogEntry? firstMatch = null;
			bool timedOut = false;

			for (int i = 0; i < entries.Count; i++)
			{
				CatalogEntry entry = entries[i];
				if (!regexes.TryGetValue(entry.PlatformPattern, out Regex? regex))
				{
					// The wrapper is the one the catalog reader puts around a platform pattern (CatalogReader.ReadEntry).
					regex = RegexFactory.Create(WRAP_PREFIX + entry.PlatformPattern + WRAP_SUFFIX, matchTimeout);
					regexes.Add(entry.PlatformPattern, regex);
				}

				bool matches;
				try
				{
					matches = regex.IsMatch(platform.Name);
				}
				catch (RegexMatchTimeoutException)
				{
					problems.Add(Problem(platform, "matching the platform '" + platform.Name + "' against the platform pattern '" + DiagnosticText.Cut(entry.PlatformPattern) + "' took too long."));
					timedOut = true;
					break;
				}

				if (matches)
				{
					kept[i] = true;
					firstMatch ??= entry;
				}
			}

			if (timedOut)
			{
				continue;
			}

			if (firstMatch is null && !platform.NoTemplates)
			{
				problems.Add(Problem(
					platform,
					"no index entry matches the platform '" + platform.Name + "'; add the marker " + PlatformFileReader.NO_TEMPLATES_MARKER + " if it has none on purpose."));
			}
			else if (firstMatch is not null && platform.NoTemplates)
			{
				problems.Add(Problem(
					platform,
					"the platform '" + platform.Name + "' is marked " + PlatformFileReader.NO_TEMPLATES_MARKER
						+ ", but the index has an entry for it (platform pattern '" + DiagnosticText.Cut(firstMatch.PlatformPattern) + "')."));
			}
		}

		List<CatalogEntry> keptEntries = [];
		List<CatalogEntry> droppedEntries = [];
		for (int i = 0; i < entries.Count; i++)
		{
			(kept[i] ? keptEntries : droppedEntries).Add(entries[i]);
		}

		return new PlatformSelection { KeptEntries = keptEntries, DroppedEntries = droppedEntries, Problems = problems };
	}

	/// <summary>
	/// Writes the catalog text without the entries that do not stay, and extends the second line of the change notice to say so.
	/// </summary>
	/// <param name="catalogText">The converted catalog text, whose lines the entries refer to.</param>
	/// <param name="droppedEntries">The entries to remove.</param>
	/// <param name="platformFileName">The name of the platform file, without its directory.</param>
	/// <returns>The text of the filtered catalog, whose notice says that entries were removed.</returns>
	internal static string FilterCatalog(string catalogText, IReadOnlyList<CatalogEntry> droppedEntries, string platformFileName)
	{
		ArgumentNullException.ThrowIfNull(catalogText);
		ArgumentNullException.ThrowIfNull(droppedEntries);
		ArgumentNullException.ThrowIfNull(platformFileName);

		HashSet<int> droppedLines = [.. droppedEntries.Select(static entry => entry.Line)];
		string[] lines = catalogText.Split('\n');
		int count = catalogText.EndsWith('\n') ? lines.Length - 1 : lines.Length;

		StringBuilder output = new(catalogText.Length);
		int blanks = 0;
		bool removedInGap = false;
		bool noticeExtended = false;

		for (int i = 0; i < count; i++)
		{
			string line = lines[i];
			if (line.Length == 0)
			{
				blanks++;
				continue;
			}

			if (droppedLines.Contains(i + 1))
			{
				removedInGap = true;
				continue;
			}

			AppendGap(output, blanks, removedInGap);
			blanks = 0;
			removedInGap = false;

			if (!noticeExtended && line.StartsWith(LegacyNotice.CHANGED_LINE_START, StringComparison.Ordinal) && line.EndsWith(LegacyNotice.OTHERWISE_UNMODIFIED, StringComparison.Ordinal))
			{
				line = line[..^LegacyNotice.OTHERWISE_UNMODIFIED.Length] + RemovalClause(platformFileName) + LegacyNotice.OTHERWISE_UNMODIFIED;
				noticeExtended = true;
			}

			output.Append(line).Append('\n');
		}

		if (!removedInGap)
		{
			AppendGap(output, blanks, removedInGap);
		}

		return output.ToString();
	}

	/// <summary>
	/// Builds the clause that the second line of the change notice of a filtered catalog gets before its closing
	/// <c>; otherwise unmodified.</c>.
	/// </summary>
	/// <param name="platformFileName">The name of the platform file, without its directory.</param>
	/// <returns>The clause, which starts with a semicolon.</returns>
	internal static string RemovalClause(string platformFileName)
	{
		ArgumentNullException.ThrowIfNull(platformFileName);

		return "; the entries of platforms not listed in " + platformFileName + " were removed";
	}

	private static void AppendGap(StringBuilder output, int blanks, bool removedInGap)
	{
		int count = removedInGap ? Math.Min(blanks, 1) : blanks;
		output.Append('\n', count);
	}

	private static PlatformProblem Problem(PlatformEntry platform, string message)
	{
		return new PlatformProblem { LineNumber = platform.LineNumber, Message = message };
	}
}
