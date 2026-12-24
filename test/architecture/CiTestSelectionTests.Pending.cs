// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CiTestSelectionTests
{
	private const string SSH_PROJECT = "test/ssh/Client/Ssh.Client.Tests.csproj";

	/// <summary>Verifies that the real workflow has SSH test steps, on both platforms, and that each leaves out the pending cases.</summary>
	[Fact]
	public void TestSteps_OfTheRealWorkflow_LeaveOutThePendingSshCases()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(workflow);
		List<string> jobs = CiTestSelectionRules.ReadSteps(workflow)
			.Where(static step => step.Project?.StartsWith(CiTestSelectionRules.SSH_TEST_FOLDER, StringComparison.Ordinal) == true)
			.Select(static step => step.Job)
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal)
			.ToList();

		// Assert
		Assert.Equal(["build-other-os", "test-ssh"], jobs);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("SSH test steps that run the pending cases", violations));
	}

	/// <summary>Verifies that an SSH step whose filter does not exclude the pending cases is reported.</summary>
	/// <param name="filter">The filter of the step, or <see langword="null"/> for a step without one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("--filter-not-trait Category=Docker")]
	[InlineData("--filter-trait Category=Pending")]
	[InlineData("--filter-not-trait \"Category=Pending\"")]
	[InlineData("--filter-not-trait Category=Docker Category=Pending")]
	[InlineData("${{ inputs.filter }}")]
	public void Rule_ReportsAnSshStepWithoutThePendingExclusion(string? filter)
	{
		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(TestStep(SSH_PROJECT, filter));

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith($"test-a: the step 'Sample' of {SSH_PROJECT} ", violation, StringComparison.Ordinal);
		Assert.EndsWith("add --filter-not-trait Category=Pending", violation, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the step of the SSH command-line tool is judged like those of the libraries.</summary>
	[Fact]
	public void Rule_ReportsAStepOfTheSshCommandLineToolWithoutThePendingExclusion()
	{
		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(TestStep("test/apps/Cli/Ssh/Apps.Cli.Ssh.Tests.csproj", filter: null));

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that an SSH step with the exclusion passes, with or without other options.</summary>
	/// <param name="filter">The filter of the step.</param>
	[Theory]
	[InlineData("--filter-not-trait Category=Pending")]
	[InlineData("\"--filter-not-trait Category=Pending\"")]
	[InlineData("--filter-trait Category=Docker --filter-not-trait Category=Pending")]
	public void Rule_AcceptsAnSshStepWithThePendingExclusion(string filter)
	{
		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(TestStep(SSH_PROJECT, filter));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that a test command of a script is judged like a step of the test action.</summary>
	[Fact]
	public void Rule_ReportsAnSshTestCommandWithoutThePendingExclusion()
	{
		// Arrange
		string without = Workflow("  test-a:", "    steps:", "      - name: Sample", $"        run: dotnet test --project {SSH_PROJECT}");
		string with = Workflow("  test-a:", "    steps:", "      - name: Sample", $"        run: dotnet test --project {SSH_PROJECT} --filter-not-trait Category=Pending");

		// Act
		List<string> reported = CiTestSelectionRules.FindPendingViolations(without);
		List<string> accepted = CiTestSelectionRules.FindPendingViolations(with);

		// Assert
		Assert.StartsWith($"test-a: the dotnet test command of the step 'Sample' of {SSH_PROJECT} ", Assert.Single(reported), StringComparison.Ordinal);
		Assert.Empty(accepted);
	}

	/// <summary>Verifies that the steps of other products are not judged.</summary>
	[Fact]
	public void Rule_IgnoresAStepOfAnotherProduct()
	{
		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(TestStep(UNIT_PROJECT, filter: null));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that removing the exclusion from the first SSH step of a job of the real workflow is reported for that job.</summary>
	/// <param name="job">The job.</param>
	[Theory]
	[InlineData("test-ssh")]
	[InlineData("build-other-os")]
	public void Rule_RealWorkflowWithoutAPendingExclusion_IsReportedForTheJob(string job)
	{
		// Arrange
		string workflow = ReadWorkflow();
		string mutated = WithoutFirstOccurrenceAfter(workflow, $"  {job}:", CiTestSelectionRules.PENDING_EXCLUSION);

		// Act
		List<string> violations = CiTestSelectionRules.FindPendingViolations(mutated);

		// Assert
		Assert.NotEqual(workflow, mutated);
		Assert.StartsWith($"{job}: the step ", Assert.Single(violations), StringComparison.Ordinal);
	}

	/// <summary>
	/// Builds a workflow with one job that holds one step of the test action.
	/// </summary>
	/// <param name="project">The project of the step.</param>
	/// <param name="filter">The filter of the step, or <see langword="null"/> for a step without one.</param>
	/// <returns>The workflow text.</returns>
	private static string TestStep(string project, string? filter)
	{
		List<string> lines =
		[
			"  test-a:",
			"    steps:",
			"      - name: Sample",
			"        uses: ./.github/actions/dotnet-test",
			"        with:",
			$"          project: {project}",
		];
		if (filter is not null)
		{
			lines.Add($"          filter: {filter}");
		}

		return Workflow([.. lines]);
	}
}
