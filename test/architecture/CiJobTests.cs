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
	private const string LINUX_FILTER_PATH = "dotnet-projects.linux.slnf";

	private const string WINDOWS_CI_FILTER_PATH = "dotnet-projects.windows-ci.slnf";

	private const string GUI_SCRIPTING_TESTS = "test/sap/GuiScripting/Sap.GuiScripting.Tests.csproj";

	private const string CORE_TESTS = "test/nettiller/Core/NetTiller.Core.Tests.csproj";

	private const string WIN_NATIVE_TESTS = "test/foundation/WinNative/WinNative.Tests.csproj";

	private const string RESTCONF_PACKAGE = "src/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.csproj";

	private const string RESTCONF_TESTS = "test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj";

	private const string NETCONF_PACKAGE = "src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj";

	private const string NETCONF_TESTS = "test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj";

	private const string SSH_TESTS = "test/ssh/Client/Ssh.Client.Tests.csproj";

	private const string OTHER_PLATFORMS_JOB = "build-other-os";

	private const string OTHER_PLATFORMS_MESSAGE = "build-other-os: step 'Sample' is not a test step this job may hold";

	/// <summary>
	/// Verifies that every test step of the real workflow sits in the job of its product and that every test project of the Linux
	/// solution filter has a step.
	/// </summary>
	[Fact]
	public void TestJobs_OfTheRealWorkflow_HoldTheProjectsOfTheirProduct()
	{
		// Arrange
		string workflow = ReadWorkflow();
		List<string> testProjects = ReadTestProjects(LINUX_FILTER_PATH);

		// Act
		List<string> violations = CiJobRules.FindViolations(workflow, testProjects);

		// Assert
		Assert.True(testProjects.Count > 50, $"The filter has only {testProjects.Count} test projects.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test projects outside the job of their product", violations));
	}

	/// <summary>Verifies that the real workflow runs the test projects that only the Windows CI solution filter holds.</summary>
	[Fact]
	public void TestJobs_OfTheRealWorkflow_RunTheProjectsOfTheWindowsFilterAlone()
	{
		// Arrange
		string workflow = ReadWorkflow();
		List<string> windowsOnly = ReadTestProjects(WINDOWS_CI_FILTER_PATH).Except(ReadTestProjects(LINUX_FILTER_PATH), StringComparer.Ordinal).ToList();

		// Act
		List<string> violations = CiJobRules.FindWindowsOnlyViolations(workflow, windowsOnly);

		// Assert
		Assert.Contains(WIN_NATIVE_TESTS, windowsOnly);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test projects of the Windows CI filter that CI never runs", violations));
	}

	/// <summary>
	/// Verifies that a project of the Windows CI filter alone without a step in the job of the other platforms is reported, a step in another job not counting, and that the declared
	/// project is not.
	/// </summary>
	[Fact]
	public void Rules_ReportAWindowsOnlyProjectThatNoStepRuns()
	{
		// Arrange
		const string missing = "test/foundation/Acme/Acme.Tests.csproj";

		// Act
		List<string> violations = CiJobRules.FindWindowsOnlyViolations(JobWith(OTHER_PLATFORMS_JOB, ActionStep(WIN_NATIVE_TESTS)), [WIN_NATIVE_TESTS, missing, GUI_SCRIPTING_TESTS]);
		List<string> elsewhere = CiJobRules.FindWindowsOnlyViolations(Workflow("test-foundation", WIN_NATIVE_TESTS), [WIN_NATIVE_TESTS]);

		// Assert
		Assert.Equal($"{missing}: only the Windows CI solution filter holds it and no step of build-other-os runs it.", Assert.Single(violations));
		Assert.StartsWith($"{WIN_NATIVE_TESTS}: only the Windows CI solution filter holds it", Assert.Single(elsewhere), StringComparison.Ordinal);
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

	/// <summary>Verifies that the job of the other platforms may hold the two Windows test steps.</summary>
	/// <param name="filter">The filter of the path guard step, as the workflow writes it.</param>
	[Theory]
	[InlineData("--filter-class *LocalPathGuard*")]
	[InlineData("\"--filter-class *LocalPathGuard*\"")]
	public void Rules_AcceptTheWindowsSteps_InTheJobOfTheOtherPlatforms(string filter)
	{
		// Arrange
		string workflow = JobWith(OTHER_PLATFORMS_JOB, ActionStep(WIN_NATIVE_TESTS), ActionStep(CORE_TESTS, filter));

		// Act
		List<string> violations = CiJobRules.FindViolations(workflow, []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that any other step of the test action in the job of the other platforms is reported.</summary>
	/// <param name="project">The project of the step, or <see langword="null"/> for a step that names none.</param>
	/// <param name="filter">The filter of the step, or <see langword="null"/> for a step without one.</param>
	[Theory]
	[InlineData(CORE_TESTS, null)]
	[InlineData(CORE_TESTS, "--filter-class *")]
	[InlineData(CORE_TESTS, "--filter-class \"*LocalPathGuard*\"")]
	[InlineData(CORE_TESTS, "--filter-class *LocalPathGuard* --filter-class *Ssh*")]
	[InlineData(WIN_NATIVE_TESTS, "--filter-class *LocalPathGuard*")]
	[InlineData("test/foundation/Http/Http.Tests.csproj", null)]
	[InlineData("test/nettiller/Drivers/Cisco/NetTiller.Drivers.Cisco.Tests.csproj", "--filter-class *LocalPathGuard*")]
	[InlineData(null, null)]
	[InlineData(SSH_TESTS, null)]
	[InlineData(SSH_TESTS, "--filter-not-trait Category=Docker")]
	public void Rules_ReportAnyOtherStep_InTheJobOfTheOtherPlatforms(string? project, string? filter)
	{
		// Act
		List<string> violations = CiJobRules.FindViolations(JobWith(OTHER_PLATFORMS_JOB, ActionStep(project, filter)), []);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith(OTHER_PLATFORMS_MESSAGE, violation, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a test command of a script in the job of the other platforms is reported, whatever it runs.</summary>
	/// <param name="command">The command line of the step.</param>
	[Theory]
	[InlineData("dotnet test --project " + WIN_NATIVE_TESTS)]
	[InlineData("dotnet test --project " + CORE_TESTS + " --filter-class *LocalPathGuard*")]
	[InlineData("dotnet test --solution dotnet-projects.windows-ci.slnf")]
	public void Rules_ReportATestCommand_InTheJobOfTheOtherPlatforms(string command)
	{
		// Arrange
		string step = string.Join('\n', "      - name: Sample", $"        run: {command}");

		// Act
		List<string> violations = CiJobRules.FindViolations(JobWith(OTHER_PLATFORMS_JOB, step), []);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith(OTHER_PLATFORMS_MESSAGE, violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an SSH test project passes with a step in <c>test-ssh</c> and one in the job of the other platforms, and that the
	/// missing one of the two is reported.
	/// </summary>
	[Fact]
	public void Rules_WantAnSshProjectOnBothPlatforms()
	{
		// Arrange
		string linux = string.Join('\n', "  test-ssh:", "    steps:", ActionStep(SSH_TESTS));
		string windows = string.Join('\n', $"  {OTHER_PLATFORMS_JOB}:", "    steps:", ActionStep(SSH_TESTS, CiTestSelectionRules.PENDING_EXCLUSION));

		// Act
		List<string> both = CiJobRules.FindViolations(string.Join('\n', "jobs:", linux, windows), [SSH_TESTS]);
		List<string> linuxOnly = CiJobRules.FindViolations(string.Join('\n', "jobs:", linux), [SSH_TESTS]);
		List<string> windowsOnly = CiJobRules.FindViolations(string.Join('\n', "jobs:", windows), [SSH_TESTS]);

		// Assert
		Assert.Empty(both);
		Assert.Equal($"{SSH_TESTS}: no step of build-other-os runs it; the SSH tests run on Windows too.", Assert.Single(linuxOnly));
		Assert.Equal($"{SSH_TESTS}: no step runs it; it belongs to test-ssh.", Assert.Single(windowsOnly));
	}

	/// <summary>Verifies that the SSH command-line tool is wanted on both platforms, though its job is that of the other tools.</summary>
	[Fact]
	public void Rules_WantTheSshCommandLineToolOnBothPlatforms()
	{
		// Arrange
		const string tool = "test/apps/Cli/Ssh/Apps.Cli.Ssh.Tests.csproj";
		string linux = string.Join('\n', "  test-foundation:", "    steps:", ActionStep(tool, CiTestSelectionRules.PENDING_EXCLUSION));
		string windows = string.Join('\n', $"  {OTHER_PLATFORMS_JOB}:", "    steps:", ActionStep(tool, CiTestSelectionRules.PENDING_EXCLUSION));

		// Act
		List<string> both = CiJobRules.FindViolations(string.Join('\n', "jobs:", linux, windows), [tool]);
		List<string> linuxOnly = CiJobRules.FindViolations(string.Join('\n', "jobs:", linux), [tool]);

		// Assert
		Assert.Empty(both);
		Assert.Equal($"{tool}: no step of build-other-os runs it; the SSH tests run on Windows too.", Assert.Single(linuxOnly));
	}

	/// <summary>Verifies that the SSH interop tests, which all need Linux containers, are wanted in <c>test-ssh</c> alone.</summary>
	[Fact]
	public void Rules_WantTheSshInteropTestsOnLinuxAlone()
	{
		// Arrange
		const string interop = "test/ssh/Interop/Ssh.Interop.Tests.csproj";
		string linux = string.Join('\n', "  test-ssh:", "    steps:", ActionStep(interop, CiTestSelectionRules.PENDING_EXCLUSION));

		// Act
		List<string> linuxOnly = CiJobRules.FindViolations(string.Join('\n', "jobs:", linux), [interop]);
		List<string> neither = CiJobRules.FindViolations("jobs:", [interop]);

		// Assert
		Assert.Empty(linuxOnly);
		Assert.Equal($"{interop}: no step runs it; it belongs to test-ssh.", Assert.Single(neither));
	}

	/// <summary>Verifies that a Windows step does not stand in for the step in the job of the product.</summary>
	[Fact]
	public void Rules_ReportAProjectWhoseOnlyStepIsInTheJobOfTheOtherPlatforms()
	{
		// Act
		List<string> violations = CiJobRules.FindViolations(JobWith(OTHER_PLATFORMS_JOB, ActionStep(WIN_NATIVE_TESTS)), [WIN_NATIVE_TESTS]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"{WIN_NATIVE_TESTS}: no step runs it; it belongs to test-foundation.", violation);
	}

	/// <summary>Verifies that the tests of the RESTCONF package are in both CI solution filters and run in the job of the nettiller product.</summary>
	[Fact]
	public void TestJobs_OfTheRealWorkflow_RunTheRestConfTestsInTheNetTillerJob()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiJobRules.FindViolations(workflow, [RESTCONF_TESTS]);

		// Assert
		Assert.Contains(RESTCONF_TESTS, ReadTestProjects(LINUX_FILTER_PATH));
		Assert.Contains(RESTCONF_TESTS, ReadTestProjects(WINDOWS_CI_FILTER_PATH));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("the RESTCONF tests outside the job of their product", violations));
	}

	/// <summary>Verifies that the step of the RESTCONF tests passes in the job of the nettiller product and is reported in another.</summary>
	[Fact]
	public void Rules_AcceptTheRestConfTestsInTheNetTillerJobOnly()
	{
		// Act
		List<string> accepted = CiJobRules.FindViolations(Workflow("test-nettiller", RESTCONF_TESTS), [RESTCONF_TESTS]);
		List<string> reported = CiJobRules.FindViolations(Workflow("test-workflow", RESTCONF_TESTS), [RESTCONF_TESTS]);

		// Assert
		Assert.Empty(accepted);
		Assert.StartsWith("test-workflow: step 'Sample' runs test/nettiller/Protocol/RestConf/", Assert.Single(reported), StringComparison.Ordinal);
	}

	/// <summary>Verifies that the solution and each of its filters list the RESTCONF package and its tests.</summary>
	/// <param name="path">The solution or solution filter file.</param>
	[Theory]
	[InlineData("dotnet-projects.slnx")]
	[InlineData(LINUX_FILTER_PATH)]
	[InlineData("dotnet-projects.windows.slnf")]
	[InlineData(WINDOWS_CI_FILTER_PATH)]
	public void Solutions_ListTheRestConfProjects(string path)
	{
		// Act
		string text = (RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, path) ?? string.Empty).Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/');

		// Assert
		Assert.Contains($"\"{RESTCONF_PACKAGE}\"", text, StringComparison.Ordinal);
		Assert.Contains($"\"{RESTCONF_TESTS}\"", text, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the tests of the NETCONF package are in both CI solution filters and run in the job of the nettiller product.</summary>
	[Fact]
	public void TestJobs_OfTheRealWorkflow_RunTheNetConfTestsInTheNetTillerJob()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiJobRules.FindViolations(workflow, [NETCONF_TESTS]);

		// Assert
		Assert.Contains(NETCONF_TESTS, ReadTestProjects(LINUX_FILTER_PATH));
		Assert.Contains(NETCONF_TESTS, ReadTestProjects(WINDOWS_CI_FILTER_PATH));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("the NETCONF tests outside the job of their product", violations));
	}

	/// <summary>
	/// Verifies that the step of each test project of the NETCONF pack passes in the job of the nettiller product and is reported in another: the tests of the package, of its step and activity layers, and its live tier.
	/// </summary>
	/// <param name="project">The test project of the step.</param>
	[Theory]
	[InlineData(NETCONF_TESTS)]
	[InlineData("test/nettiller/Protocol/NetConf/Workflow/Steps/NetTiller.Protocol.NetConf.Workflow.Steps.Tests.csproj")]
	[InlineData("test/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.Tests.csproj")]
	[InlineData("test/nettiller/Protocol/NetConf/Live/NetTiller.Protocol.NetConf.Live.Tests.csproj")]
	public void Rules_AcceptTheNetConfTestsInTheNetTillerJobOnly(string project)
	{
		// Act
		List<string> accepted = CiJobRules.FindViolations(Workflow("test-nettiller", project), [project]);
		List<string> reported = CiJobRules.FindViolations(Workflow("test-workflow", project), [project]);

		// Assert
		Assert.Empty(accepted);
		Assert.StartsWith("test-workflow: step 'Sample' runs test/nettiller/Protocol/NetConf/", Assert.Single(reported), StringComparison.Ordinal);
	}

	/// <summary>Verifies that the solution and each of its filters list the NETCONF package and its tests.</summary>
	/// <param name="path">The solution or solution filter file.</param>
	[Theory]
	[InlineData("dotnet-projects.slnx")]
	[InlineData(LINUX_FILTER_PATH)]
	[InlineData("dotnet-projects.windows.slnf")]
	[InlineData(WINDOWS_CI_FILTER_PATH)]
	public void Solutions_ListTheNetConfProjects(string path)
	{
		// Act
		string text = (RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, path) ?? string.Empty).Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/');

		// Assert
		Assert.Contains($"\"{NETCONF_PACKAGE}\"", text, StringComparison.Ordinal);
		Assert.Contains($"\"{NETCONF_TESTS}\"", text, StringComparison.Ordinal);
	}

	private static string ReadWorkflow() => RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, CiTimeoutRules.WORKFLOW) ?? string.Empty;

	private static List<string> ReadTestProjects(string filterPath)
	{
		using JsonDocument filter = JsonDocument.Parse(RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, filterPath) ?? "{}");
		return filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
			.Select(static project => project.GetString()!.Replace('\\', '/'))
			.Where(static project => project.StartsWith("test/", StringComparison.Ordinal) && project.EndsWith(".Tests.csproj", StringComparison.Ordinal))
			.ToList();
	}

	private static string Workflow(string job, string project) => JobWith(job, ActionStep(project));

	private static string JobWith(string job, params string[] steps)
		=> string.Join('\n', ["jobs:", $"  {job}:", "    runs-on: ubuntu-24.04", "    steps:", .. steps]);

	private static string ActionStep(string? project, string? filter = null)
	{
		List<string> lines = ["      - name: Sample", "        uses: ./.github/actions/dotnet-test", "        with:"];
		if (project is not null)
		{
			lines.Add($"          project: {project}");
		}

		if (filter is not null)
		{
			lines.Add($"          filter: {filter}");
		}

		return string.Join('\n', lines);
	}
}
