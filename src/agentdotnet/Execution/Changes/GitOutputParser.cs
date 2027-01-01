// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Reads the NUL separated output of <c>git status --porcelain=v2</c> and <c>git diff --name-status</c>.
/// </summary>
/// <remarks>
/// The returned paths are the ones git writes: relative to the work tree root, with <c>/</c> as the separator. Object
/// ids are skipped by position, so their length does not matter.
/// </remarks>
internal static class GitOutputParser
{
	public static IEnumerable<ChangedFile> ParseStatus(string output)
	{
		string[] records = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
		for (int index = 0; index < records.Length; index++)
		{
			string record = records[index];
			switch (record[0])
			{
				case '1':
					{
						string[] fields = Fields(record, 9);
						yield return new ChangedFile(fields[8], Kind(fields[1]));
						break;
					}

				case '2':
					{
						string[] fields = Fields(record, 10);
						string previous = Next(records, ref index);
						yield return Renamed(fields[1], fields[8], fields[9], previous);
						break;
					}

				case 'u':
					yield return new ChangedFile(Fields(record, 11)[10], ChangeKind.Modified);
					break;

				case '?':
					yield return new ChangedFile(Fields(record, 2)[1], ChangeKind.Untracked);
					break;

				default:
					throw new FormatException($"Unexpected record of git status: '{record}'.");
			}
		}
	}

	public static IEnumerable<ChangedFile> ParseDiff(string output)
	{
		string[] records = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
		for (int index = 0; index < records.Length; index++)
		{
			char status = records[index][0];
			string path = Next(records, ref index);
			yield return status switch
			{
				'R' => new ChangedFile(Next(records, ref index), ChangeKind.Renamed, path),
				'C' => new ChangedFile(Next(records, ref index), ChangeKind.Added),
				'A' => new ChangedFile(path, ChangeKind.Added),
				'D' => new ChangedFile(path, ChangeKind.Deleted),
				_ => new ChangedFile(path, ChangeKind.Modified),
			};
		}
	}

	private static ChangedFile Renamed(string states, string score, string path, string previous)
	{
		if (score.StartsWith('C'))
		{
			return new ChangedFile(path, ChangeKind.Added);
		}

		// Renamed and then removed: what is left of the change is the old file being gone.
		return states[1] == 'D'
			? new ChangedFile(previous, ChangeKind.Deleted)
			: new ChangedFile(path, ChangeKind.Renamed, previous);
	}

	private static ChangeKind Kind(string states)
	{
		if (states.Contains('D', StringComparison.Ordinal))
		{
			return ChangeKind.Deleted;
		}

		return states.Contains('A', StringComparison.Ordinal) ? ChangeKind.Added : ChangeKind.Modified;
	}

	// The path is the last field and keeps its spaces.
	private static string[] Fields(string record, int count)
	{
		string[] fields = record.Split(' ', count);
		return fields.Length == count ? fields : throw new FormatException($"Incomplete record of git status: '{record}'.");
	}

	private static string Next(string[] records, ref int index)
		=> ++index < records.Length ? records[index] : throw new FormatException("The output of git ends in the middle of a record.");
}
