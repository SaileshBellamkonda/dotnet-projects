// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CoverageGateConfigurationTests
{
	/// <summary>
	/// Lists the legs that feed each package.
	/// </summary>
	/// <param name="thresholds">The parsed thresholds file.</param>
	/// <returns>The package names with the names of their feeds.</returns>
	private static Dictionary<string, List<string>> FeedsOf(JsonObject thresholds) =>
		thresholds["packages"]!.AsObject()
			.ToDictionary(
				static package => package.Key,
				static package => package.Value!["feeds"]!.AsArray().Select(static feed => feed!.GetValue<string>()).ToList(),
				StringComparer.Ordinal);

	/// <summary>
	/// Yields the violations of a minimum that is not a percentage.
	/// </summary>
	/// <param name="scope">The name of the scope, for the message.</param>
	/// <param name="entry">The object with the <c>line</c> and <c>branch</c> minimums.</param>
	/// <returns>One message per minimum out of range; a minimum that is absent or null is not judged.</returns>
	private static IEnumerable<string> MinimumsOutOfRange(string scope, JsonObject entry)
	{
		foreach (string metric in _metrics)
		{
			if (entry[metric] is { } value && value.GetValue<double>() is < 0 or > 100)
			{
				yield return $"{scope}: the {metric} minimum {value} is not a percentage";
			}
		}
	}

	/// <summary>
	/// Judges the feeds of the packages against the legs the workflow collects.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the workflow that switch coverage on.</param>
	/// <returns>One message per package without a feed, and per feed that is not a leg.</returns>
	private static List<string> FindFeedsWithoutLegs(IReadOnlyDictionary<string, List<string>> feeds, HashSet<string> legs)
	{
		List<string> violations = [];
		foreach ((string package, List<string> list) in feeds.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => (pair.Key, pair.Value)))
		{
			if (list.Count == 0)
			{
				violations.Add($"{package}: no leg feeds the package");
			}

			violations.AddRange(
				list.Where(feed => !legs.Contains(feed))
					.Select(feed => $"{package}: the leg '{feed}' has no step with 'name: {feed}' and 'coverage: true' in {WORKFLOW_PATH}"));
		}

		return violations;
	}

	/// <summary>
	/// Judges the legs the workflow collects against the feeds of the packages.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the workflow that switch coverage on.</param>
	/// <returns>One message per leg that feeds no package.</returns>
	private static List<string> FindLegsWithoutFeeds(IReadOnlyDictionary<string, List<string>> feeds, HashSet<string> legs)
	{
		HashSet<string> fed = new(feeds.Values.SelectMany(static list => list), StringComparer.Ordinal);

		return [.. legs.Order(StringComparer.Ordinal).Where(leg => !fed.Contains(leg)).Select(leg => $"the leg '{leg}' feeds no package in {THRESHOLDS_PATH}")];
	}

	/// <summary>
	/// Judges the wiring of the gate in a workflow.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each naming the job or the leg; empty when the gate is wired.</returns>
	private static List<string> FindWorkflowViolations(string workflow)
	{
		Dictionary<string, GateJob> jobs = ReadJobs(workflow);
		List<(string Job, string Leg)> legs = [.. jobs.Values.SelectMany(static job => job.Legs.Select(leg => (Job: job.Name, Leg: leg)))];
		List<string> violations = [];

		if (legs.Count == 0)
		{
			violations.Add("no step switches coverage on ('coverage: true'), so the gate has nothing to read");
		}

		violations.AddRange(
			legs.GroupBy(static pair => pair.Leg, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => $"the leg '{group.Key}' is named by {group.Count()} steps; the name of a leg is the name of its coverage file and must be unique"));
		violations.AddRange(
			legs.Select(static pair => pair.Leg)
				.Distinct(StringComparer.Ordinal)
				.Where(static leg => !LegName().IsMatch(leg))
				.Select(static leg => $"the leg '{leg}' is not lower-case words joined by hyphens"));

		if (!jobs.TryGetValue(BUILD_JOB, out GateJob? build))
		{
			violations.Add($"{BUILD_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else if (!build.Lines.Any(static line => line.Contains(SELF_TEST_COMMAND, StringComparison.Ordinal)))
		{
			violations.Add($"{BUILD_JOB}: no step runs {SELF_TEST_COMMAND}");
		}

		string[] hosts = [.. legs.Select(static pair => pair.Job).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		violations.AddRange(
			hosts.Select(host => jobs[host])
				.Where(static job => !job.Lines.Contains(UPLOAD_PATH_LINE))
				.Select(static job => $"{job.Name}: runs a coverage leg but no step uploads '{UPLOAD_PATH_LINE}'"));

		if (!jobs.TryGetValue(GATE_JOB, out GateJob? gate))
		{
			violations.Add($"{GATE_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else
		{
			if (!gate.Lines.Any(static line => line.Contains(GATE_COMMAND, StringComparison.Ordinal)))
			{
				violations.Add($"{GATE_JOB}: no step runs {GATE_COMMAND}");
			}

			if (!gate.Lines.Contains(DOWNLOAD_PATTERN_LINE))
			{
				violations.Add($"{GATE_JOB}: no step downloads '{DOWNLOAD_PATTERN_LINE}'");
			}

			violations.AddRange(hosts.Where(host => !gate.Needs.Contains(host, StringComparer.Ordinal)).Select(host => $"{GATE_JOB}: does not wait for '{host}', which runs a coverage leg"));
		}

		if (!jobs.TryGetValue(PACK_JOB, out GateJob? pack))
		{
			violations.Add($"{PACK_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else if (!pack.Needs.Contains(GATE_JOB, StringComparer.Ordinal))
		{
			violations.Add($"{PACK_JOB}: does not wait for '{GATE_JOB}', so packages could be made from a run whose coverage gate failed");
		}

		return violations;
	}

	/// <summary>
	/// Judges whether the thresholds file would be committed: it exists, git lists it (tracked, or untracked and not ignored) and no ignore rule matches it.
	/// </summary>
	/// <param name="repositoryRoot">The root of a git repository.</param>
	/// <returns>One message per problem; empty when the file is visible and not ignored.</returns>
	/// <remarks>
	/// <c>git check-ignore</c> never reports a tracked file as ignored, so the rule asks <c>git ls-files --ignored</c>, which lists a tracked file that a rule matches. That keeps the check
	/// meaningful after the file is committed.
	/// </remarks>
	private static List<string> FindGitVisibilityViolations(string repositoryRoot)
	{
		List<string> violations = [];
		if (!File.Exists(Path.Combine(repositoryRoot, THRESHOLDS_PATH)))
		{
			violations.Add($"{THRESHOLDS_PATH} does not exist in the working tree");
			return violations;
		}

		string visible = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--cached", "--others", "--exclude-standard", "--", THRESHOLDS_PATH);
		string ignoredTracked = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--cached", "--ignored", "--exclude-standard", "--", THRESHOLDS_PATH);
		string ignoredUntracked = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--others", "--ignored", "--exclude-standard", "--", THRESHOLDS_PATH);

		if (string.IsNullOrWhiteSpace(visible))
		{
			violations.Add($"git does not list {THRESHOLDS_PATH}: it is neither tracked nor an untracked file that no rule ignores");
		}

		if (!string.IsNullOrWhiteSpace(ignoredTracked) || !string.IsNullOrWhiteSpace(ignoredUntracked))
		{
			violations.Add($"an ignore rule matches {THRESHOLDS_PATH}; add a '!{THRESHOLDS_PATH}' rule below the rule that matches it");
		}

		return violations;
	}

	/// <summary>
	/// Replaces or removes one line of the sample, searched only in the lines of one job.
	/// </summary>
	/// <param name="job">The job whose lines are searched, from its key line to the line before the next job.</param>
	/// <param name="find">The line to replace.</param>
	/// <param name="replacement">The line that replaces it; empty removes the line.</param>
	/// <returns>The changed sample as workflow text.</returns>
	private static string Mutate(string job, string find, string replacement)
	{
		List<string> lines = [.. _sampleLines];
		int start = lines.IndexOf($"  {job}:");
		Assert.True(start >= 0, $"The sample has no job '{job}'.");
		int next = lines.FindIndex(start + 1, static line => line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ');
		int end = next < 0 ? lines.Count : next;
		int index = lines.FindIndex(start, end - start, line => string.Equals(line, find, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The job '{job}' of the sample has no line '{find}'.");

		if (string.IsNullOrEmpty(replacement))
		{
			lines.RemoveAt(index);
		}
		else
		{
			lines[index] = replacement;
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Removes the <c>coverage: true</c> line of the step that names a leg in the real workflow.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="leg">The name of the leg.</param>
	/// <returns>The workflow without that line, or unchanged when the leg or the line is missing.</returns>
	private static string WithoutCoverageOf(string workflow, string leg)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int at = lines.FindIndex(line => InputName().Match(line.TrimEnd('\r')) is { Success: true } match && match.Groups["value"].Value == leg);
		int coverage = at < 0 ? -1 : lines.FindIndex(at + 1, line => CoverageOn().IsMatch(line.TrimEnd('\r')));
		if (coverage == at + 1)
		{
			lines.RemoveAt(coverage);
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Rewrites the <c>needs</c> of one job of the real workflow so that it lacks what the gate rule needs: the pack job loses the gate, the gate job loses every host.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="job">The job whose <c>needs:</c> line is rewritten.</param>
	/// <param name="removed">The one name to take out of the list, or <see langword="null"/> to empty the list down to <c>build</c>.</param>
	/// <returns>The workflow with the rewritten line, or unchanged when the job has no <c>needs:</c> line.</returns>
	private static string ReplaceNeedsOf(string workflow, string job, string? removed)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), $"  {job}:", StringComparison.Ordinal));
		int at = start < 0 ? -1 : lines.FindIndex(start + 1, static line => line.StartsWith("    needs:", StringComparison.Ordinal));
		if (at >= 0)
		{
			string[] names = [.. lines[at].TrimEnd('\r')["    needs:".Length..].Trim().Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
			lines[at] = removed is null ? "    needs: [build]" : $"    needs: [{string.Join(", ", names.Where(name => name != removed))}]";
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Reads the legs of a workflow: the steps whose inputs name them and switch coverage on.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The names of the legs.</returns>
	private static HashSet<string> CoverageLegsOf(string workflow) => new(ReadJobs(workflow).Values.SelectMany(static job => job.Legs), StringComparer.Ordinal);

	/// <summary>
	/// Reads the jobs of a workflow: the jobs they wait for, the coverage legs their steps run and their lines.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The jobs by name.</returns>
	private static Dictionary<string, GateJob> ReadJobs(string workflow)
	{
		Dictionary<string, GateJob> jobs = new(StringComparer.Ordinal);
		GateJob? job = null;
		string? name = null;
		bool coverage = false;
		bool inJobs = false;
		bool inNeedsList = false;

		void EndStep()
		{
			if (job is not null && name is not null && coverage)
			{
				job.Legs.Add(name);
			}

			name = null;
			coverage = false;
		}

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
				EndStep();
				inJobs = trimmed.StartsWith("jobs:", StringComparison.Ordinal);
				job = null;
				inNeedsList = false;
				continue;
			}

			if (!inJobs)
			{
				continue;
			}

			if (indent == 2 && JobKey().Match(trimmed) is { Success: true } key)
			{
				EndStep();
				job = new GateJob(key.Groups["name"].Value);
				jobs[job.Name] = job;
				inNeedsList = false;
				continue;
			}

			if (job is null)
			{
				continue;
			}

			job.Lines.Add(trimmed);

			if (indent == 4)
			{
				EndStep();
				inNeedsList = false;
				if (NeedsKey().Match(trimmed) is { Success: true } needs)
				{
					string value = needs.Groups["value"].Value;
					inNeedsList = value.Length == 0;
					job.Needs.AddRange(value.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
				}

				continue;
			}

			if (inNeedsList && trimmed.StartsWith("- ", StringComparison.Ordinal))
			{
				job.Needs.Add(trimmed[2..].Trim());
				continue;
			}

			if (indent == 6 && trimmed.StartsWith("- ", StringComparison.Ordinal))
			{
				EndStep();
			}

			if (InputName().Match(line) is { Success: true } input)
			{
				name = input.Groups["value"].Value;
			}
			else if (CoverageOn().IsMatch(line))
			{
				coverage = true;
			}
		}

		EndStep();
		return jobs;
	}

	[GeneratedRegex(@"^(?<name>[A-Za-z0-9_-]+):\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex JobKey();

	[GeneratedRegex(@"^needs:\s*(?<value>[^#]*?)\s*(?:#.*)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NeedsKey();

	[GeneratedRegex(@"^\s{10,}name:\s*(?<value>[A-Za-z0-9._-]+)\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex InputName();

	[GeneratedRegex(@"^\s{10,}coverage:\s*true\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CoverageOn();

	[GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LegName();

	/// <summary>
	/// One job of the workflow, as far as the coverage rules need it.
	/// </summary>
	/// <param name="name">The key of the job below <c>jobs:</c>.</param>
	private sealed class GateJob(string name)
	{
		/// <summary>
		/// Gets the key of the job below <c>jobs:</c>.
		/// </summary>
		public string Name { get; } = name;

		/// <summary>
		/// Gets the jobs this job waits for (<c>needs:</c>), as an inline list, a single name or a block list.
		/// </summary>
		public List<string> Needs { get; } = [];

		/// <summary>
		/// Gets the names of the coverage legs that the steps of this job run.
		/// </summary>
		public List<string> Legs { get; } = [];

		/// <summary>
		/// Gets the lines of the job below its key, without indentation, comments and blank lines.
		/// </summary>
		public List<string> Lines { get; } = [];
	}
}
