// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The test groups of CI hold the test projects of their product and of no other, and the workflows run the groups. See <see cref="CiJobRules"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class CiJobTests
{
	private const string LINUX_FILTER_PATH = "dotnet-projects.linux.slnf";

	private const string WINDOWS_CI_FILTER_PATH = "dotnet-projects.windows-ci.slnf";

	private const string WIN_NATIVE_TESTS = "test/foundation/WinNative/WinNative.Tests.csproj";

	private const string SSH_TESTS = "test/ssh/Client/Ssh.Client.Tests.csproj";

	private const string BERTH_FILTER_PATH = "dotnet-projects.berth.slnf";

	private static readonly string[] _restConfAndNetConf =
	[
		"src/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.csproj",
		"test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj",
		"src/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.csproj",
		"test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj",
	];

	private static readonly string[] _gnmi =
	[
		"src/nettiller/Protocol/Gnmi/NetTiller.Protocol.Gnmi.csproj",
		"test/nettiller/Protocol/Gnmi/NetTiller.Protocol.Gnmi.Tests.csproj",
	];

	private static readonly string[] _snmp =
	[
		"src/nettiller/Protocol/Snmp/NetTiller.Protocol.Snmp.csproj",
		"test/nettiller/Protocol/Snmp/NetTiller.Protocol.Snmp.Tests.csproj",
	];

	private static readonly string[] _awaitedByPublish = ["test-linux", "test-windows", "test-windows-native", "test-linux-runtimes", "test-windows-runtimes", "aot"];

	// Three workflows of the shape the gate rule expects: the publishing one, the one of the branches and the called one.
	private static readonly string _publishSample = string.Join(
		'\n',
		"jobs:",
		"  test-linux:",
		"    needs: build-linux",
		"  test-linux-runtimes:",
		"    needs: prepare",
		"    uses: ./.github/workflows/ci-test.yml",
		"    with:",
		"      matrix: ${{ needs.prepare.outputs.linux-runtimes }}",
		"  test-windows-runtimes:",
		"    needs: build-windows",
		"    uses: ./.github/workflows/ci-test.yml",
		"    with:",
		"      matrix: ${{ needs.prepare.outputs.windows-runtimes }}",
		"  publish:",
		"    if: ${{ github.event_name == 'release' }}",
		"    needs:",
		"      - test-linux",
		"      - test-linux-runtimes",
		"      - test-windows-runtimes",
		"    runs-on: ubuntu-24.04");

	private static readonly string _branchSample = string.Join(
		'\n',
		"jobs:",
		"  prepare:",
		"    runs-on: ubuntu-24.04",
		"  build-linux:",
		"    uses: ./.github/workflows/ci-build.yml",
		"  docker:",
		"    runs-on: ubuntu-24.04",
		"  test-linux-runtimes:",
		"    uses: ./.github/workflows/ci-test.yml",
		"    with:",
		"      matrix: ${{ needs.prepare.outputs.linux-runtimes }}",
		"  test-windows-runtimes:",
		"    uses: ./.github/workflows/ci-test.yml",
		"    with:",
		"      matrix: ${{ needs.prepare.outputs.windows-runtimes }}");

	private static readonly string _testSample = string.Join('\n', "on:", "  workflow_call:", "jobs:", "  test:", "    runs-on: ubuntu-24.04", "    steps:", "      - name: Run");

	private static readonly string[] _solutionFiles = ["dotnet-projects.slnx", LINUX_FILTER_PATH, "dotnet-projects.windows.slnf", WINDOWS_CI_FILTER_PATH];

	[Fact]
	public void Groups_OfTheRealConfig_HoldTheProjectsOfTheirProduct()
	{
		List<string> testProjects = ReadTestProjects(LINUX_FILTER_PATH);

		List<string> violations = CiJobRules.FindViolations(CiConfig.Read(), testProjects);

		Assert.True(testProjects.Count > 50, $"The filter has only {testProjects.Count} test projects.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test projects outside the group of their product", violations));
	}

	[Fact]
	public void Groups_OfTheRealConfig_RunTheProjectsOfTheWindowsFilterAlone()
	{
		List<string> windowsOnly = [.. ReadTestProjects(WINDOWS_CI_FILTER_PATH).Except(ReadTestProjects(LINUX_FILTER_PATH), StringComparer.Ordinal)];
		CiConfig config = CiConfig.Read();

		List<string> violations = CiJobRules.FindWindowsOnlyViolations(config, windowsOnly);

		Assert.Contains(WIN_NATIVE_TESTS, windowsOnly);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("test projects of the Windows CI filter that CI never runs", violations));
		Assert.Equal(CiJobRules.WindowsProjectsNotRun.Concat(CiJobRules.ProjectsNeverRun).Order(StringComparer.Ordinal), config.NotRunOnCi.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("test-groups with windowsBuild", "windows", true, 0)]
	[InlineData("a group without windowsBuild", "windows", false, 1)]
	[InlineData("a group on Linux", "linux", true, 1)]
	public void Rules_WantAWindowsOnlyProjectRunFromTheWindowsBuild(string what, string os, bool windowsBuild, int expected)
	{
		Assert.NotNull(what);

		List<string> violations = CiJobRules.FindWindowsOnlyViolations(Config("winnative", WIN_NATIVE_TESTS, os, windowsBuild), [WIN_NATIVE_TESTS]);

		Assert.Equal(expected, violations.Count);
	}

	[Theory]
	[InlineData("workflow", "test/logmgmt/PostgreSQL/LogMgmt.PostgreSQL.Tests.csproj")]
	[InlineData("nettiller", "test/foundation/ContainerLab/ContainerLab.Tests.csproj")]
	[InlineData("workflow", "test/apps/Workflow/Server/Selenium/Apps.Workflow.Server.Selenium.Tests.csproj")]
	[InlineData("nettiller", "test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj")]
	[InlineData("nettiller", "test/nettiller/Drivers/Cisco/NetTiller.Drivers.Cisco.Tests.csproj")]
	[InlineData("browser", "test/apps/Workflow/Wasm/Selenium/Apps.Workflow.Wasm.Selenium.Tests.csproj")]
	[InlineData("workflow", "test/unknown/Unknown.Tests.csproj")]
	public void Rules_ReportARunInTheGroupOfAnotherProduct(string group, string project)
	{
		List<string> violations = CiJobRules.FindViolations(Config(group, project, "linux"), []);

		Assert.StartsWith($"{group}: run 'Sample' runs {project}", Assert.Single(violations), StringComparison.Ordinal);
	}

	[Fact]
	public void Rules_ReportAProjectWithoutARun()
	{
		const string missing = "test/servicenow/DTFx/ServiceNow.DTFx.Tests.csproj";
		const string run = "test/samples/DTFx/Agents/Test/Agent.DTFx.Test.Tests.csproj";

		List<string> violations = CiJobRules.FindViolations(Config("dtfx-logmgmt-servicenow", run, "linux"), [run, missing]);

		Assert.Equal($"{missing}: no run on Linux runs it; it belongs to dtfx-logmgmt-servicenow.", Assert.Single(violations));
	}

	[Theory]
	[InlineData("ssh", SSH_TESTS)]
	[InlineData("foundation", "test/apps/Cli/Ssh/Apps.Cli.Ssh.Tests.csproj")]
	[InlineData("nettiller", "test/nettiller/Core/NetTiller.Core.Tests.csproj")]
	public void Rules_WantAProjectThatDiffersOnWindowsToRunThere(string group, string project)
	{
		List<string> violations = CiJobRules.FindViolations(Config(group, project, "linux"), [project]);

		Assert.Equal($"{project}: no run on Windows runs it.", Assert.Single(violations));
	}

	[Theory]
	[InlineData("linux")]
	[InlineData("windows")]
	public void Solutions_ListTheRestConfAndNetConfProjectsAndTheirTestsRun(string os)
	{
		foreach (string path in _solutionFiles)
		{
			string text = (RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, path) ?? string.Empty).Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/');
			Assert.All(_restConfAndNetConf, project => Assert.Contains($"\"{project}\"", text, StringComparison.Ordinal));
		}

		CiConfig config = CiConfig.Read();
		Assert.All(
			_restConfAndNetConf.Where(static project => project.StartsWith("test/", StringComparison.Ordinal)),
			project => Assert.Contains(config.Runs, pair => pair.Run.Project == project && pair.Group.Id == "nettiller-protocols" && pair.Group.OsOf(pair.Run).Contains(os)));
	}

	/// <summary>Verifies that every solution file lists the gNMI projects and that the group of the protocol packages runs their tests.</summary>
	/// <param name="os">The system the tests run on.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("windows")]
	public void Solutions_ListTheGnmiProjectsAndTheirTestsRun(string os)
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		Dictionary<string, string> solutions = _solutionFiles.ToDictionary(
			static path => path,
			path => (RepositoryFiles.ReadText(root, path) ?? string.Empty).Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/'),
			StringComparer.Ordinal);

		// Act
		List<string> violations = FindUnlistedOrUnrunProtocolProjects(solutions, CiConfig.Read(), _gnmi, os);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("gNMI projects that a solution file or the CI config leaves out", violations));
	}

	/// <summary>Verifies that every solution file lists the SNMP projects and that the group of the protocol packages runs their tests.</summary>
	/// <param name="os">The system the tests run on.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("windows")]
	public void Solutions_ListTheSnmpProjectsAndTheirTestsRun(string os)
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		Dictionary<string, string> solutions = _solutionFiles.ToDictionary(
			static path => path,
			path => (RepositoryFiles.ReadText(root, path) ?? string.Empty).Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/'),
			StringComparer.Ordinal);

		// Act
		List<string> violations = FindUnlistedOrUnrunProtocolProjects(solutions, CiConfig.Read(), _snmp, os);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("SNMP projects that a solution file or the CI config leaves out", violations));
	}

	/// <summary>Verifies that a solution file without a project, a run in another group and a run on another system are each reported.</summary>
	[Fact]
	public void Rules_ReportAProtocolProjectThatIsNotListedOrNotRun()
	{
		// Arrange
		string tests = _gnmi[1];
		Dictionary<string, string> listed = new(StringComparer.Ordinal) { ["all.slnx"] = string.Concat(_gnmi.Select(static project => $"\"{project}\"")) };
		Dictionary<string, string> unlisted = new(StringComparer.Ordinal) { ["short.slnx"] = $"\"{_gnmi[0]}\"" };

		// Act
		List<string> accepted = FindUnlistedOrUnrunProtocolProjects(listed, Config("nettiller-protocols", tests, "linux"), _gnmi, "linux");
		List<string> missing = FindUnlistedOrUnrunProtocolProjects(unlisted, Config("nettiller-protocols", tests, "linux"), _gnmi, "linux");
		List<string> otherGroup = FindUnlistedOrUnrunProtocolProjects(listed, Config("nettiller", tests, "linux"), _gnmi, "linux");
		List<string> otherSystem = FindUnlistedOrUnrunProtocolProjects(listed, Config("nettiller-protocols", tests, "linux"), _gnmi, "windows");

		// Assert
		Assert.Empty(accepted);
		Assert.Equal([$"short.slnx: does not list {tests}"], missing);
		Assert.Equal([$"{tests}: no run of nettiller-protocols runs it on linux"], otherGroup);
		Assert.Equal([$"{tests}: no run of nettiller-protocols runs it on windows"], otherSystem);
	}

	[Fact]
	public void Workflows_RunEveryMatrixOfTheConfigAndPublishOnlyAfterEveryJob()
	{
		string main = CiWorkflowText.Read(CiWorkflowText.MAIN);
		Dictionary<string, List<string>> jobs = CiWorkflowText.Jobs(main);

		foreach ((string job, string output) in new[] { ("test-linux", "linux"), ("test-windows", "windows"), ("test-windows-native", "windows-native"), ("test-linux-runtimes", "linux-runtimes"), ("test-windows-runtimes", "windows-runtimes") })
		{
			Assert.Contains("uses: ./" + CiWorkflowText.TEST, jobs[job]);
			Assert.Contains($"matrix: ${{{{ needs.prepare.outputs.{output} }}}}", jobs[job]);
		}

		Assert.Contains("run: ./scripts/pwsh/Get-CiMatrix.ps1", jobs["prepare"]);
		Assert.Contains($"run: ./{CiConfig.SCRIPT_PATH} -Group '${{{{ matrix.id }}}}' -Runtime '${{{{ matrix.runtime }}}}'", CiWorkflowText.Jobs(CiWorkflowText.Read(CiWorkflowText.TEST))["test"]);

		// Every job that nothing else waits for is waited for by publish itself.
		HashSet<string> waited = [.. jobs.Where(static job => job.Key != "publish").SelectMany(static job => CiWorkflowText.Needs(job.Value))];
		Assert.All(
			jobs.Keys.Where(job => job != "publish" && !waited.Contains(job)),
			job => Assert.Contains(job, CiWorkflowText.Needs(jobs["publish"])));
		Assert.All(_awaitedByPublish, job => Assert.Contains(job, CiWorkflowText.Needs(jobs["publish"])));
	}

	/// <summary>Verifies that every value of the matrix that a workflow compares with names a leg of the job.</summary>
	[Fact]
	public void MatrixComparisons_OfTheRealWorkflows_NameALegOfTheirJob()
	{
		string folder = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, ".github", "workflows");
		List<string> workflows = [.. Directory.EnumerateFiles(folder, "*.yml").Select(static file => ".github/workflows/" + Path.GetFileName(file))];

		// Act
		List<string> violations = [.. workflows.SelectMany(static path => CiJobRules.FindUnknownLegViolations(CiWorkflowText.Read(path)).Select(violation => $"{path}: {violation}"))];

		// Assert
		Assert.Contains(CiWorkflowText.TEST, workflows);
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

	/// <summary>Verifies that a project that CI may not run passes without a run and is reported with one.</summary>
	[Fact]
	public void Rules_ReportARunOfAProjectCiMayNotRun()
	{
		// Arrange
		const string run = "test/berth/Core/Berth.Tests.csproj";
		const string neverRun = "test/berth/Modules/MongoDbAtlasLocal/Berth.Modules.MongoDbAtlasLocal.Tests.csproj";

		// Act
		List<string> without = CiJobRules.FindViolations(Config("berth-core", run, "linux"), [run, neverRun]);
		List<string> withRun = CiJobRules.FindViolations(Config("berth-data", neverRun, "linux"), [neverRun]);

		// Assert
		Assert.Empty(without);
		Assert.Equal($"{neverRun}: a run runs it, and CI may not.", Assert.Single(withRun));
	}

	/// <summary>Verifies that wslc and wsl each run every test project of a Berth module that CI may run.</summary>
	[Fact]
	public void RuntimeGroups_OfTheRealConfig_RunEveryModuleThatCiMayRun()
	{
		// Arrange
		List<string> testProjects = ReadTestProjects(LINUX_FILTER_PATH);
		CiConfig config = CiConfig.Read();

		// Act
		List<string> violations = CiJobRules.FindModuleViolations(config, testProjects);

		// Assert
		int modules = testProjects.Count(static project => project.StartsWith("test/berth/Modules/", StringComparison.Ordinal));
		Assert.True(modules > 50, $"The filter has only {modules} test projects of Berth modules.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("modules of Berth that no group of a runtime runs", violations));
		Assert.Empty(CiJobRules.FindRuntimeViolations(config));
	}

	/// <summary>Verifies that a module that a runtime lacks is reported, and so is a runtime group on the wrong system.</summary>
	[Fact]
	public void Rules_ReportAMissingModuleAndAMisplacedRuntimeGroup()
	{
		// Arrange
		const string module = "test/berth/Modules/Redis/Berth.Modules.Redis.Tests.csproj";
		CiConfig config = CiConfig.Parse(
			"""{"groups":[{"id":"berth-modules-databases","os":["windows"],"runtimes":{"wslc":{}},"runs":[{"name":"sample","title":"Sample","project":"test/berth/Modules/Redis/Berth.Modules.Redis.Tests.csproj"}]}]}""");

		// Act
		List<string> modules = CiJobRules.FindModuleViolations(config, [module]);
		List<string> misplaced = CiJobRules.FindRuntimeViolations(config);

		// Assert
		Assert.Equal($"wsl: no group runs {module}.", Assert.Single(modules));
		Assert.StartsWith("berth-modules-databases:", Assert.Single(misplaced), StringComparison.Ordinal);
	}

	/// <summary>Verifies that the solution filter of the Berth build lists the Berth projects of the Linux filter.</summary>
	[Fact]
	public void BerthFilter_ListsTheBerthProjectsOfTheLinuxFilter()
	{
		static List<string> Berth(List<string> projects) => [.. projects.Where(static project => project.StartsWith("test/berth/", StringComparison.Ordinal))];

		Assert.Equal(Berth(ReadTestProjects(LINUX_FILTER_PATH)), ReadTestProjects(BERTH_FILTER_PATH));
	}

	/// <summary>
	/// Verifies that every job of Berth gates the packages: publish needs the Linux tests and the jobs of the matrices of the
	/// runtimes, and no other workflow tests Berth.
	/// </summary>
	[Fact]
	public void BerthJobs_OfTheRealWorkflows_GatePublish()
	{
		// Arrange
		string publish = CiWorkflowText.Read(CiWorkflowText.MAIN);
		string branch = CiWorkflowText.Read(CiJobRules.BERTH_WORKFLOW);
		string folder = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, ".github", "workflows");

		// Act
		List<string> violations = CiJobRules.FindBerthGateViolations(publish, branch, CiWorkflowText.Read(CiWorkflowText.TEST));
		List<string> berthWorkflows = [.. Directory.EnumerateFiles(folder, "berth*").Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["berth.yml"], berthWorkflows);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("jobs of Berth that do not gate publish", violations));
	}

	/// <summary>Verifies that jobs that publish needs pass, with the needs of publish written as a block or in one line.</summary>
	[Fact]
	public void Rules_AcceptBerthJobsThatPublishNeeds()
	{
		// Arrange
		string inline = _publishSample.Replace("    needs:\n      - test-linux\n      - test-linux-runtimes\n      - test-windows-runtimes", "    needs: [test-linux, test-linux-runtimes, test-windows-runtimes]", StringComparison.Ordinal);

		// Act
		List<string> block = CiJobRules.FindBerthGateViolations(_publishSample, _branchSample, _testSample);
		List<string> line = CiJobRules.FindBerthGateViolations(inline, _branchSample, _testSample);

		// Assert
		Assert.NotEqual(_publishSample, inline);
		Assert.Empty(block);
		Assert.Empty(line);
	}

	/// <summary>Verifies that each way in which a job of Berth stops gating the packages is reported.</summary>
	/// <param name="sample">The sample that is changed: <c>publish</c>, <c>branch</c> or <c>test</c>.</param>
	/// <param name="old">The text of the sample that is replaced.</param>
	/// <param name="replacement">What replaces it.</param>
	/// <param name="expected">The start of the one message.</param>
	[Theory]
	[InlineData("publish", "      - test-windows-runtimes\n", "", "publish: does not need test-windows-runtimes")]
	[InlineData("publish", "      - test-linux\n", "", "publish: does not need test-linux,")]
	[InlineData("publish", "outputs.linux-runtimes", "outputs.linux", ".github/workflows/build-and-publish.yml: no job runs the matrix linux-runtimes")]
	[InlineData("publish", "  publish:", "  release:", "publish: the job is missing")]
	[InlineData("publish", "    if: ${{ github.event_name == 'release' }}", "    if: ${{ !cancelled() }}", "publish: its if: calls a status function")]
	[InlineData("publish", "    needs: prepare", "    needs: prepare\n    if: github.event_name != 'release'", "test-linux-runtimes: has an if:")]
	[InlineData("publish", "    needs: build-linux", "    needs: build-linux\n    if: false", "test-linux: has an if:")]
	[InlineData("test", "  test:", "  test:\n    if: false", ".github/workflows/ci-test.yml: the job test has an if:")]
	[InlineData("test", "      - name: Run", "      - name: Run\n        continue-on-error: true", ".github/workflows/ci-test.yml: continue-on-error")]
	[InlineData("branch", "outputs.windows-runtimes", "outputs.windows", ".github/workflows/berth.yml: no job runs the matrix windows-runtimes")]
	[InlineData("branch", "  docker:", "  extra:\n    runs-on: ubuntu-24.04\n  docker:", ".github/workflows/berth.yml: the job extra does not gate publish")]
	public void Rules_ReportABerthJobThatDoesNotGatePublish(string sample, string old, string replacement, string expected)
	{
		// Arrange
		string Change(string name, string text) => name == sample ? text.Replace(old, replacement, StringComparison.Ordinal) : text;
		string publish = Change("publish", _publishSample);
		string branch = Change("branch", _branchSample);
		string test = Change("test", _testSample);

		// Act
		List<string> violations = CiJobRules.FindBerthGateViolations(publish, branch, test);

		// Assert
		Assert.NotEqual(_publishSample + _branchSample + _testSample, publish + branch + test);
		Assert.StartsWith(expected, Assert.Single(violations), StringComparison.Ordinal);
	}

	private static List<string> FindUnlistedOrUnrunProtocolProjects(IReadOnlyDictionary<string, string> solutions, CiConfig config, IReadOnlyList<string> projects, string os) =>
	[
		.. solutions.SelectMany(solution => projects
			.Where(project => !solution.Value.Contains($"\"{project}\"", StringComparison.Ordinal))
			.Select(project => $"{solution.Key}: does not list {project}")),
		.. projects
			.Where(static project => project.StartsWith("test/", StringComparison.Ordinal))
			.Where(project => !config.Runs.Any(pair => pair.Run.Project == project && pair.Group.Id == "nettiller-protocols" && pair.Group.OsOf(pair.Run).Contains(os)))
			.Select(project => $"{project}: no run of nettiller-protocols runs it on {os}"),
	];

	private static List<string> ReadTestProjects(string filterPath)
	{
		using JsonDocument filter = JsonDocument.Parse(RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, filterPath) ?? "{}");
		return
		[
			.. filter.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray()
				.Select(static project => project.GetString()!.Replace('\\', '/'))
				.Where(static project => project.StartsWith("test/", StringComparison.Ordinal) && project.EndsWith(".Tests.csproj", StringComparison.Ordinal)),
		];
	}

	private static CiConfig Config(string group, string project, string os, bool windowsBuild = false) => CiConfig.Parse(new JsonObject
	{
		["groups"] = new JsonArray(new JsonObject
		{
			["id"] = group,
			["os"] = new JsonArray(os),
			["windowsBuild"] = windowsBuild,
			["runs"] = new JsonArray(new JsonObject { ["name"] = "sample", ["title"] = "Sample", ["project"] = project }),
		}),
	});
}
