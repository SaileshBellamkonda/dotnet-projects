// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>One job of a workflow, as far as the Berth rules need it.</summary>
/// <param name="name">The key of the job.</param>
internal sealed class WorkflowJob(string name)
{
	/// <summary>Gets the key of the job.</summary>
	public string Name { get; } = name;

	/// <summary>Gets or sets the workflow that the job calls, or <see langword="null"/> when the job has steps of its own.</summary>
	public string? Uses { get; set; }

	/// <summary>Gets or sets the text of the job-level <c>if:</c> key, or <see langword="null"/> when the job has none.</summary>
	public string? Condition { get; set; }

	/// <summary>Gets the jobs of the job-level <c>needs:</c> key, written as one name, as a list in brackets or as a list of lines.</summary>
	public List<string> Needs { get; } = [];

	/// <summary>Gets the entries of the matrix: each <c>include:</c> entry, and one per value of a key written as a list in brackets.</summary>
	public List<Dictionary<string, string>> Matrix { get; } = [];
}

/// <summary>
/// Reads the workflow files line by line, with no YAML package: a job is a key at two spaces below <c>jobs:</c>.
/// </summary>
internal static partial class CiWorkflowText
{
	/// <summary>The calling workflow.</summary>
	public const string MAIN = ".github/workflows/build-and-publish.yml";

	/// <summary>The reusable build workflow.</summary>
	public const string BUILD = ".github/workflows/ci-build.yml";

	/// <summary>The reusable test workflow.</summary>
	public const string TEST = ".github/workflows/ci-test.yml";

	/// <summary>The reusable package verification workflow.</summary>
	public const string VERIFY = ".github/workflows/ci-verify.yml";

	/// <summary>The reusable native AOT workflow.</summary>
	public const string AOT = ".github/workflows/ci-aot.yml";

