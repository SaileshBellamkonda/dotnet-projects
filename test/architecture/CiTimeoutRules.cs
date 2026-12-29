// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// One job of a CI workflow, as far as the rules need it: its name, its job-level timeout, condition and needs, the workflow
/// it calls, whether it selects the lab tier and the entries of its matrix.
/// </summary>
/// <param name="name">The key of the job below <c>jobs:</c>.</param>
internal sealed class WorkflowJob(string name)
{
	/// <summary>
	/// Gets the key of the job below <c>jobs:</c>.
	/// </summary>
	public string Name { get; } = name;

	/// <summary>
	/// Gets or sets the text of the job-level <c>timeout-minutes</c> key, or <see langword="null"/> when the job has none.
	/// </summary>
	public string? TimeoutMinutes { get; set; }

	/// <summary>
	/// Gets or sets the value of the job-level <c>uses:</c> key, the workflow that the job calls, or <see langword="null"/> when the
	/// job has steps of its own.
	/// </summary>
	public string? Uses { get; set; }

	/// <summary>
	/// Gets or sets the text of the job-level <c>if:</c> key, or <see langword="null"/> when the job has none.
	/// </summary>
	public string? Condition { get; set; }

	/// <summary>
	/// Gets the jobs of the job-level <c>needs:</c> key, written as one name, as a list in brackets or as a list of lines.
	/// </summary>
	public List<string> Needs { get; } = [];

	/// <summary>
	/// Gets or sets a value indicating whether a line of the job selects the lab tier with <c>--filter-trait Category=ContainerLab</c>
	/// or <c>--filter-trait Lab=...</c>. A <c>--filter-not-trait</c> option excludes tests and does not count.
	/// </summary>
	public bool RunsLabs { get; set; }

	/// <summary>
	/// Gets the text of every <c>filter:</c> line of the job (the test filter that a step of the job passes to the test action), without its indentation.
	/// </summary>
	public List<string> FilterLines { get; } = [];

	/// <summary>
	/// Gets the entries of the <c>include:</c> list of the job's matrix, each as its keys and values.
	/// </summary>
	public List<Dictionary<string, string>> Matrix { get; } = [];
}

/// <summary>
/// The CI timeouts of the live tier: the jobs that deploy real labs end after a bound instead of hanging until the platform's
/// six hours.
/// </summary>
/// <remarks>
/// <para>
/// The jobs are <c>test-live</c> and the two matrix jobs <c>test-clab</c> and <c>test-clab-dtfx</c>. The values come from
/// measured durations and change when the labs do, so the rules pin none of them. They pin the shape: <c>test-live</c> has a
/// literal <c>timeout-minutes</c>, which its legs share; each matrix job has either a literal one or an expression of its matrix
/// (<c>${{ matrix.timeout }}</c>), and then every matrix entry carries that key; every value is a positive whole number of
/// minutes; and no job other than these selects the lab tier (a filter <c>--filter-trait Category=ContainerLab</c> or
/// <c>--filter-trait Lab=...</c>), because another job would run labs without a bound the rules know about.
/// </para>
/// <para>
/// The workflow is read line by line, with no YAML package: a job is a key at two spaces below <c>jobs:</c>, its own keys sit at
/// four spaces, and a matrix entry is a list item below <c>include:</c> with its keys indented further. Comment lines are
/// ignored.
/// </para>
/// </remarks>
internal static partial class CiTimeoutRules
{
	/// <summary>
	/// The repository-relative path of the workflow that the rules read.
	/// </summary>
	public const string WORKFLOW = ".github/workflows/build-and-publish.yml";

	/// <summary>
	/// The job whose legs (a matrix of lab families, or none) share one timeout; that timeout must be a literal.
	/// </summary>
	public const string SINGLE_JOB = "test-live";

