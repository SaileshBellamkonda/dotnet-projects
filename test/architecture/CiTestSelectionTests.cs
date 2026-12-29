// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// What CI selects from the lab projects: the opt-in tier (<c>Lab=Gated</c>, the classes whose images come from a vendor account) must not be run by any test step of the workflow. See
/// <see cref="CiTestSelectionRules"/> for the semantics of the filter that the rule evaluates and for why it judges the steps of the lab projects only.
/// </summary>
/// <remarks>
/// The controls below feed filters, sample workflows and mutations of the real workflow to the same rule function, so a rule that stopped matching turns the suite red.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class CiTestSelectionTests
{
	private const string LAB_PROJECT = "test/lab/Lab.Tests.csproj";

	private const string UNIT_PROJECT = "test/unit/Unit.Tests.csproj";

	private const string GATED_EXCLUSION = " --filter-not-trait Lab=Gated";

	/// <summary>
	/// Verifies that no test step of a lab project in the real workflow selects a class with <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=Gated</c>.
	/// </summary>
	[Fact]
	public void TestSteps_OfTheRealWorkflow_NeverSelectAGatedClass()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(workflow);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test steps of the lab projects that would run a Gated class", violations));
	}

	/// <summary>
	/// Verifies that the reader finds every test step of the real workflow (one per <c>dotnet-test</c> action), the legs of the three lab jobs, and a step for each lab project.
	/// </summary>
	[Fact]
	public void Reader_FindsEveryTestStepAndTheLegsOfTheRealWorkflow()
	{
		// Arrange
		string workflow = ReadWorkflow();
		int actionSteps = workflow.Split('\n').Count(static line => string.Equals(line.Trim(), "uses: ./.github/actions/dotnet-test", StringComparison.Ordinal));

		// Act
		List<WorkflowTestStep> steps = CiTestSelectionRules.ReadSteps(workflow);

		// Assert
		Assert.True(actionSteps > 50, $"The workflow has only {actionSteps} steps that use the test action.");
		Assert.Equal(actionSteps, steps.Select(static step => (step.Job, step.Name)).Distinct().Count());
		Assert.All(steps, static step => Assert.False(step.Direct));
		Assert.Equal(["mikrotik", "mixed", "other", "srlinux", "vyos"], LegsOf(steps, "test-clab-dtfx").Order(StringComparer.Ordinal));
		Assert.Equal(["mikrotik", "mixed", "other", "srlinux", "vyos"], LegsOf(steps, "test-clab").Order(StringComparer.Ordinal));
		Assert.Equal(["mikrotik", "other"], LegsOf(steps, CiTimeoutRules.SINGLE_JOB).Order(StringComparer.Ordinal));
		Assert.All(CiTestSelectionRules.LabTestProjects, project => Assert.Contains(steps, step => string.Equals(step.Project, project, StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the list of lab projects is true to the sources: a test project has a class with the trait attribute for the category <c>ContainerLab</c> exactly when it is in the list, so the rule judges the
	/// steps of every project that could hold a Gated class and of no other.
	/// </summary>
	[Fact]
	public void LabTestProjects_AreTheProjectsWithAContainerLabClass()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = CiTestSelectionRules.FindLabProjectViolations(root);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("lab projects and the sources", violations));
	}

	/// <summary>
	/// Control (fixture): the scan for the trait attribute reads the syntax tree, so the attribute counts in code (alone or in a list, with a namespace-qualified name) and the same words in a comment, a documentation
	/// comment, a string or another category do not.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="found">Whether the scan must find the attribute.</param>
	[Theory]
	[InlineData("[Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("[Collection(\"x\"), Xunit.Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("[TraitAttribute(\"Category\", \"ContainerLab\")]\npublic class A { }", true)]
	[InlineData("/// <summary>[Trait(\"Category\", \"ContainerLab\")]</summary>\npublic class A { }", false)]
	[InlineData("// [Trait(\"Category\", \"ContainerLab\")]\npublic class A { }", false)]
	[InlineData("public class A { public const string TEXT = \"[Trait(\\\"Category\\\", \\\"ContainerLab\\\")]\"; }", false)]
	[InlineData("[Trait(\"Category\", \"Docker\")]\npublic class A { }", false)]
	[InlineData("[Trait(\"Lab\", \"ContainerLab\")]\npublic class A { }", false)]
	public void HasContainerLabTrait_ReadsTheSyntaxTreeAndNotTheText(string source, bool found)
	{
		// Arrange
		Assert.NotNull(source);

		// Act
		bool result = CiTestSelectionRules.HasContainerLabTrait(source);

		// Assert
		Assert.Equal(found, result);
	}

	/// <summary>
	/// Verifies the semantics of the filter against a class with <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=Gated</c>: repeated <c>--filter-trait</c> options are alternatives, a matching
	/// <c>--filter-not-trait</c> leaves the class out, and a filter without a <c>--filter-trait</c> option (or none at all) selects what is not excluded.
	/// </summary>
	/// <param name="options">The filter options.</param>
	/// <param name="selected">Whether the class is selected.</param>
	[Theory]
	[InlineData("", true)]
	[InlineData("--filter-not-trait Category=Docker", false)]
	[InlineData("--filter-not-trait Category=Slow", true)]
	[InlineData("--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=Docker", true)]
	[InlineData("--filter-trait Category=ContainerLab", true)]
	[InlineData("--filter-trait Category=Slow", false)]
	[InlineData("--filter-trait Category=Slow --filter-trait Lab=Gated", true)]
	[InlineData("--filter-trait Lab=Gated", true)]
	[InlineData("--filter-trait Lab=MikroTik", false)]
	[InlineData("--filter-trait Lab=gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=Slow --filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik", true)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=VyOS --filter-not-trait Lab=Mixed --filter-not-trait Lab=SrLinux --filter-not-trait Lab=MikroTik", true)]
	[InlineData("--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-trait Lab=Gated --filter-not-trait Lab=Gated", false)]
	[InlineData("--filter-trait Category=Docker --filter-not-trait \"Lab=Gated\"", true)]
	[InlineData("--filter-trait \"Category=Docker\"", true)]
	public void Evaluate_AppliesTheSemanticsOfTheRunner(string options, bool selected)
	{
		// Arrange
		Assert.NotNull(options);
		(string Name, string Value)[] traits = CiTestSelectionRules.ClassTraits("Gated");

		// Act
		SelectionResult result = CiTestSelectionRules.Evaluate(options, traits);

		// Assert
		Assert.Equal(selected ? SelectionVerdict.Selected : SelectionVerdict.NotSelected, result.Verdict);
	}

	/// <summary>
	/// Verifies that a step without a filter at all selects the class, and that an option the rule does not evaluate is reported instead of passed.
	/// </summary>
	/// <param name="options">The filter options; <see langword="null"/> is a step without a filter.</param>
	/// <param name="verdict">The name of the expected <see cref="SelectionVerdict"/>.</param>
	[Theory]
	[InlineData(null, "Selected")]
	[InlineData("--filter-class Foo", "Unjudgeable")]
	[InlineData("--filter-trait", "Unjudgeable")]
	[InlineData("--filter-trait Category", "Unjudgeable")]
	[InlineData("--filter-not-trait =Docker", "Unjudgeable")]
	[InlineData("--treenode-filter /*/*/*/*", "Unjudgeable")]
	[InlineData("--no-restore --filter-trait Lab=MikroTik", "NotSelected")]
	public void Evaluate_JudgesAMissingFilterAndReportsAnOptionItDoesNotKnow(string? options, string verdict)
	{
		// Arrange
		(string Name, string Value)[] traits = CiTestSelectionRules.ClassTraits("Gated");

		// Act
		SelectionResult result = CiTestSelectionRules.Evaluate(options, traits);

		// Assert
		SelectionVerdict expected = Enum.Parse<SelectionVerdict>(verdict);
		Assert.Equal(expected, result.Verdict);
		Assert.Equal(expected == SelectionVerdict.Unjudgeable, result.Reason is not null);
	}

	/// <summary>
	/// Control (fixture): the filter of a step of a lab project is reported when it would select a Gated class and accepted when it excludes the family. A step of a project that holds no lab class is not judged,
	/// whatever its filter is.
	/// </summary>
	/// <param name="project">The test project of the step.</param>
	/// <param name="filter">The filter line of the step; empty leaves the step without one.</param>
	/// <param name="reported">Whether the rule must report the step.</param>
	[Theory]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait Category=ContainerLab", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait Lab=Gated", false)]
	[InlineData(LAB_PROJECT, "--filter-not-trait Category=Docker", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated", false)]
	[InlineData(LAB_PROJECT, "--filter-trait Lab=Gated", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Lab=MikroTik", false)]
	[InlineData(LAB_PROJECT, "", true)]
	[InlineData(LAB_PROJECT, "--filter-class Foo", true)]
	[InlineData(LAB_PROJECT, "--filter-trait Category=Docker --filter-not-trait \"Lab=Gated\"", true)]
	[InlineData(LAB_PROJECT, "${{ inputs.filter }}", true)]
	[InlineData(UNIT_PROJECT, "", false)]
	[InlineData(UNIT_PROJECT, "--filter-trait Category=Docker", false)]
	public void Rule_JudgesTheFilterOfAStepOfALabProject(string project, string filter, bool reported)
	{
		// Arrange
		Assert.NotNull(project);
		Assert.NotNull(filter);
		string workflow = Workflow(
			"  test-a:",
			"    steps:",
			"      - name: Checkout",
			"        uses: actions/checkout@v7",
			"      - name: Tests",
			"        uses: ./.github/actions/dotnet-test",
			"        with:",
			$"          project: {project}",
			filter.Length == 0 ? "          name: tests" : $"          filter: {filter}");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(workflow, [LAB_PROJECT]);

		// Assert
		Assert.Equal(reported, violations.Count > 0);
		Assert.All(violations, static violation => Assert.StartsWith("test-a: the step 'Tests'", violation, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (fixture): the message of a step that would select a Gated class names the job, the step, the project, the filter and the option that fixes it.
	/// </summary>
	[Fact]
	public void Rule_NamesTheStepTheFilterAndTheFix()
	{
		// Arrange
		string workflow = Workflow(
			"  test-a:",
			"    steps:",
			"      - name: Tests (Docker)",
			"        uses: ./.github/actions/dotnet-test",
			"        with:",
			$"          project: {LAB_PROJECT}",
			"          filter: --filter-trait Category=Docker");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(workflow, [LAB_PROJECT]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"test-a: the step 'Tests (Docker)' of {LAB_PROJECT} has the filter '--filter-trait Category=Docker', which selects a class with Category=Docker, Category=ContainerLab and Lab=Gated; add --filter-not-trait Lab=Gated", violation);
	}

	/// <summary>
	/// Control (fixture): a step that reads the matrix of its job is judged once per entry, so the catch-all leg without the exclusion is reported by its name and the leg that selects one family alone is not.
	/// </summary>
	[Fact]
	public void Rule_JudgesEachLegOfAMatrixStep()
	{
		// Arrange
		string[] lines = MatrixJob("--filter-trait Category=ContainerLab --filter-not-trait Lab=One");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(Workflow(lines), [LAB_PROJECT]);
		List<string> accepted = CiTestSelectionRules.FindViolations(Workflow(MatrixJob("--filter-trait Category=ContainerLab --filter-not-trait Lab=One" + GATED_EXCLUSION)), [LAB_PROJECT]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith("test-a: the step 'Tier (${{ matrix.lab }})' [other] of ", violation, StringComparison.Ordinal);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Control (fixture): a step whose project or filter the rule cannot resolve is reported, because a rule that skipped it would pass on the step it cannot read; a step of another project with an expression is not.
	/// </summary>
	/// <param name="project">The project input.</param>
	/// <param name="filter">The filter input.</param>
	/// <param name="expected">A part of the message; empty when no message is expected.</param>
	[Theory]
	[InlineData("${{ inputs.project }}", "--filter-not-trait Lab=Gated", "which this rule cannot resolve")]
	[InlineData(LAB_PROJECT, "${{ inputs.filter }}", "has the filter '${{ inputs.filter }}', which this rule cannot resolve")]
	[InlineData(LAB_PROJECT, "${{ matrix.filter }}", "has the filter '${{ matrix.filter }}', which this rule cannot resolve")]
	[InlineData(UNIT_PROJECT, "${{ inputs.filter }}", "")]
	public void Rule_ReportsAStepThatItCannotResolve(string project, string filter, string expected)
	{
		// Arrange
		Assert.NotNull(project);
		Assert.NotNull(filter);
		Assert.NotNull(expected);
		string workflow = Workflow(
			"  test-a:",
			"    steps:",
			"      - name: Tests",
			"        uses: ./.github/actions/dotnet-test",
			"        with:",
			$"          project: {project}",
			$"          filter: {filter}");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(workflow, [LAB_PROJECT]);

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
	/// Control (fixture): a direct <c>dotnet test</c> command line of a <c>run</c> script is judged like the action, on one line or on a line continued with a backslash, and a command of another project is not.
	/// </summary>
	[Fact]
	public void Rule_JudgesADirectDotnetTestCommand()
	{
		// Arrange
		string workflow = Workflow(
			"  test-a:",
			"    steps:",
			"      - name: Inline",
			$"        run: dotnet test --project {LAB_PROJECT} -c Release --filter-trait Category=Docker",
			"      - name: Script",
			"        run: |",
			"          set -euo pipefail",
			"          dotnet restore",
			$"          dotnet test --project {LAB_PROJECT} -c Release --no-build \\",
			$"            --filter-trait Category=ContainerLab{GATED_EXCLUSION}",
			$"          dotnet test {LAB_PROJECT} --filter-trait Category=ContainerLab && echo done",
			$"          dotnet test --project {UNIT_PROJECT} -c Release");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(workflow, [LAB_PROJECT]);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("the dotnet test command of the step 'Inline'", violations[0], StringComparison.Ordinal);
		Assert.Contains("the dotnet test command of the step 'Script'", violations[1], StringComparison.Ordinal);
		Assert.Contains("'--filter-trait Category=ContainerLab'", violations[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Control (mutation of the real workflow): dropping the Gated exclusion from the catch-all leg of any lab job turns the rule red on the very text that CI runs, and the report names the job and the leg.
	/// </summary>
	/// <param name="job">The job whose catch-all leg loses the exclusion.</param>
	[Theory]
	[InlineData("test-clab")]
	[InlineData("test-clab-dtfx")]
	[InlineData("test-live")]
	public void Rule_RealWorkflowWithoutTheGatedExclusion_IsReportedForTheJobAndTheLeg(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();
		string mutated = WithoutFirstOccurrenceAfter(workflow, $"  {job}:", GATED_EXCLUSION);

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.Contains(violations, violation => violation.StartsWith($"{job}: the step ", StringComparison.Ordinal) && violation.Contains("[other]", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutation of the real workflow): dropping the lab exclusion from the Docker filter of a NetTiller integration job turns the rule red for that job, because the class then runs in a job that never meant to run labs.
	/// </summary>
	/// <param name="job">The job whose Docker filter loses the exclusion.</param>
	[Theory]
	[InlineData("test-nettiller-standalone")]
	[InlineData("test-nettiller-workflow-docker")]
	[InlineData("test-nettiller-dtfx-docker")]
	public void Rule_RealWorkflowWithTheFiltersOfAnIntegrationJobWidened_IsReportedForTheJob(string job)
	{
		// Arrange
		Assert.NotNull(job);
		string workflow = ReadWorkflow();
		string mutated = WithoutFirstOccurrenceAfter(workflow, $"  {job}:", " --filter-not-trait Category=ContainerLab", "filter: --filter-trait Category=Docker ");

		// Act
		List<string> violations = CiTestSelectionRules.FindViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.Contains(violations, violation => violation.StartsWith($"{job}: the step ", StringComparison.Ordinal));
	}

	/// <summary>
	/// Reads the text of the real workflow.
	/// </summary>
	/// <returns>The text of the workflow file.</returns>
	private static string ReadWorkflow() => RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, CiTimeoutRules.WORKFLOW) ?? string.Empty;

	/// <summary>
	/// Builds a workflow from the lines of its jobs.
	/// </summary>
	/// <param name="jobLines">The lines below <c>jobs:</c>.</param>
	/// <returns>The workflow text.</returns>
	private static string Workflow(params string[] jobLines) => string.Join('\n', ["name: Sample", "jobs:", .. jobLines]);

	/// <summary>
	/// Builds the lines of a job with a matrix of two legs and one step that reads the filter of the matrix.
	/// </summary>
	/// <param name="catchAllFilter">The filter of the catch-all leg.</param>
	/// <returns>The lines of the job.</returns>
	private static string[] MatrixJob(string catchAllFilter) =>
	[
		"  test-a:",
		"    strategy:",
		"      matrix:",
		"        include:",
		"          - lab: one",
		"            filter: --filter-trait Lab=One",
		"          - lab: other",
		$"            filter: {catchAllFilter}",
		"    steps:",
		"      - name: Tier (${{ matrix.lab }})",
		"        uses: ./.github/actions/dotnet-test",
		"        with:",
		$"          project: {LAB_PROJECT}",
		"          filter: ${{ matrix.filter }}",
	];

	/// <summary>
	/// Lists the legs that the steps of a job were expanded with.
	/// </summary>
	/// <param name="steps">The steps of the workflow.</param>
	/// <param name="job">The job.</param>
	/// <returns>The distinct legs of the steps of the job that read its matrix.</returns>
	private static IEnumerable<string> LegsOf(List<WorkflowTestStep> steps, string job) =>
		steps.Where(step => string.Equals(step.Job, job, StringComparison.Ordinal) && step.Leg is not null).Select(static step => step.Leg!).Distinct(StringComparer.Ordinal);

	/// <summary>
	/// Removes a text from the first line below a header line that contains it.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="header">The exact text of the key line of the job.</param>
	/// <param name="text">The text to remove.</param>
	/// <param name="lineMarker">A text that the line must also contain; empty for any line.</param>
	/// <returns>The workflow with that one line changed, or unchanged when the header or the text is missing.</returns>
	private static string WithoutFirstOccurrenceAfter(string workflow, string header, string text, string lineMarker = "")
	{
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), header, StringComparison.Ordinal));
		int at = start < 0 ? -1 : lines.FindIndex(start + 1, line => line.Contains(text, StringComparison.Ordinal) && line.Contains(lineMarker, StringComparison.Ordinal));
		if (at >= 0)
		{
			lines[at] = lines[at].Replace(text, string.Empty, StringComparison.Ordinal);
		}

		return string.Join('\n', lines);
	}
}
