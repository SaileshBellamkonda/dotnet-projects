// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CoverageGateConfigurationTests
{
	/// <summary>
	/// Control (positive and negative): a step with the coverage switch is a leg, a step without it or with another value is not, and the name comes from the step's inputs, not from its display name.
	/// </summary>
	[Fact]
	public void LegReader_ShouldAcceptOnlyStepsWithCoverageSwitchedOn()
	{
		// Arrange
		string workflow = string.Join(
			'\n',
			[
				"jobs:",
				"  test:",
				"    steps:",
				"      - name: With coverage",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          project: a.csproj",
				"          name: leg-a",
				"          coverage: true",
				"      - name: Without coverage",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          project: b.csproj",
				"          name: leg-b",
				"      - name: Switched off",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          name: leg-c",
				"          coverage: false",
				"      - uses: ./.github/actions/dotnet-test",
				"        with:",
				"          name: leg-d",
				"          coverage: true",
			]);

		// Act
		HashSet<string> legs = CoverageLegsOf(workflow);

		// Assert
		Assert.Equal(["leg-a", "leg-d"], legs.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Control (positive): the sample workflow has no violation, so the reports of the mutations below are caused by the change made to it. The reader finds the legs, the needs of an inline and a block
	/// list, and the uploads of the sample.
	/// </summary>
	[Fact]
	public void Rules_AcceptAWorkflowOfTheRightShape()
	{
		// Arrange
		string workflow = Sample();

		// Act
		List<string> violations = FindWorkflowViolations(workflow);
		Dictionary<string, GateJob> jobs = ReadJobs(workflow);

		// Assert
		Assert.Empty(violations);
		Assert.Equal(["leg-a", "leg-b"], CoverageLegsOf(workflow).Order(StringComparer.Ordinal));
		Assert.Equal(["build"], jobs["test-a"].Needs);
		Assert.Equal(["build"], jobs["test-b"].Needs);
		Assert.Equal(["test-a", "test-b"], jobs[GATE_JOB].Needs);
		Assert.Equal(["test-a", "test-b", GATE_JOB], jobs[PACK_JOB].Needs);
	}

	/// <summary>
	/// Control (mutations of the sample): each change that unwires the gate or spoils a leg is reported, and the report names the job or the leg.
	/// </summary>
	/// <param name="job">The job of the sample whose lines are searched.</param>
	/// <param name="find">The line of that job to replace.</param>
	/// <param name="replacement">The line that replaces it; empty removes the line.</param>
	/// <param name="expected">A part of the message the change must cause.</param>
	[Theory]
	[InlineData("build", "        run: ./scripts/pwsh/Test-CoverageGate.ps1 -SelfTest", "", "build: no step runs Test-CoverageGate.ps1 -SelfTest")]
	[InlineData("build", "        run: ./scripts/pwsh/Test-CoverageGate.ps1 -SelfTest", "        run: ./scripts/pwsh/Test-CoverageGate.ps1", "build: no step runs Test-CoverageGate.ps1 -SelfTest")]
	[InlineData("build", "  build:", "  compile:", "build: the job is missing")]
	[InlineData("coverage-gate", "    needs: [test-a, test-b]", "    needs: [test-a]", "coverage-gate: does not wait for 'test-b'")]
	[InlineData("coverage-gate", "    needs: [test-a, test-b]", "", "coverage-gate: does not wait for 'test-a'")]
	[InlineData("coverage-gate", "          ./scripts/pwsh/Test-CoverageGate.ps1 @arguments", "          echo skipped", "coverage-gate: no step runs Test-CoverageGate.ps1 @arguments")]
	[InlineData("coverage-gate", "          pattern: coverage-*", "          pattern: results-*", "coverage-gate: no step downloads 'pattern: coverage-*'")]
	[InlineData("coverage-gate", "  coverage-gate:", "  gate:", "coverage-gate: the job is missing")]
	[InlineData("pack", "    needs: [test-a, test-b, coverage-gate]", "    needs: [test-a, test-b]", "pack: does not wait for 'coverage-gate'")]
	[InlineData("pack", "  pack:", "  publish:", "pack: the job is missing")]
	[InlineData("test-a", "          path: artifacts/coverage", "          path: artifacts/test-results", "test-a: runs a coverage leg but no step uploads 'path: artifacts/coverage'")]
	[InlineData("test-b", "          path: artifacts/coverage", "", "test-b: runs a coverage leg but no step uploads 'path: artifacts/coverage'")]
	[InlineData("test-b", "          name: leg-b", "          name: leg-a", "the leg 'leg-a' is named by 2 steps")]
	[InlineData("test-b", "          name: leg-b", "          name: Leg_B", "the leg 'Leg_B' is not lower-case words joined by hyphens")]
	public void Rules_ReportAWorkflowWhoseGateIsUnwiredOrWhoseLegIsSpoiled(string job, string find, string replacement, string expected)
	{
		// Arrange
		string workflow = Mutate(job, find, replacement);

		// Act
		List<string> violations = FindWorkflowViolations(workflow);

		// Assert
		Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflow): switching coverage off in a leg that feeds a package, and misspelling a feed in the thresholds, are each reported against the very text that CI runs.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealWorkflowWhenALegLosesCoverageOrAFeedIsMisspelled()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string workflow = ReadWorkflow(repositoryRoot);
		Dictionary<string, List<string>> feeds = FeedsOf(ReadThresholds(repositoryRoot));
		string firstFeed = feeds.Values.SelectMany(static list => list).Order(StringComparer.Ordinal).First();
		string withoutCoverage = WithoutCoverageOf(workflow, firstFeed);
		Dictionary<string, List<string>> misspelled = feeds.ToDictionary(static pair => pair.Key, pair => pair.Value.Select(feed => feed == firstFeed ? feed + "x" : feed).ToList(), StringComparer.Ordinal);

		// Act
		List<string> unfed = FindFeedsWithoutLegs(feeds, CoverageLegsOf(withoutCoverage));
		List<string> misspelledFeeds = FindFeedsWithoutLegs(misspelled, CoverageLegsOf(workflow));
		List<string> unreadLegs = FindLegsWithoutFeeds(misspelled, CoverageLegsOf(workflow));

		// Assert
		Assert.Empty(FindFeedsWithoutLegs(feeds, CoverageLegsOf(workflow)));
		Assert.Empty(FindLegsWithoutFeeds(feeds, CoverageLegsOf(workflow)));
		Assert.NotEqual(workflow, withoutCoverage);
		Assert.Contains(unfed, violation => violation.Contains($"the leg '{firstFeed}' has no step", StringComparison.Ordinal));
		Assert.Contains(misspelledFeeds, violation => violation.Contains($"the leg '{firstFeed}x' has no step", StringComparison.Ordinal));
		Assert.Contains(unreadLegs, violation => violation.Contains($"the leg '{firstFeed}' feeds no package", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflow): removing the self-test step from the build job, the gate from the pack job's needs, or a host job from the gate's needs turns the rule red on the text that CI runs.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealWorkflowWhenTheGateIsUnwired()
	{
		// Arrange
		string workflow = ReadWorkflow(ProjectReferenceGraph.Instance.RepositoryRoot);
		string withoutSelfTest = workflow.Replace(SELF_TEST_COMMAND, "Validate-FileFormat.ps1", StringComparison.Ordinal);
		string packWithoutGate = ReplaceNeedsOf(workflow, PACK_JOB, GATE_JOB);
		string gateWithoutHosts = ReplaceNeedsOf(workflow, GATE_JOB, null);

		// Act
		List<string> selfTestViolations = FindWorkflowViolations(withoutSelfTest);
		List<string> packViolations = FindWorkflowViolations(packWithoutGate);
		List<string> gateViolations = FindWorkflowViolations(gateWithoutHosts);

		// Assert
		Assert.Empty(FindWorkflowViolations(workflow));
		Assert.NotEqual(workflow, withoutSelfTest);
		Assert.NotEqual(workflow, packWithoutGate);
		Assert.NotEqual(workflow, gateWithoutHosts);
		Assert.Contains(selfTestViolations, static violation => violation.StartsWith("build: no step runs", StringComparison.Ordinal));
		Assert.Contains(packViolations, static violation => violation.StartsWith("pack: does not wait for 'coverage-gate'", StringComparison.Ordinal));
		Assert.Contains(gateViolations, static violation => violation.StartsWith("coverage-gate: does not wait for", StringComparison.Ordinal));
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
				root.Delete(recursive: true);
			}
		}
	}
}