	/// <summary>Reads a workflow of the repository, with line feeds only.</summary>
	/// <param name="path">The repository-relative path.</param>
	/// <returns>The text.</returns>
	public static string Read(string path) =>
		(RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, path) ?? throw new InvalidOperationException($"{path} is missing."))
			.ReplaceLineEndings("\n");

	/// <summary>Reads the jobs of a workflow.</summary>
	/// <param name="workflow">The text of the workflow.</param>
	/// <returns>The jobs by key, each with its lines without indentation, blank lines and comments.</returns>
	public static Dictionary<string, List<string>> Jobs(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, List<string>> jobs = new(StringComparer.Ordinal);
		List<string>? current = null;
		bool inJobs = false;
		foreach (string raw in workflow.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			string trimmed = line.TrimStart();
			if (trimmed.Length == 0 || trimmed[0] == '#')
			{
				continue;
			}

			int indent = line.Length - trimmed.Length;
			if (indent == 0)
			{
				inJobs = trimmed == "jobs:";
				current = null;
			}
			else if (inJobs && indent == 2 && trimmed.EndsWith(':'))
			{
				current = [];
				jobs[trimmed[..^1]] = current;
			}
			else
			{
				current?.Add(trimmed);
			}
		}

		return jobs;
	}

	/// <summary>Reads the jobs that a job waits for, from an inline <c>needs:</c>.</summary>
	/// <param name="job">The lines of the job.</param>
	/// <returns>The keys of the jobs; empty without a <c>needs:</c> line.</returns>
	public static string[] Needs(List<string> job)
	{
		ArgumentNullException.ThrowIfNull(job);

		string? line = job.Find(static line => line.StartsWith("needs:", StringComparison.Ordinal));
		return line is null ? [] : line["needs:".Length..].Trim().Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
	}

	/// <summary>
	/// Reads the jobs of a workflow with their conditions, needs, called workflow and matrix. A job is a key at two spaces below
	/// <c>jobs:</c>, a job-level key sits at four.
	/// </summary>
	/// <param name="workflow">The text of the workflow.</param>
	/// <returns>The jobs by key.</returns>
	public static Dictionary<string, WorkflowJob> ReadJobs(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, WorkflowJob> jobs = new(StringComparer.Ordinal);
		WorkflowJob? current = null;
		bool inJobs = false;
		bool inNeedsList = false;
		int matrixIndent = -1;
		int includeIndent = -1;
		int entryIndent = -1;
		string? foldedKey = null;
		int foldedIndent = -1;

		foreach (string raw in workflow.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			string trimmed = line.TrimStart();
			if (trimmed.Length == 0 || trimmed[0] == '#')
			{
				continue;
			}

			int indent = line.Length - trimmed.Length;

			// The deeper lines below a key of an entry whose value is a folded block are that value, joined by spaces.
			if (foldedKey is not null)
			{
				if (indent > foldedIndent && current is { Matrix.Count: > 0 })
				{
					current.Matrix[^1][foldedKey] = $"{current.Matrix[^1][foldedKey]} {trimmed.TrimEnd()}".TrimStart();
					continue;
				}

				foldedKey = null;
			}

			if (indent == 0)
			{
				inJobs = trimmed.StartsWith("jobs:", StringComparison.Ordinal);
				current = null;
				continue;
			}

			if (!inJobs)
			{
				continue;
			}

			if (indent == 2 && trimmed.EndsWith(':'))
			{
				current = new WorkflowJob(trimmed[..^1]);
				jobs[current.Name] = current;
				inNeedsList = false;
				matrixIndent = -1;
				includeIndent = -1;
				continue;
			}

			if (current is null)
			{
				continue;
			}

			if (inNeedsList && indent >= 4 && trimmed.StartsWith("- ", StringComparison.Ordinal))
			{
				current.Needs.Add(trimmed[2..].Trim());
				continue;
			}

			inNeedsList = false;

			if (indent == 4 && JobLevelKey().Match(trimmed) is { Success: true } jobKey)
			{
				string value = jobKey.Groups["value"].Value;
				switch (jobKey.Groups["key"].Value)
				{
					case "needs":
						inNeedsList = value.Length == 0;
						current.Needs.AddRange(value.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
						break;
					case "uses":
						current.Uses = value;
						break;
					default:
						current.Condition = value;
						break;
				}
			}

			if (trimmed == "matrix:")
			{
				matrixIndent = indent;
				includeIndent = -1;
				continue;
			}

			if (matrixIndent < 0 || indent <= matrixIndent)
			{
				matrixIndent = -1;
				includeIndent = -1;
				continue;
			}

			if (trimmed == "include:")
			{
				includeIndent = indent;
				entryIndent = -1;
				continue;
			}

			if (includeIndent < 0 || indent <= includeIndent)
			{
				includeIndent = -1;
				if (EntryKey().Match(trimmed) is { Success: true } list && list.Groups["value"].Value is ['[', .., ']'] values)
				{
					current.Matrix.AddRange(values[1..^1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
						.Select(value => new Dictionary<string, string>(StringComparer.Ordinal) { [list.Groups["key"].Value] = value }));
				}

				continue;
			}

			// The first list item below 'include:' fixes the indent of the entries; deeper lines are keys of the entry before them.
			if (trimmed.StartsWith("- ", StringComparison.Ordinal) && (entryIndent < 0 || indent == entryIndent))
			{
				entryIndent = indent;
				current.Matrix.Add(new Dictionary<string, string>(StringComparer.Ordinal));
				trimmed = trimmed[2..].TrimStart();
			}

			if (current.Matrix.Count == 0)
			{
				continue;
			}

			// An entry is one key per line, or all of them in braces on the line of the list item.
			string[] pairs = trimmed.StartsWith('{') && trimmed.EndsWith('}') ? trimmed[1..^1].Split(',', StringSplitOptions.TrimEntries) : [trimmed];
			foreach (string pair in pairs)
			{
				if (EntryKey().Match(pair) is { Success: true } key)
				{
					string value = key.Groups["value"].Value;
					if (value is ">" or ">-" or ">+")
					{
						foldedKey = key.Groups["key"].Value;
						// The key may follow the dash of its list item, which is deeper than the line.
						foldedIndent = line.IndexOf(foldedKey, StringComparison.Ordinal);
						value = string.Empty;
					}

					current.Matrix[^1][key.Groups["key"].Value] = value;
				}
			}
		}

		return jobs;
	}

	[GeneratedRegex(@"^(?<key>needs|uses|if):\s*(?<value>[^#]*?)\s*(?:#.*)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex JobLevelKey();

	[GeneratedRegex(@"^(?<key>[A-Za-z0-9_-]+):\s*(?<value>.*?)\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex EntryKey();
}
