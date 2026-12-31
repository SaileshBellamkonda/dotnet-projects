// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CoverageGateConfigurationTests
{
	/// <summary>
	/// Control (mutations of the real config): switching coverage off in a leg that feeds a package, and misspelling a feed, are each reported.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealConfigWhenALegLosesCoverageOrAFeedIsMisspelled()
	{
		Dictionary<string, List<string>> feeds = FeedsOf(ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot));
		string firstFeed = feeds.Values.SelectMany(static list => list).Order(StringComparer.Ordinal).First();
		JsonObject root = CiConfig.ReadJson();
		RunNamed(root, firstFeed).Remove("coverage");
		Dictionary<string, List<string>> misspelled = feeds.ToDictionary(static pair => pair.Key, pair => pair.Value.Select(feed => feed == firstFeed ? feed + "x" : feed).ToList(), StringComparer.Ordinal);

		List<string> unfed = FindFeedsWithoutLegs(feeds, CoverageLegsOf(CiConfig.Parse(root)));
		List<string> misspelledFeeds = FindFeedsWithoutLegs(misspelled, CoverageLegsOf(CiConfig.Read()));
		List<string> unreadLegs = FindLegsWithoutFeeds(misspelled, CoverageLegsOf(CiConfig.Read()));

		Assert.Contains(unfed, violation => violation.Contains($"the leg '{firstFeed}' has no run", StringComparison.Ordinal));
		Assert.Contains(misspelledFeeds, violation => violation.Contains($"the leg '{firstFeed}x' has no run", StringComparison.Ordinal));
		Assert.Contains(unreadLegs, violation => violation.Contains($"the leg '{firstFeed}' feeds no package", StringComparison.Ordinal));
	}

	/// <summary>Control: a leg named twice, a badly named one, one that runs on Windows only and a config without a leg are each reported.</summary>
	/// <param name="runs">The runs of the sample group.</param>
	/// <param name="expected">A part of the message.</param>
	[Theory]
	[InlineData("""[{"name":"a","title":"A","coverage":true},{"name":"a","title":"B","coverage":true}]""", "is named by 2 runs")]
	[InlineData("""[{"name":"Leg_B","title":"A","coverage":true}]""", "is not lower-case words joined by hyphens")]
	[InlineData("""[{"name":"a","title":"A","coverage":true,"os":["windows"]}]""", "does not run on Linux")]
	[InlineData("""[{"name":"a","title":"A"}]""", "no run switches coverage on")]
	public void LegRule_ReportsASpoiledLeg(string runs, string expected)
	{
		CiConfig config = CiConfig.Parse($$"""{"groups":[{"id":"a","os":["linux","windows"],"runs":{{runs}}}]}""");

		List<string> violations = FindLegViolations(config);

		Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflows): removing the self-test, the gate from what publish waits for, the tests from what the gate waits for, or the upload turns the rule red.
	/// </summary>
	/// <param name="find">The text to replace in both workflows.</param>
	/// <param name="replacement">The replacement.</param>
	/// <param name="expected">The start of the message.</param>
	[Theory]
	[InlineData("Test-CoverageGate.ps1 -SelfTest", "Validate-FileFormat.ps1", "prepare: no step runs")]
	[InlineData("aot, coverage-gate, test-linux-runtimes,", "aot, test-linux-runtimes,", "publish: does not wait for 'coverage-gate'")]
	[InlineData("needs: test-linux", "needs: build-linux", "coverage-gate: does not wait for 'test-linux'")]
	[InlineData("path: artifacts/coverage\n", "path: artifacts/other\n", "test: no step uploads")]
	[InlineData("pattern: coverage-*", "pattern: results-*", "coverage-gate: no step downloads")]
	public void Rules_ReportTheRealWorkflowsWhenTheGateIsUnwired(string find, string replacement, string expected)
	{
		string main = CiWorkflowText.Read(CiWorkflowText.MAIN);
		string test = CiWorkflowText.Read(CiWorkflowText.TEST);
		string changedMain = main.Replace(find, replacement, StringComparison.Ordinal);
		string changedTest = test.Replace(find, replacement, StringComparison.Ordinal);

		List<string> violations = FindWorkflowViolations(changedMain, changedTest);

		Assert.True(changedMain != main || changedTest != test, $"Neither workflow holds '{find}'.");
		Assert.Contains(violations, violation => violation.StartsWith(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (throwaway git repository): the visibility rule accepts a thresholds file that a negated ignore rule frees, and reports one that an ignore rule matches, whether the file is tracked
	/// (added with force) or not, and one that is missing.
	/// </summary>
	[Fact]
	public void GitVisibilityRule_ShouldReportAnIgnoredOrMissingThresholdsFile()
	{
		// Arrange
		DirectoryInfo freed = Directory.CreateTempSubdirectory("coverage-gate-freed-");
		DirectoryInfo ignored = Directory.CreateTempSubdirectory("coverage-gate-ignored-");
		DirectoryInfo forced = Directory.CreateTempSubdirectory("coverage-gate-forced-");
		DirectoryInfo missing = Directory.CreateTempSubdirectory("coverage-gate-missing-");

		try
		{
			foreach ((DirectoryInfo root, string rules) in new[] { (freed, "coverage*.json\n!coverage-thresholds.json\n"), (ignored, "coverage*.json\n"), (forced, "coverage*.json\n"), (missing, "\n") })
			{
				CommittedReferenceRules.RunGit(root.FullName, "init", "--quiet");
				File.WriteAllText(Path.Combine(root.FullName, ".gitignore"), rules);
				if (root != missing)
				{
					File.WriteAllText(Path.Combine(root.FullName, THRESHOLDS_PATH), "{}\n");
				}
			}

			CommittedReferenceRules.RunGit(forced.FullName, "add", "--force", THRESHOLDS_PATH);

			// Act
			List<string> freedViolations = FindGitVisibilityViolations(freed.FullName);
			List<string> ignoredViolations = FindGitVisibilityViolations(ignored.FullName);
			List<string> forcedViolations = FindGitVisibilityViolations(forced.FullName);
			List<string> missingViolations = FindGitVisibilityViolations(missing.FullName);

			// Assert
			Assert.Empty(freedViolations);
			Assert.Contains(ignoredViolations, static violation => violation.Contains("an ignore rule matches", StringComparison.Ordinal));
			Assert.Contains(ignoredViolations, static violation => violation.Contains("does not list", StringComparison.Ordinal));
			Assert.Contains(forcedViolations, static violation => violation.Contains("an ignore rule matches", StringComparison.Ordinal));
			Assert.Contains(missingViolations, static violation => violation.Contains("does not exist", StringComparison.Ordinal));
		}
		finally
		{
			foreach (DirectoryInfo root in new[] { freed, ignored, forced, missing })
			{
				// git marks its objects read-only, which stops a recursive delete on Windows.
				CommittedReferenceRuleTests.DeleteDirectory(root.FullName);
			}
		}
	}

	private static JsonObject RunNamed(JsonObject root, string name) =>
		root["groups"]!.AsArray().SelectMany(static group => group!["runs"]!.AsArray()).Select(static run => run!.AsObject()).First(run => run["name"]!.GetValue<string>() == name);
}