	/// <summary>
	/// The jobs that deploy real labs once per matrix entry; their timeout may be a literal or an expression of the matrix.
	/// </summary>
	public static readonly ImmutableArray<string> MatrixJobs = ["test-clab", "test-clab-dtfx"];

	/// <summary>
	/// The jobs that may select the lab tier: the matrix jobs and the single job.
	/// </summary>
	public static readonly ImmutableArray<string> LabJobs = [.. MatrixJobs, SINGLE_JOB];

	/// <summary>
	/// The test option that keeps the lab tier out of a filter.
	/// </summary>
	public const string LAB_EXCLUSION = "--filter-not-trait Category=ContainerLab";

	/// <summary>
	/// The lab families that CI never selects, by design, and that therefore have no leg: the tier whose images come from a vendor account (trait <c>Lab=Gated</c>) and that a person runs on their own machine. The
	/// split rule requires every catch-all leg to exclude each of them (<c>--filter-not-trait Lab=X</c>), allows that exclusion although no leg of the family exists, and rejects a leg that selects one of them
	/// with <c>--filter-trait Lab=X</c>; the selection rule (<see cref="CiTestSelectionRules"/>) rejects any test step of a lab project whose filter would still select a class of the family.
	/// </summary>
	public static readonly ImmutableArray<string> NeverSelectedFamilies = ["Gated"];

	/// <summary>
	/// The NetTiller integration jobs whose filters must exclude the lab tier. Their Docker and hermetic legs pick tests by <c>Category=Docker</c> or by its
	/// absence, and the lab classes of the Workflow and DTFx tiers carry <c>Category=ContainerLab</c> without <c>Category=Docker</c>, so only this option keeps
	/// a lab out of a job that has no lab timeout.
	/// </summary>
	public static readonly ImmutableArray<string> LabExcludingJobs =
	[
		"test-nettiller-standalone",
		"test-nettiller-workflow",
		"test-nettiller-workflow-docker",
		"test-nettiller-dtfx",
		"test-nettiller-dtfx-docker",
	];

	/// <summary>
	/// Judges a workflow against the timeout rules.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when the workflow obeys the rules.</returns>
	public static List<string> FindViolations(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		IReadOnlyDictionary<string, WorkflowJob> jobs = ReadJobs(workflow);
		List<string> violations = [];

		foreach (string name in LabJobs)
		{
			if (!jobs.TryGetValue(name, out WorkflowJob? job))
			{
				violations.Add($"{name}: the job is missing from {WORKFLOW}");
				continue;
			}

			if (!job.RunsLabs)
			{
				violations.Add($"{name}: the job selects no lab (no --filter-trait Category=ContainerLab or Lab=... filter), so this rule checks nothing");
			}

			violations.AddRange(TimeoutProblems(job, MatrixJobs.Contains(name)));
		}

		violations.AddRange(
			jobs.Values
				.Where(static job => job.RunsLabs && !LabJobs.Contains(job.Name, StringComparer.Ordinal))
				.Select(static job => $"{job.Name}: runs a lab filter but is not one of {string.Join(", ", LabJobs)}, the jobs with a measured timeout"));
		return violations;
	}

	/// <summary>
	/// Judges the filters of the NetTiller integration jobs: every <c>filter:</c> line of each job in <see cref="LabExcludingJobs"/> must contain
	/// <see cref="LAB_EXCLUSION"/>.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when every filter excludes the lab tier.</returns>
	public static List<string> FindLabExclusionViolations(string workflow) => FindLabExclusionViolations(workflow, LabExcludingJobs);

	/// <summary>
	/// Judges the filters of the given jobs against the lab exclusion.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <param name="jobNames">The jobs whose filters must contain <see cref="LAB_EXCLUSION"/>.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when every filter excludes the lab tier.</returns>
	public static List<string> FindLabExclusionViolations(string workflow, IEnumerable<string> jobNames)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(jobNames);

		Dictionary<string, WorkflowJob> jobs = ReadJobs(workflow);
		List<string> violations = [];

