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
	/// Judges the feeds of the packages against the legs the config collects.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the config that switch coverage on.</param>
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
					.Select(feed => $"{package}: the leg '{feed}' has no run with \"name\": \"{feed}\" and \"coverage\": true in {CONFIG_PATH}"));
		}

		return violations;
	}

	/// <summary>
	/// Judges the legs the config collects against the feeds of the packages.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the config that switch coverage on.</param>
	/// <returns>One message per leg that feeds no package.</returns>
	private static List<string> FindLegsWithoutFeeds(IReadOnlyDictionary<string, List<string>> feeds, HashSet<string> legs)
	{
		HashSet<string> fed = new(feeds.Values.SelectMany(static list => list), StringComparer.Ordinal);

		return [.. legs.Order(StringComparer.Ordinal).Where(leg => !fed.Contains(leg)).Select(leg => $"the leg '{leg}' feeds no package in {THRESHOLDS_PATH}")];
	}

	/// <summary>
	/// Lists the legs of a config: the names of its runs that collect coverage.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <returns>The names of the legs.</returns>
	private static HashSet<string> CoverageLegsOf(CiConfig config) =>
		config.Runs.Where(static pair => pair.Run.Coverage).Select(static pair => pair.Run.Name).ToHashSet(StringComparer.Ordinal);

	/// <summary>Judges the legs of a config.</summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per problem.</returns>
	private static List<string> FindLegViolations(CiConfig config)
	{
		(CiGroup Group, CiRun Run)[] legs = [.. config.Runs.Where(static pair => pair.Run.Coverage)];
		return
		[
			.. legs.Length == 0 ? ["no run switches coverage on, so the gate has nothing to read"] : Array.Empty<string>(),
			.. legs.GroupBy(static pair => pair.Run.Name, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => $"the leg '{group.Key}' is named by {group.Count()} runs; the name of a leg is the name of its coverage file and must be unique"),
			.. legs.Where(static pair => !LegName().IsMatch(pair.Run.Name))
				.Select(static pair => $"the leg '{pair.Run.Name}' is not lower-case words joined by hyphens"),
			.. legs.Where(static pair => !pair.Group.OsOf(pair.Run).Contains(CiConfig.LINUX))
				.Select(static pair => $"the leg '{pair.Run.Name}' does not run on Linux, where alone coverage is collected"),
		];
	}

	/// <summary>Judges the wiring of the gate in the workflows.</summary>
	/// <param name="main">The text of the calling workflow.</param>
	/// <param name="test">The text of the test workflow.</param>
	/// <returns>One message per problem, each naming the job.</returns>
	private static List<string> FindWorkflowViolations(string main, string test)
	{
		Dictionary<string, List<string>> jobs = CiWorkflowText.Jobs(main);
		List<string> violations = [];

		void Require(Dictionary<string, List<string>> workflow, string job, string line, string problem)
		{
			if (!workflow.TryGetValue(job, out List<string>? lines) || !lines.Any(own => own.Contains(line, StringComparison.Ordinal)))
			{
				violations.Add($"{job}: {problem}");
			}
		}

		Require(jobs, "prepare", SELF_TEST_COMMAND, $"no step runs {SELF_TEST_COMMAND}");
		Require(CiWorkflowText.Jobs(test), "test", "path: artifacts/coverage", "no step uploads the coverage");
		Require(CiWorkflowText.Jobs(test), "test", "name: coverage-${{ matrix.id }}", "the uploads are not named coverage-<group>");
		Require(jobs, "coverage-gate", "pattern: coverage-*", "no step downloads 'pattern: coverage-*'");
		Require(jobs, "coverage-gate", GATE_COMMAND, $"no step runs {GATE_COMMAND}");

		if (!jobs.TryGetValue("coverage-gate", out List<string>? gate) || !CiWorkflowText.Needs(gate).Contains("test-linux"))
		{
			violations.Add("coverage-gate: does not wait for 'test-linux'");
		}

		if (!jobs.TryGetValue("publish", out List<string>? publish) || !CiWorkflowText.Needs(publish).Contains("coverage-gate"))
		{
			violations.Add("publish: does not wait for 'coverage-gate', so packages could be published from a run whose coverage gate failed");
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

	[GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LegName();
}
