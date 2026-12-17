// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class CiTimeoutTests
{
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
}
