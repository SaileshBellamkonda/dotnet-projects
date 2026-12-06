// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The jobs of the CI workflow hold the test projects of their product and of no other. See <see cref="CiJobRules"/>.
/// </summary>
/// <remarks>
/// The controls below feed sample workflows to the same rule function, so a rule that stopped matching turns the suite red.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiJobTests
{
	private const string FILTER_PATH = "dotnet-projects.ci.slnf";

	/// <summary>
	/// Verifies that every test step of the real workflow sits in the job of its product and that every test project of the CI
	/// solution filter has a step.
	/// </summary>
	[Fact]
	public void TestJobs_OfTheRealWorkflow_HoldTheProjectsOfTheirProduct()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string workflow = RepositoryFiles.ReadText(root, CiTimeoutRules.WORKFLOW) ?? string.Empty;
		using JsonDocument filter = JsonDocument.Parse(RepositoryFiles.ReadText(root, FILTER_PATH) ?? "{}");
		List<string> testProjects = filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
			.Select(static project => project.GetString()!.Replace('\\', '/'))
			.Where(static project => project.StartsWith("test/", StringComparison.Ordinal) && project.EndsWith(".Tests.csproj", StringComparison.Ordinal))
			.ToList();

		// Act
		List<string> violations = CiJobRules.FindViolations(workflow, testProjects);

		// Assert
		Assert.True(testProjects.Count > 50, $"The filter has only {testProjects.Count} test projects.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test projects outside the job of their product", violations));
	}

	/// <summary>Verifies that a step in the job of another product is reported, and so is a project that no step runs.</summary>
	/// <param name="job">The job of the sample workflow.</param>
	/// <param name="project">The project its step runs.</param>
	/// <param name="expected">The start of the message.</param>
	[Theory]
	[InlineData("test-workflow", "test/logmgmt/PostgreSQL/LogMgmt.PostgreSQL.Tests.csproj", "test-workflow: step 'Sample' runs test/logmgmt/")]
	[InlineData("test-nettiller", "test/foundation/ContainerLab/ContainerLab.Tests.csproj", "test-nettiller: step 'Sample' runs test/foundation/")]
	[InlineData("test-workflow", "test/apps/Workflow/Server/Selenium/Apps.Workflow.Server.Selenium.Tests.csproj", "test-workflow: step 'Sample' runs test/apps/")]
	[InlineData("test-nettiller", "test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj", "test-nettiller: step 'Sample' runs test/nettiller/Integration/")]
	[InlineData("test-nettiller", "test/nettiller/Drivers/Cisco/NetTiller.Drivers.Cisco.Tests.csproj", "test-nettiller: step 'Sample' runs test/nettiller/Drivers/")]
	[InlineData("test-browser", "test/apps/Workflow/Wasm/Selenium/Apps.Workflow.Wasm.Selenium.Tests.csproj", "test-browser: step 'Sample' runs test/apps/")]
	[InlineData("test-workflow", "test/unknown/Unknown.Tests.csproj", "test-workflow: step 'Sample' runs test/unknown/")]
	public void Rules_ReportAStepInTheJobOfAnotherProduct(string job, string project, string expected)
	{
		// Act
		List<string> violations = CiJobRules.FindViolations(Workflow(job, project), [project]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith(expected, violation, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a project in its job passes and that a test project without a step is reported.</summary>
	[Fact]
	public void Rules_AcceptAStepInItsJob_AndReportAProjectWithoutAStep()
	{
		// Arrange
		const string run = "test/samples/DTFx/Agents/Test/Agent.DTFx.Test.Tests.csproj";
		const string missing = "test/servicenow/DTFx/ServiceNow.DTFx.Tests.csproj";

		// Act
		List<string> violations = CiJobRules.FindViolations(Workflow("test-dtfx", run), [run, missing]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"{missing}: no step runs it; it belongs to test-servicenow.", violation);
	}

	private static string Workflow(string job, string project)
		=> string.Join(
			'\n',
			"jobs:",
			$"  {job}:",
			"    runs-on: ubuntu-24.04",
			"    steps:",
			"      - name: Sample",
			"        uses: ./.github/actions/dotnet-test",
			"        with:",
			$"          project: {project}");
}
