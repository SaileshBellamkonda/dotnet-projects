// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The CI timeouts of the live tier: the jobs that deploy real labs, <c>test-clab</c>, <c>test-clab-dtfx</c> and
/// <c>test-live</c>, end after a bound instead of hanging until the platform's six hours. See <see cref="CiTimeoutRules"/> for
/// the shape that the rules pin and for how the workflow is read.
/// </summary>
/// <remarks>
/// <para>
/// The controls below feed a sample workflow, and mutations of it and of the real workflow, to the same rule function, so a
/// rule that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiTimeoutTests
{
	/// <summary>
	/// A workflow of the shape the rules expect: two matrix jobs whose timeout is an expression of their entries, a single lab job
	/// with a literal timeout, and jobs that do not run labs. A comment names a lab filter, and one job excludes the labs; neither
	/// makes a lab job.
	/// </summary>
	private static readonly string[] _sampleLines =
	[
		"name: Sample",
		"jobs:",
		"  build:",
		"    timeout-minutes: 30",
		"    steps:",
		"      - run: echo built",
		"        # filter: --filter-trait Lab=OnlyInAComment",
		"  test-clab:",
		"    runs-on: ubuntu-24.04",
		"    timeout-minutes: ${{ matrix.timeout }}",
		"    strategy:",
		"      matrix:",
		"        include:",
		"          - lab: vyos",
		"            filter: --filter-trait Lab=VyOS",
		"            timeout: 30",
		"          - lab: other",
		"            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated",
		"            timeout: 35",
		"    steps:",
		"      - uses: ./.github/actions/dotnet-test",
		"        with:",
		"          filter: ${{ matrix.filter }}",
		"  test-clab-dtfx:",
		"    runs-on: ubuntu-24.04",
		"    timeout-minutes: ${{ matrix.timeout }}",
		"    strategy:",
		"      matrix:",
		"        include:",
		"          - lab: vyos",
		"            filter: --filter-trait Lab=VyOS",
		"            timeout: 40",
		"          - lab: other",
		"            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated",
		"            timeout: 25",
		"    steps:",
		"      - uses: ./.github/actions/dotnet-test",
		"        with:",
		"          filter: ${{ matrix.filter }}",
		"  test-live:",
		"    timeout-minutes: 25",
		"    steps:",
		"      - uses: ./.github/actions/dotnet-test",
		"        with:",
		"          filter: --filter-trait Category=ContainerLab",
		"  test-integration:",
		"    timeout-minutes: 45",
		"    steps:",
		"      - uses: ./.github/actions/dotnet-test",
		"        with:",
		"          filter: --filter-trait Category=Docker --filter-not-trait Category=ContainerLab",
	];

	/// <summary>
	/// Verifies that the lab jobs of the real workflow are bounded: <c>test-live</c> by a literal, the matrix jobs by their
	/// matrix, every value a positive whole number, and that no other job selects the lab tier.
	/// </summary>
	[Fact]
	public void LabJobs_OfTheWorkflow_HaveATimeout()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiTimeoutRules.FindViolations(workflow);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("CI timeouts of the live tier", violations));
	}

	/// <summary>
	/// Verifies that the reader finds what the rules judge in the real workflow: the lab jobs and no others, the matrix of each
	/// matrix job with its entries, and the literal timeout of <c>test-live</c>.
	/// </summary>
	[Fact]
	public void Reader_FindsTheLabJobsAndTheMatrixOfTheRealWorkflow()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		Dictionary<string, WorkflowJob> jobs = CiTimeoutRules.ReadJobs(workflow);

		// Assert
		Assert.True(jobs.ContainsKey("build") && jobs.ContainsKey("test-nettiller-standalone") && jobs.ContainsKey("test-nettiller-workflow") && jobs.ContainsKey("test-nettiller-dtfx"));
		Assert.Equal(["test-clab", "test-clab-dtfx", "test-live"], jobs.Values.Where(static job => job.RunsLabs).Select(static job => job.Name).Order(StringComparer.Ordinal));
		Assert.All(
			CiTimeoutRules.MatrixJobs,
			name =>
			{
				Assert.True(CiTimeoutRules.IsMatrixExpression(jobs[name].TimeoutMinutes ?? string.Empty), $"{name} has no matrix expression as its timeout.");
				Assert.True(jobs[name].Matrix.Count >= 4, $"{name} has only {jobs[name].Matrix.Count} matrix entries.");
				Assert.All(jobs[name].Matrix, static entry => Assert.True(entry.ContainsKey("lab") && entry.ContainsKey("filter") && entry.ContainsKey("timeout")));
			});
		Assert.True(CiTimeoutRules.IsPositiveNumber(jobs[CiTimeoutRules.SINGLE_JOB].TimeoutMinutes ?? string.Empty));
	}

	/// <summary>
	/// Verifies that the legs of <c>test-live</c> split the live tier by lab family without a gap: the RouterOS family has a leg of its own that selects it alone, and the catch-all leg selects the whole tier
	/// except that family, so a router class is run by exactly one leg.
	/// </summary>
	[Fact]
	public void LiveLegs_OfTheRealWorkflow_SplitTheTierByLabFamily()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		WorkflowJob live = CiTimeoutRules.ReadJobs(workflow)[CiTimeoutRules.SINGLE_JOB];
		Dictionary<string, string> filters = live.Matrix.ToDictionary(static entry => entry["lab"], static entry => entry["filter"], StringComparer.Ordinal);

		// Assert
		Assert.Equal(["mikrotik", "other"], filters.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("--filter-trait Lab=MikroTik", filters["mikrotik"]);
		Assert.Equal("--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", filters["other"]);
	}

	/// <summary>
	/// Verifies that every lab job of the real workflow runs each lab family exactly once: a leg that selects one family alone has its exclusion in the catch-all leg of the same job, and the catch-all excludes nothing
	/// that has no leg. A family added to one side only would run twice, or not at all.
	/// </summary>
	[Fact]
	public void LabLegs_OfTheRealWorkflow_AreExcludedFromTheCatchAllLegOfTheirJob()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(workflow);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("lab legs and the exclusions of the catch-all leg", violations));
	}

	/// <summary>
	/// Verifies the families that the matrix jobs of the real workflow give a leg of their own: the Workflow and the Durable Task lab tiers both split out RouterOS, SR Linux, VyOS and the mixed lab, so a lab family
	/// that is dropped from one job turns this red.
	/// </summary>
	/// <param name="job">The matrix job.</param>
	[Theory]
	[InlineData("test-clab")]
	[InlineData("test-clab-dtfx")]
	public void LabLegs_OfTheRealMatrixJobs_NameTheHeavyFamiliesAndTheCatchAll(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();

		// Act
		WorkflowJob lab = CiTimeoutRules.ReadJobs(workflow)[job];
		Dictionary<string, string> filters = lab.Matrix.ToDictionary(static entry => entry["lab"], static entry => entry["filter"], StringComparer.Ordinal);

		// Assert
		Assert.Equal(["mikrotik", "mixed", "other", "srlinux", "vyos"], filters.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("--filter-trait Lab=MikroTik", filters["mikrotik"]);
		Assert.Equal("--filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Mixed --filter-not-trait Lab=SrLinux --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", filters["other"]);
	}

	/// <summary>
	/// Control (mutations of the sample): a leg without its exclusion, an exclusion without a leg, a second catch-all, a leg that names two families and a duplicate leg are each reported, and the report names the job.
	/// </summary>
	/// <param name="job">The job of the sample whose lines are searched.</param>
	/// <param name="find">The line of that job to replace.</param>
	/// <param name="replacement">The line that replaces it.</param>
	/// <param name="expected">A part of the message the change must cause.</param>
	[Theory]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=Gated", "test-clab: the leg 'vyos' runs Lab=VyOS, but the catch-all leg 'other' has no --filter-not-trait Lab=VyOS")]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=Vyos --filter-not-trait Lab=Gated", "test-clab: the leg 'vyos' runs Lab=VyOS, but the catch-all leg 'other' has no --filter-not-trait Lab=VyOS")]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated --filter-not-trait Lab=Ghost", "test-clab: the catch-all leg 'other' excludes Lab=Ghost, which has no leg of its own")]
	[InlineData("test-clab-dtfx", "            filter: --filter-trait Lab=VyOS", "            filter: --filter-trait Category=ContainerLab --filter-trait Lab=VyOS", "test-clab-dtfx: the matrix has 2 legs that select --filter-trait Category=ContainerLab")]
	[InlineData("test-clab-dtfx", "            filter: --filter-trait Lab=VyOS", "            filter: --filter-trait Lab=VyOS --filter-trait Lab=Mixed", "test-clab-dtfx: the leg 'vyos' has the filter '--filter-trait Lab=VyOS --filter-trait Lab=Mixed'")]
	[InlineData("test-clab-dtfx", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-not-trait Lab=VyOS", "test-clab-dtfx: the matrix has 0 legs that select --filter-trait Category=ContainerLab")]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS", "test-clab: the catch-all leg 'other' has no --filter-not-trait Lab=Gated")]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gate", "test-clab: the catch-all leg 'other' has no --filter-not-trait Lab=Gated")]
	[InlineData("test-clab", "            filter: --filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "            filter: --filter-trait Category=ContainerLab --filter-trait Lab=Gated --filter-not-trait Lab=VyOS --filter-not-trait Lab=Gated", "test-clab: the leg 'other' selects Lab=Gated with --filter-trait")]
	[InlineData("test-clab-dtfx", "            filter: --filter-trait Lab=VyOS", "            filter: --filter-trait Lab=Gated", "test-clab-dtfx: the leg 'vyos' selects Lab=Gated with --filter-trait")]
	[InlineData("test-clab-dtfx", "            filter: --filter-trait Lab=VyOS", "            filter: --filter-trait Lab=VyOS --filter-trait Lab=Gated", "test-clab-dtfx: the leg 'vyos' selects Lab=Gated with --filter-trait")]
	public void LabSplit_ReportsAMatrixWhoseLegsAndExclusionsDisagree(string job, string find, string replacement, string expected)
	{
		// Arrange
		string workflow = Mutate(job, find, replacement);

		// Act
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(workflow);

		// Assert
		Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (positive): the sample, whose legs and exclusions agree, has no split violation, so the reports of the mutations are caused by the change made to it.
	/// </summary>
	[Fact]
	public void LabSplit_AcceptsAMatrixWhoseLegsAndExclusionsAgree()
	{
		// Arrange
		string workflow = Sample();

		// Act
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(workflow);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control (mutation of the real workflow): dropping the exclusion of RouterOS from the catch-all leg of any lab job, or the RouterOS leg itself, turns the rule red on the very text that CI runs.
	/// </summary>
	/// <param name="job">The job whose catch-all leg loses the exclusion.</param>
	[Theory]
	[InlineData("test-clab")]
	[InlineData("test-clab-dtfx")]
	[InlineData("test-live")]
	public void LabSplit_RealWorkflowWithoutTheMikroTikExclusion_IsReportedForTheJob(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();
		string mutated = WithoutFamilyExclusionAfter(workflow, $"  {job}:", "MikroTik");

		// Act
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.Contains(violations, violation => violation.StartsWith($"{job}: the leg 'mikrotik' runs Lab=MikroTik", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutation of the real workflow): dropping the exclusion of the family that CI never runs from the catch-all leg of any lab job turns the split rule red on the very text that CI runs.
	/// </summary>
	/// <param name="job">The job whose catch-all leg loses the exclusion.</param>
	[Theory]
	[InlineData("test-clab")]
	[InlineData("test-clab-dtfx")]
	[InlineData("test-live")]
	public void LabSplit_RealWorkflowWithoutTheGatedExclusion_IsReportedForTheJob(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();
		string mutated = WithoutFamilyExclusionAfter(workflow, $"  {job}:", "Gated");

		// Act
		List<string> violations = CiTimeoutRules.FindLabSplitViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.Contains(violations, violation => violation.StartsWith($"{job}: the catch-all leg 'other' has no --filter-not-trait Lab=Gated", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (positive): a workflow of the right shape has no violation, so the reports below are caused by the change made to
	/// it. A comment that names a lab filter, and a filter that excludes the labs, are not lab jobs.
	/// </summary>
	[Fact]
	public void Rules_AcceptAWorkflowOfTheRightShape()
	{
		// Arrange
		string workflow = Sample();

		// Act
		List<string> violations = CiTimeoutRules.FindViolations(workflow);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control (mutations of the sample): each change that removes or spoils a timeout, drops a lab job, or adds a lab job is
	/// reported, and the report names the job.
	/// </summary>
	/// <param name="job">The job of the sample whose lines are searched.</param>
	/// <param name="find">The line of that job to replace.</param>
	/// <param name="replacement">The line that replaces it; empty removes the line.</param>
	/// <param name="expected">A part of the message the change must cause.</param>
	[Theory]
	[InlineData("test-clab", "            timeout: 30", "", "test-clab: matrix entry 'vyos' has no timeout")]
	[InlineData("test-clab", "            timeout: 35", "            timeout: soon", "test-clab: matrix entry 'other' has timeout 'soon'")]
	[InlineData("test-clab", "            timeout: 35", "            timeout: 0", "test-clab: matrix entry 'other' has timeout '0'")]
	[InlineData("test-clab", "            timeout: 35", "            timeout: -5", "test-clab: matrix entry 'other' has timeout '-5'")]
	[InlineData("test-clab", "    timeout-minutes: ${{ matrix.timeout }}", "", "test-clab: has no timeout-minutes")]
	[InlineData("test-clab", "    timeout-minutes: ${{ matrix.timeout }}", "    timeout-minutes: ${{ matrix.minutes }}", "test-clab: matrix entry 'vyos' has no minutes")]
	[InlineData("test-clab", "    timeout-minutes: ${{ matrix.timeout }}", "    timeout-minutes: forever", "test-clab: timeout-minutes 'forever' is not a positive whole number or an expression of the matrix")]
	[InlineData("test-clab-dtfx", "            timeout: 40", "", "test-clab-dtfx: matrix entry 'vyos' has no timeout")]
	[InlineData("test-clab-dtfx", "            timeout: 25", "            timeout: 0", "test-clab-dtfx: matrix entry 'other' has timeout '0'")]
	[InlineData("test-clab-dtfx", "    timeout-minutes: ${{ matrix.timeout }}", "", "test-clab-dtfx: has no timeout-minutes")]
	[InlineData("test-clab-dtfx", "    timeout-minutes: ${{ matrix.timeout }}", "    timeout-minutes: 0", "test-clab-dtfx: timeout-minutes '0' is not a positive whole number or an expression of the matrix")]
	[InlineData("test-clab-dtfx", "  test-clab-dtfx:", "  test-dtfx-lab:", "test-clab-dtfx: the job is missing")]
	[InlineData("test-live", "    timeout-minutes: 25", "", "test-live: has no timeout-minutes")]
	[InlineData("test-live", "    timeout-minutes: 25", "    timeout-minutes: 0", "test-live: timeout-minutes '0' is not a positive whole number")]
	[InlineData("test-live", "    timeout-minutes: 25", "    timeout-minutes: ${{ matrix.timeout }}", "test-live: timeout-minutes '${{ matrix.timeout }}' is not a positive whole number")]
	[InlineData("test-live", "  test-live:", "  test-lab:", "test-live: the job is missing")]
	[InlineData("test-live", "          filter: --filter-trait Category=ContainerLab", "          filter: --filter-trait Category=Docker", "test-live: the job selects no lab")]
	[InlineData("test-integration", "          filter: --filter-trait Category=Docker --filter-not-trait Category=ContainerLab", "          filter: --filter-trait Lab=SrLinux", "test-integration: runs a lab filter")]
	[InlineData("test-integration", "          filter: --filter-trait Category=Docker --filter-not-trait Category=ContainerLab", "          filter: --filter-trait Category=ContainerLab", "test-integration: runs a lab filter")]
	[InlineData("test-integration", "          filter: --filter-trait Category=Docker --filter-not-trait Category=ContainerLab", "          filter: --filter-trait \"Category=ContainerLab\"", "test-integration: runs a lab filter")]
	public void Rules_ReportAWorkflowWhoseTimeoutIsMissingOrSpoiled(string job, string find, string replacement, string expected)
	{
		// Arrange
		string workflow = Mutate(job, find, replacement);

		// Act
		List<string> violations = CiTimeoutRules.FindViolations(workflow);

		// Assert
		Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflow): removing the timeout of one matrix entry of either matrix job, or the timeout
	/// of <c>test-live</c>, turns the rule red on the very text that CI runs.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealWorkflowWhenATimeoutIsRemoved()
	{
		// Arrange
		string workflow = ReadWorkflow();
		string withoutEntryTimeout = WithoutFirstLineAfter(workflow, "  test-clab:", "timeout:");
		string withoutDtfxEntryTimeout = WithoutFirstLineAfter(workflow, "  test-clab-dtfx:", "timeout:");
		string withoutLiveTimeout = WithoutFirstLineAfter(workflow, "  test-live:", "timeout-minutes:");

		// Act
		List<string> entryViolations = CiTimeoutRules.FindViolations(withoutEntryTimeout);
		List<string> dtfxEntryViolations = CiTimeoutRules.FindViolations(withoutDtfxEntryTimeout);
		List<string> liveViolations = CiTimeoutRules.FindViolations(withoutLiveTimeout);

		// Assert
		Assert.Empty(CiTimeoutRules.FindViolations(workflow));
		Assert.NotEqual(workflow, withoutEntryTimeout);
		Assert.NotEqual(workflow, withoutDtfxEntryTimeout);
		Assert.NotEqual(workflow, withoutLiveTimeout);
		Assert.Contains(entryViolations, static violation => violation.StartsWith("test-clab: matrix entry", StringComparison.Ordinal));
		Assert.Contains(dtfxEntryViolations, static violation => violation.StartsWith("test-clab-dtfx: matrix entry", StringComparison.Ordinal));
		Assert.Contains(liveViolations, static violation => violation.StartsWith("test-live: has no timeout-minutes", StringComparison.Ordinal));
	}

	/// <summary>
	/// The real workflow keeps the lab tier out of every filter of the NetTiller integration jobs.
	/// </summary>
	[Fact]
	public void LabExclusion_RealWorkflow_IsInEveryFilterOfTheIntegrationJobs()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiTimeoutRules.FindLabExclusionViolations(workflow);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control (mutations of the real workflow): dropping the exclusion from the first filter that carries it, in any of these jobs, turns the rule red.
	/// </summary>
	/// <param name="job">The job whose filter loses the exclusion.</param>
	[Theory]
	[InlineData("test-nettiller-standalone")]
	[InlineData("test-nettiller-workflow")]
	[InlineData("test-nettiller-dtfx")]
	[InlineData("test-nettiller-workflow-docker")]
	[InlineData("test-nettiller-dtfx-docker")]
	public void LabExclusion_RealWorkflowWithoutTheExclusion_IsReportedForTheJob(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();
		string mutated = WithoutLabExclusionAfter(workflow, $"  {job}:");

		// Act
		List<string> violations = CiTimeoutRules.FindLabExclusionViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.Contains(violations, violation => violation.StartsWith($"{job}: the filter", StringComparison.Ordinal));
	}

	/// <summary>
	/// A sample job whose filter lacks the exclusion, has no filter or is missing is reported; a job whose filters all carry it is accepted.
	/// </summary>
	/// <param name="workflow">The sample workflow.</param>
	/// <param name="expected">A part of the message the sample must cause; empty when none is expected.</param>
	[Theory]
	[InlineData("jobs:\n  test-a:\n    steps:\n      - with:\n          filter: --filter-trait Category=Docker\n", "test-a: the filter '--filter-trait Category=Docker'")]
	[InlineData("jobs:\n  test-a:\n    steps:\n      - with:\n          project: x\n", "test-a: the job has no filter line")]
	[InlineData("jobs:\n  test-b:\n    steps:\n      - with:\n          filter: --filter-trait Category=Docker\n", "test-a: the job is missing")]
	[InlineData("jobs:\n  test-a:\n    steps:\n      - with:\n          filter: --filter-trait Category=Docker --filter-not-trait Category=ContainerLab\n      - with:\n          filter: --filter-not-trait Category=ContainerLab\n", "")]
	public void LabExclusion_Sample_IsJudgedPerFilterLine(string workflow, string expected)
	{
		// Arrange
		Assert.NotNull(workflow);
		Assert.NotNull(expected);

		// Act
		List<string> violations = CiTimeoutRules.FindLabExclusionViolations(workflow, ["test-a"]);

		// Assert
		if (expected.Length == 0)
		{
			Assert.Empty(violations);
		}
		else
		{
			Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Reads the text of the real workflow.
	/// </summary>
	/// <returns>The text of the workflow file.</returns>
	private static string ReadWorkflow() => RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, CiTimeoutRules.WORKFLOW) ?? string.Empty;

	/// <summary>
	/// Joins the lines of the sample workflow.
	/// </summary>
	/// <returns>The sample as workflow text.</returns>
	private static string Sample() => string.Join('\n', _sampleLines);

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
	/// Removes the lab exclusion from the first <c>filter:</c> line below a header line that contains it.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="header">The exact text of the key line of the job.</param>
	/// <returns>The workflow with that one filter changed, or unchanged when the header or the filter is missing.</returns>
	private static string WithoutLabExclusionAfter(string workflow, string header)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), header, StringComparison.Ordinal));
		int at = start < 0
			? -1
			: lines.FindIndex(start + 1, static line => line.TrimStart().StartsWith("filter:", StringComparison.Ordinal) && line.Contains(CiTimeoutRules.LAB_EXCLUSION, StringComparison.Ordinal));
		if (at >= 0)
		{
			lines[at] = lines[at].Replace(" " + CiTimeoutRules.LAB_EXCLUSION, string.Empty, StringComparison.Ordinal);
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Removes <c>--filter-not-trait Lab=X</c> from the first <c>filter:</c> line below a header line that contains it.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="header">The exact text of the key line of the job.</param>
	/// <param name="family">The lab family whose exclusion is removed.</param>
	/// <returns>The workflow with that one filter changed, or unchanged when the header or the filter is missing.</returns>
	private static string WithoutFamilyExclusionAfter(string workflow, string header, string family)
	{
		string exclusion = $" --filter-not-trait Lab={family}";
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), header, StringComparison.Ordinal));
		int at = start < 0
			? -1
			: lines.FindIndex(start + 1, line => line.TrimStart().StartsWith("filter:", StringComparison.Ordinal) && line.Contains(exclusion, StringComparison.Ordinal));
		if (at >= 0)
		{
			lines[at] = lines[at].Replace(exclusion, string.Empty, StringComparison.Ordinal);
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Removes the first line below a header line whose text starts with a prefix.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="header">The exact text of the header line, for example the key line of a job.</param>
	/// <param name="prefix">The start of the line to remove, after its indentation.</param>
	/// <returns>The workflow without that line, or unchanged when the header or the line is missing.</returns>
	private static string WithoutFirstLineAfter(string workflow, string header, string prefix)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), header, StringComparison.Ordinal));
		int at = start < 0 ? -1 : lines.FindIndex(start + 1, line => line.TrimStart().StartsWith(prefix, StringComparison.Ordinal));
		if (at >= 0)
		{
			lines.RemoveAt(at);
		}

		return string.Join('\n', lines);
	}
}