		foreach (string name in jobNames)
		{
			if (!jobs.TryGetValue(name, out WorkflowJob? job))
			{
				violations.Add($"{name}: the job is missing from {WORKFLOW}");
				continue;
			}

			if (job.FilterLines.Count == 0)
			{
				violations.Add($"{name}: the job has no filter line, so this rule checks nothing");
			}

			violations.AddRange(
				job.FilterLines
					.Where(static filter => !filter.Contains(LAB_EXCLUSION, StringComparison.Ordinal))
					.Select(filter => $"{name}: the filter '{filter["filter:".Length..].Trim()}' does not contain {LAB_EXCLUSION}, so a lab could run in a job that has no lab timeout"));
		}

		return violations;
	}

	/// <summary>
	/// Judges how the matrix of each lab job splits the lab tier by family: a leg that selects one family alone (<c>--filter-trait Lab=X</c>) must have a matching <c>--filter-not-trait Lab=X</c> in the catch-all
	/// leg (the one that selects <c>--filter-trait Category=ContainerLab</c>), and the catch-all leg must not exclude a family that has no leg. Repeated <c>--filter-trait</c> options are alternatives, so a leg that
	/// also named <c>Category=ContainerLab</c> would select the whole tier; without the exclusion the family would run twice, in its own leg and in the catch-all, and a misspelled exclusion would leave it in both.
	/// The families of <see cref="NeverSelectedFamilies"/> are the exception to both halves: the catch-all leg must exclude each of them although no leg of their own exists, and no leg may select one
	/// with <c>--filter-trait Lab=X</c>. Only the jobs that have a matrix are judged.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when every family is run by exactly one leg.</returns>
	public static List<string> FindLabSplitViolations(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, WorkflowJob> jobs = ReadJobs(workflow);
		List<string> violations = [];

		foreach (string name in LabJobs)
		{
			if (!jobs.TryGetValue(name, out WorkflowJob? job) || job.Matrix.Count == 0)
			{
				continue;
			}

			List<(string Leg, string Filter)> entries = [.. job.Matrix.Select(static entry => (Leg: entry.GetValueOrDefault("lab", "(unnamed)"), Filter: entry.GetValueOrDefault("filter", string.Empty)))];
			(string Leg, string Filter)[] catchAll = [.. entries.Where(static entry => entry.Filter.Contains("--filter-trait Category=ContainerLab", StringComparison.Ordinal))];
			if (catchAll.Length != 1)
			{
				violations.Add($"{name}: the matrix has {catchAll.Length} legs that select --filter-trait Category=ContainerLab, but it needs exactly one catch-all leg");
				continue;
			}

			HashSet<string> excluded = [.. LabExclusionFilter().Matches(catchAll[0].Filter).Select(static match => match.Groups["lab"].Value)];
			HashSet<string> families = new(StringComparer.Ordinal);
			violations.AddRange(NeverSelectedFamilies
				.Where(family => !excluded.Contains(family))
				.Select(family => $"{name}: the catch-all leg '{catchAll[0].Leg}' has no --filter-not-trait Lab={family}, and Lab={family} is a family that CI never runs, so its classes would run in that leg"));

			foreach ((string leg, string filter) in entries)
			{
				violations.AddRange(NeverSelectedFamilies
					.Where(family => LabSelection().Matches(filter).Any(match => string.Equals(match.Groups["lab"].Value, family, StringComparison.Ordinal)))
					.Select(family => $"{name}: the leg '{leg}' selects Lab={family} with --filter-trait, but CI never runs that family, so it has no leg"));
			}

			foreach ((string leg, string filter) in entries.Where(entry => entry.Filter != catchAll[0].Filter))
			{
				if (LabSelection().Matches(filter).Any(match => NeverSelectedFamilies.Contains(match.Groups["lab"].Value)))
				{
					continue;
				}

				Match own = LabLegFilter().Match(filter);
				if (!own.Success)
				{
					violations.Add($"{name}: the leg '{leg}' has the filter '{filter}', which is neither the catch-all nor '--filter-trait Lab=<family>' alone");
					continue;
				}

				string family = own.Groups["lab"].Value;
				if (!families.Add(family))
				{
					violations.Add($"{name}: the family '{family}' has two legs");
				}

				if (!excluded.Contains(family))
				{
					violations.Add($"{name}: the leg '{leg}' runs Lab={family}, but the catch-all leg '{catchAll[0].Leg}' has no --filter-not-trait Lab={family}, so the family would run twice");
				}
			}

			violations.AddRange(excluded
				.Where(family => !families.Contains(family) && !NeverSelectedFamilies.Contains(family))
				.Select(family => $"{name}: the catch-all leg '{catchAll[0].Leg}' excludes Lab={family}, which has no leg of its own, so that family would not run at all"));
		}

		return violations;
	}

	/// <summary>
	/// Reports whether a value is an expression of the matrix, such as <c>${{ matrix.timeout }}</c>.
	/// </summary>
	/// <param name="value">The value of a <c>timeout-minutes</c> key.</param>
	/// <returns><see langword="true"/> when the value reads one key of the matrix and nothing else.</returns>
	public static bool IsMatrixExpression(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return MatrixExpression().IsMatch(value);
	}

	/// <summary>
	/// Reports whether a value is a positive whole number of minutes.
	/// </summary>
	/// <param name="value">The text of the value.</param>
	/// <returns><see langword="true"/> when the value consists of digits only and is greater than zero.</returns>
	public static bool IsPositiveNumber(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes > 0;
	}

	/// <summary>
	/// Reads the jobs of a workflow.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The jobs by name, with the job-level timeout, the lab selection and the matrix entries of each.</returns>
	public static Dictionary<string, WorkflowJob> ReadJobs(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, WorkflowJob> jobs = new(StringComparer.Ordinal);
		WorkflowJob? current = null;
		bool inJobs = false;
		int includeIndent = -1;
		int entryIndent = -1;
		string? foldedKey = null;
		int foldedIndent = -1;
		bool inNeedsList = false;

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
				inNeedsList = false;
				continue;
			}

			if (!inJobs)
			{
				continue;
			}

			if (indent == 2 && JobKey().Match(trimmed) is { Success: true } job)
			{
				current = new WorkflowJob(job.Groups["name"].Value);
				jobs[current.Name] = current;
				includeIndent = -1;
				entryIndent = -1;
				inNeedsList = false;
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

			if (LabFilter().IsMatch(trimmed))
			{
				current.RunsLabs = true;
			}

			if (trimmed.StartsWith("filter:", StringComparison.Ordinal))
			{
				current.FilterLines.Add(trimmed);
			}

			if (indent == 4 && TimeoutKey().Match(trimmed) is { Success: true } timeout)
			{
				current.TimeoutMinutes = timeout.Groups["value"].Value;
			}

			if (trimmed.StartsWith("include:", StringComparison.Ordinal))
			{
				includeIndent = indent;
				entryIndent = -1;
				continue;
			}

			if (includeIndent < 0)
			{
				continue;
			}

			if (indent <= includeIndent)
			{
				includeIndent = -1;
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

	/// <summary>
	/// Judges the timeout of one lab job.
	/// </summary>
	/// <param name="job">The job.</param>
	/// <param name="mayUseMatrix">Whether the timeout may be an expression of the job's matrix instead of a literal.</param>
	/// <returns>One message per problem; empty when the timeout is acceptable.</returns>
	private static IEnumerable<string> TimeoutProblems(WorkflowJob job, bool mayUseMatrix)
	{
		if (job.TimeoutMinutes is not { } timeout)
		{
			yield return $"{job.Name}: has no timeout-minutes";
			yield break;
		}

		if (IsPositiveNumber(timeout))
		{
			yield break;
		}

		Match expression = MatrixExpression().Match(timeout);
		if (!mayUseMatrix || !expression.Success)
		{
			yield return $"{job.Name}: timeout-minutes '{timeout}' is not a positive whole number" + (mayUseMatrix ? " or an expression of the matrix" : string.Empty);
			yield break;
		}

		string key = expression.Groups["key"].Value;
		if (job.Matrix.Count == 0)
		{
			yield return $"{job.Name}: timeout-minutes reads matrix.{key}, but the job has no matrix entries";
		}

		foreach (Dictionary<string, string> entry in job.Matrix)
		{
			string label = entry.TryGetValue("lab", out string? lab) ? lab : "(unnamed)";
			if (!entry.TryGetValue(key, out string? value))
			{
				yield return $"{job.Name}: matrix entry '{label}' has no {key}";
			}
			else if (!IsPositiveNumber(value))
			{
				yield return $"{job.Name}: matrix entry '{label}' has {key} '{value}', which is not a positive whole number";
			}
		}
	}

	/// <summary>
	/// Matches the key line of a job: a name followed by a colon and nothing else.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>name</c>.</returns>
	[GeneratedRegex(@"^(?<name>[A-Za-z0-9_-]+):\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex JobKey();

	/// <summary>
	/// Matches a <c>timeout-minutes</c> line and captures its value without a trailing comment.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>value</c>.</returns>
	[GeneratedRegex(@"^timeout-minutes:\s*(?<value>[^#]*?)\s*(?:#.*)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TimeoutKey();

	/// <summary>
	/// Matches a <c>needs</c>, <c>uses</c> or <c>if</c> line and captures its key and its value without a trailing comment.
	/// </summary>
	/// <returns>The compiled pattern, with the groups <c>key</c> and <c>value</c>.</returns>
	[GeneratedRegex(@"^(?<key>needs|uses|if):\s*(?<value>[^#]*?)\s*(?:#.*)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex JobLevelKey();

	/// <summary>
	/// Matches a value that reads one key of the matrix and nothing else.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>key</c>.</returns>
	[GeneratedRegex(@"^\$\{\{\s*matrix\.(?<key>[A-Za-z0-9_-]+)\s*\}\}$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MatrixExpression();

	/// <summary>
	/// Matches a <c>key: value</c> line of a matrix entry.
	/// </summary>
	/// <returns>The compiled pattern, with the groups <c>key</c> and <c>value</c>.</returns>
	[GeneratedRegex(@"^(?<key>[A-Za-z0-9_-]+):\s*(?<value>.*?)\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex EntryKey();

	/// <summary>
	/// Matches the filter of a leg that selects one lab family alone: <c>--filter-trait Lab=X</c> and nothing else.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>lab</c>.</returns>
	[GeneratedRegex(@"^--filter-trait\s+Lab=(?<lab>[A-Za-z0-9_-]+)$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabLegFilter();

	/// <summary>
	/// Matches each <c>--filter-not-trait Lab=X</c> option of a filter.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>lab</c>.</returns>
	[GeneratedRegex(@"--filter-not-trait\s+Lab=(?<lab>[A-Za-z0-9_-]+)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabExclusionFilter();

	/// <summary>
	/// Matches each <c>--filter-trait Lab=X</c> option of a filter, with or without quotes around the trait, wherever it stands in the filter.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>lab</c>.</returns>
	[GeneratedRegex(@"--filter-trait\s+[""']?Lab=(?<lab>[A-Za-z0-9_-]+)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabSelection();

	/// <summary>
	/// Matches a test filter that selects the lab tier: <c>--filter-trait Category=ContainerLab</c> or <c>--filter-trait Lab=...</c>,
	/// with or without quotes around the trait. <c>--filter-not-trait</c> is a different option and does not match.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"--filter-trait\s+[""']?(?:Category=ContainerLab|Lab=)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabFilter();
}
