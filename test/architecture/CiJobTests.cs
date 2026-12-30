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

	// Three workflows of the shape the gate rule expects: the publishing one, the one of the branches and the called one.
	private static readonly string _publishSample = string.Join(
		'\n',
		"jobs:",
		"  test-berth:",
		"    needs: build",
		"  berth-runtimes:",
		"    needs: validate-format",
		"    uses: ./.github/workflows/berth-runtimes.yml",
		"  pack:",
		"    needs:",
		"      - test-berth",
		"      - berth-runtimes",
		"    runs-on: ubuntu-24.04");

	private static readonly string _branchSample = string.Join(
		'\n',
		"jobs:",
		"  docker:",
		"    runs-on: ubuntu-24.04",
		"  runtimes:",
		"    uses: ./.github/workflows/berth-runtimes.yml");

	private static readonly string _runtimesSample = string.Join(
		'\n',
		"on:",
		"  workflow_call:",
		"jobs:",
		"  wslc:",
		"    runs-on: windows-2025",
		"    steps:",
		"      - name: Test",
		"        if: always()",
		"  wsl:",
		"    runs-on: windows-2025");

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

	/// <summary>Verifies that every value of the matrix that the real workflow compares with names a leg of the job.</summary>
	[Fact]
	public void MatrixComparisons_OfTheRealWorkflow_NameALegOfTheirJob()
	{
		// Arrange
		string workflow = ReadWorkflow();

		// Act
		List<string> violations = CiJobRules.FindUnknownLegViolations(workflow);

		// Assert
		Assert.Contains("matrix.leg == 'databases'", workflow, StringComparison.Ordinal);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("comparisons with a leg that no matrix has", violations));
	}

	/// <summary>Verifies that a misspelled leg is reported, and a leg of the matrix is not.</summary>
	[Fact]
	public void Rules_ReportAComparisonWithALegThatTheMatrixLacks()
	{
		// Arrange
		string workflow = string.Join(
			'\n',
			"jobs:",
			"  test-sample:",
			"    strategy:",
			"      matrix:",
			"        include:",
			"          - leg: core",
			"          - leg: databases",
			"          - { leg: search, timeout: 30 }",
			"    steps:",
			"      - name: Known",
			"        if: ${{ matrix.leg == 'core' }}",
			"      - name: Known in braces",
			"        if: ${{ matrix.leg == 'search' }}",
			"      - name: Unknown",
			"        if: ${{ !cancelled() && matrix.leg == 'database' }}");

		// Act
		List<string> violations = CiJobRules.FindUnknownLegViolations(workflow);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith("test-sample: compares matrix.leg with 'database'", violation, StringComparison.Ordinal);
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

	/// <summary>Verifies that a project that CI may not run passes without a step and is reported with one.</summary>
	[Fact]
	public void Rules_ReportAStepThatRunsAProjectCiMayNotRun()
	{
		// Arrange
		const string run = "test/berth/Core/Berth.Tests.csproj";
		const string neverRun = "test/berth/Modules/MongoDbAtlasLocal/Berth.Modules.MongoDbAtlasLocal.Tests.csproj";

		// Act
		List<string> without = CiJobRules.FindViolations(Workflow("test-berth", run), [run, neverRun]);
		List<string> with = CiJobRules.FindViolations(Workflow("test-berth", neverRun), [neverRun]);

		// Assert
		Assert.Empty(without);
		Assert.Equal($"{neverRun}: a step runs it, and CI may not.", Assert.Single(with));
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

	/// <summary>
	/// Verifies that every test project of a Berth module is in a leg of the wslc module job and in one of the wsl module job, unless CI may
	/// not run it.
	/// </summary>
	[Fact]
	public void ModuleLegs_OfTheRealBerthWorkflow_HoldEveryModuleThatCiMayRun()
	{
		// Arrange
		string workflow = ReadWorkflow(CiJobRules.BERTH_RUNTIMES_WORKFLOW);
		List<string> testProjects = ReadTestProjects(LINUX_FILTER_PATH);

		// Act
		List<string> violations = CiJobRules.FindModuleLegViolations(workflow, testProjects);

		// Assert
		int modules = testProjects.Count(static project => project.StartsWith("test/berth/Modules/", StringComparison.Ordinal));
		Assert.True(modules > 50, $"The filter has only {modules} test projects of Berth modules.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("modules of Berth that the legs of a runtime lack or may not hold", violations));
	}

	/// <summary>
	/// Verifies that a module that the legs of a job lack is reported, and so is one that they run although CI may not. A leg lists its
	/// projects on one line or in a folded block.
	/// </summary>
	[Fact]
	public void Rules_ReportAModuleThatTheLegsOfAJobLackOrMayNotHold()
	{
		// Arrange
		const string folded = "test/berth/Modules/Redis/Berth.Modules.Redis.Tests.csproj";
		const string single = "test/berth/Modules/MySql/Berth.Modules.MySql.Tests.csproj";
		const string missing = "test/berth/Modules/Nats/Berth.Modules.Nats.Tests.csproj";
		const string neverRun = "test/berth/Modules/Seq/Berth.Modules.Seq.Tests.csproj";
		const string library = "test/berth/Core/Berth.Tests.csproj";
		string workflow = string.Join(
			'\n',
			"jobs:",
			"  wslc-modules:",
			"    strategy:",
			"      matrix:",
			"        include:",
			"          - leg: one",
			"            projects: >-",
			$"              {library}",
			$"              {folded}",
			"          - leg: two",
			$"            projects: {single}",
			"    steps:",
			"      - name: Test",
			"  wsl-modules:",
			"    strategy:",
			"      matrix:",
			"        include:",
			"          - leg: one",
			"            projects: >-",
			$"              {folded}",
			$"              {neverRun}",
			"    steps:",
			"      - name: Test");

		// Act
		List<string> violations = CiJobRules.FindModuleLegViolations(workflow, [library, folded, single, missing, neverRun]);

		// Assert
		Assert.Equal(
			[
				$"wslc-modules: no leg runs {missing}.",
				$"wsl-modules: a leg runs {neverRun}, which CI may not run.",
				$"wsl-modules: no leg runs {single}.",
				$"wsl-modules: no leg runs {missing}.",
			],
			violations);
	}

	/// <summary>
	/// Verifies that every job of Berth gates the packages: pack needs the call of the workflow of the runtimes and the job that runs what
	/// the docker job runs, and no other workflow holds a job of Berth.
	/// </summary>
	[Fact]
	public void BerthJobs_OfTheRealWorkflows_GatePack()
	{
		// Arrange
		string publish = ReadWorkflow();
		string branch = ReadWorkflow(CiJobRules.BERTH_WORKFLOW);
		string runtimes = ReadWorkflow(CiJobRules.BERTH_RUNTIMES_WORKFLOW);
		string folder = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, ".github", "workflows");

		// Act
		List<string> violations = CiJobRules.FindBerthGateViolations(publish, branch, runtimes);
		List<string> berthWorkflows = [.. Directory.EnumerateFiles(folder, "berth*").Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["berth-runtimes.yml", "berth.yml"], berthWorkflows);
		int jobs = CiTimeoutRules.ReadJobs(runtimes).Count;
		Assert.True(jobs >= 8, $"The workflow of the runtimes has only {jobs} jobs.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("jobs of Berth that do not gate pack", violations));
	}

	/// <summary>Verifies that jobs that pack needs pass, with the needs of pack written as a block or in one line.</summary>
	[Fact]
	public void Rules_AcceptBerthJobsThatPackNeeds()
	{
		// Arrange
		string inline = _publishSample.Replace("    needs:\n      - test-berth\n      - berth-runtimes", "    needs: [test-berth, berth-runtimes]", StringComparison.Ordinal);

		// Act
		List<string> block = CiJobRules.FindBerthGateViolations(_publishSample, _branchSample, _runtimesSample);
		List<string> line = CiJobRules.FindBerthGateViolations(inline, _branchSample, _runtimesSample);

		// Assert
		Assert.NotEqual(_publishSample, inline);
		Assert.Empty(block);
		Assert.Empty(line);
	}

	/// <summary>Verifies that each way in which a job of Berth stops gating the packages is reported.</summary>
	/// <param name="sample">The sample that is changed: <c>publish</c>, <c>branch</c> or <c>runtimes</c>.</param>
	/// <param name="old">The text of the sample that is replaced.</param>
	/// <param name="replacement">What replaces it.</param>
	/// <param name="expected">The start of the one message.</param>
	[Theory]
	[InlineData("publish", "      - berth-runtimes\n", "", "pack: does not need berth-runtimes")]
	[InlineData("publish", "      - test-berth\n", "", "pack: does not need test-berth")]
	[InlineData("publish", "    uses: ./.github/workflows/berth-runtimes.yml", "    runs-on: ubuntu-24.04", ".github/workflows/build-and-publish.yml: no job calls")]
	[InlineData("publish", "  pack:", "  publish:", "pack: the job is missing")]
	[InlineData("publish", "  pack:", "  pack:\n    if: ${{ !cancelled() }}", "pack: has an if:")]
	[InlineData("publish", "    needs: validate-format", "    needs: validate-format\n    if: github.event_name != 'release'", "berth-runtimes: has an if:")]
	[InlineData("publish", "    needs: build", "    needs: build\n    if: false", "test-berth: has an if:")]
	[InlineData("runtimes", "  wsl:", "  wsl:\n    if: github.event_name != 'release'", ".github/workflows/berth-runtimes.yml: the job wsl has an if:")]
	[InlineData("runtimes", "        if: always()", "        continue-on-error: true", ".github/workflows/berth-runtimes.yml: continue-on-error")]
	[InlineData("branch", "  docker:", "  extra:\n    runs-on: ubuntu-24.04\n  docker:", ".github/workflows/berth.yml: the job extra does not gate pack")]
	public void Rules_ReportABerthJobThatDoesNotGatePack(string sample, string old, string replacement, string expected)
	{
		// Arrange
		string Change(string name, string text) => name == sample ? text.Replace(old, replacement, StringComparison.Ordinal) : text;
		string publish = Change("publish", _publishSample);
		string branch = Change("branch", _branchSample);
		string runtimes = Change("runtimes", _runtimesSample);

		// Act
		List<string> violations = CiJobRules.FindBerthGateViolations(publish, branch, runtimes);

		// Assert
		Assert.NotEqual(_publishSample + _branchSample + _runtimesSample, publish + branch + runtimes);
		Assert.StartsWith(expected, Assert.Single(violations), StringComparison.Ordinal);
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

	private static string ReadWorkflow() => ReadWorkflow(CiTimeoutRules.WORKFLOW);

	private static string ReadWorkflow(string path) => RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, path) ?? string.Empty;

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
