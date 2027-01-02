// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Which test group of CI runs which test project: the groups of a product, decided by the folder of the project.
/// </summary>
/// <remarks>
/// <para>
/// A project belongs to the group of the product whose code it tests. The folder below <c>test/</c> names the product,
/// except for the apps and the samples, which belong to the product they run or demonstrate. The browser tests and the
/// integration hosts of NetTiller with their ContainerLab labs have groups of their own.
/// </para>
/// <para>
/// Every test project of the Linux solution filter has a run on Linux. The SSH projects and the projects whose behavior
/// differs on Windows also have a run on Windows, and a test project that only the Windows CI solution filter holds
/// runs on Windows from the Windows build output, unless it is declared as not run. The test projects of
/// <see cref="ProjectsNeverRun"/> are built and never run.
/// </para>
/// <para>
/// Berth runs containers on more than one runtime, so it also has groups with <c>runtimes</c>, one job each, that run Berth
/// on another engine than the Docker of Ubuntu. They do not count as the run of a project on Linux or Windows, and each of
/// wslc and wsl runs every module (<see cref="FindModuleViolations"/>). Both workflows that test Berth run them, so that
/// each of their jobs gates the packages (<see cref="FindBerthGateViolations"/>).
/// </para>
/// </remarks>
internal static class CiJobRules
{
	/// <summary>The workflow that runs the tests of Berth on a push to a branch on which the workflow of the products does not run.</summary>
	public const string BERTH_WORKFLOW = ".github/workflows/berth.yml";

	// The job of the workflow of the branches that has steps of its own: the Linux tests of the products run the same group.
	private const string BERTH_DOCKER_JOB = "docker";

	// The job of the workflow of the branches that computes the matrices.
	private const string PREPARE_JOB = "prepare";

	private const string BERTH_DOCKER_GATE = "test-linux";

	// The matrices of the groups with runtimes, as the job that computes them names them.
	private static readonly string[] _runtimeMatrices = ["linux-runtimes", "windows-runtimes"];

	private const string PUBLISH_JOB = "publish";

	private const string BERTH_MODULE_TESTS = "test/berth/Modules/";

	// The runtimes that each run every module.
	private static readonly string[] _moduleRuntimes = ["wslc", "wsl"];

	// A comparison with an empty value asks whether an entry has one, so it names no leg.
	private static readonly Regex _matrixComparison = new(
		@"matrix\.(?<key>[A-Za-z0-9_-]+)\s*[!=]=\s*'(?<value>[^']+)'",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5));

	private static readonly string[] _statusFunctions = ["always(", "cancelled(", "failure("];

	private static readonly string[] _berthLegs =
	[
		"core", "data", "search", "cloud", "messaging",
	];

	// The groups with runtimes; the legs of the modules differ from those of the Linux groups.
	private static readonly string[] _berthRuntimeGroups =
	[
		"berth-nerdctl-core", "berth-nerdctl-modules", "berth-core-wslc", "berth-core-wsl", "berth-modules-databases",
		"berth-modules-relational", "berth-modules-document", "berth-modules-search", "berth-modules-analytics",
		"berth-modules-messaging", "berth-modules-cloud", "berth-modules-tooling",
		"berth-modules-sidecar", "berth-selection", "berth-network-wslc", "berth-network-wsl",
		"berth-windows-engine",
	];

	/// <summary>Test projects that CI builds and that no run may run.</summary>
	/// <remarks>
	/// mongot in the image of the Atlas Local module is licensed to holders of a bought MongoDB Atlas subscription only. Running the
	/// Couchbase Server, Db2 or Seq image accepts its agreement, as does using the RavenDB image, and the free Seq tier may not be used
	/// on behalf of another person. DynamoDB Local is licensed to holders of an AWS account only, and the terms of the Kusto emulator
	/// forbid use for commercial, non-profit or revenue-generating activities.
	/// </remarks>
	public static readonly ImmutableArray<string> ProjectsNeverRun =
	[
		"test/berth/Modules/Couchbase/Berth.Modules.Couchbase.Tests.csproj",
		"test/berth/Modules/Db2/Berth.Modules.Db2.Tests.csproj",
		"test/berth/Modules/DynamoDb/Berth.Modules.DynamoDb.Tests.csproj",
		"test/berth/Modules/Kusto/Berth.Modules.Kusto.Tests.csproj",
		"test/berth/Modules/MongoDbAtlasLocal/Berth.Modules.MongoDbAtlasLocal.Tests.csproj",
		"test/berth/Modules/RavenDb/Berth.Modules.RavenDb.Tests.csproj",
		"test/berth/Modules/Seq/Berth.Modules.Seq.Tests.csproj",
	];

	/// <summary>Test projects of the Windows CI filter alone that CI does not run: it does not test Sap.GuiScripting.</summary>
	public static readonly ImmutableArray<string> WindowsProjectsNotRun =
	[
		"test/sap/GuiScripting/Sap.GuiScripting.Tests.csproj",
		"test/sap/Testing/Sap.GuiScripting.Testing.Tests.csproj",
	];

	// Projects outside the SSH product that have to run on Windows: certificate, TLS and path handling differ there.
	private static readonly string[] _windowsProjects =
	[
		"test/nettiller/Core/NetTiller.Core.Tests.csproj",
		"test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj",
		"test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj",
	];

	// SSH test projects whose every test needs Linux containers.
	private static readonly string[] _sshProjectsNotRunOnWindows = ["test/ssh/Interop/Ssh.Interop.Tests.csproj"];

	// A product whose tests would keep one job for more than a quarter of an hour has several groups.
	private static readonly string[] _browserGroups = ["browser", "browser-screens"];

	private static readonly string[] _wasmBrowserGroups = ["browser-wasm", "browser-wasm-screens", "browser-wasm-accessibility"];

	private static readonly string[] _foundationGroups = ["foundation", "foundation-containers"];

	private static readonly string[] _workflowGroups = ["workflow", "workflow-store", "workflow-steps-infrastructure"];

	private static readonly string[] _sshGroups = ["ssh", "ssh-system", "ssh-server", "ssh-interop"];

	private static readonly string[] _netTillerGroups = ["nettiller", "nettiller-protocols", "nettiller-management"];

	// Four products whose tests are too short for a job each.
	private static readonly string[] _smallProductGroups = ["dtfx-logmgmt-servicenow"];

	// Longest prefix first where one is below another.
	private static readonly (string Prefix, string[] Groups)[] _folders =
	[
		("test/architecture/", ["architecture"]),
		("test/foundation/WinNative/", ["winnative"]),
		("test/foundation/", _foundationGroups),
		("test/apps/Cli/", _foundationGroups),
		("test/apps/OpsRotaPlus/", ["opsrotaplus"]),
		("test/apps/Workflow/", _workflowGroups),
		("test/workflow/Api/", ["workflow-api"]),
		("test/workflow/Store/Http/", ["workflow-store-http"]),
		("test/workflow/Steps/Kafka/", ["workflow-brokers"]),
		("test/workflow/Steps/RabbitMq/", ["workflow-brokers"]),
		("test/workflow/Steps/ServiceBus/", ["workflow-brokers"]),
		("test/workflow/Steps/Sqs/", ["workflow-cloud"]),
		("test/workflow/Steps/S3/", ["workflow-cloud"]),
		("test/workflow/Steps/AzureBlob/", ["workflow-cloud"]),
		("test/workflow/", _workflowGroups),
		("test/samples/Agents/", _workflowGroups),
		("test/samples/Web/", _workflowGroups),
		("test/samples/DTFx/", _smallProductGroups),
		("test/dtfx/", _smallProductGroups),
		("test/dashboards/", _smallProductGroups),
		("test/samples/OpsRotaPlus/", ["opsrotaplus"]),
		("test/opsrotaplus/", ["opsrotaplus"]),
		("test/samples/LogMgmt/", _smallProductGroups),
		("test/logmgmt/", _smallProductGroups),
		("test/servicenow/", _smallProductGroups),
		(CiTestSelectionRules.SSH_TEST_FOLDER, _sshGroups),
		("test/nettiller/Drivers/", ["nettiller-drivers"]),
		("test/nettiller/Workflow/", ["nettiller-engines"]),
		("test/nettiller/DTFx/", ["nettiller-engines"]),
		("test/nettiller/Samples/", ["nettiller-engines"]),
		("test/nettiller/", _netTillerGroups),
	];

	/// <summary>Gets the groups that run the integration hosts of NetTiller and their labs.</summary>
	public static IReadOnlyList<string> NetTillerIntegrationGroups { get; } =
		[
			.. CiTimeoutRules.LabExcludingGroups,
			.. CiTimeoutRules.LabGroups,
		];

	/// <summary>Gets the groups that may run a test project.</summary>
	/// <param name="project">The path of the project from the root of the repository, with forward slashes.</param>
	/// <returns>The ids of the groups; empty when no group is meant for a project in that folder.</returns>
	public static IReadOnlyList<string> GroupsFor(string project)
	{
		ArgumentNullException.ThrowIfNull(project);

		if (project.StartsWith("test/nettiller/Integration/", StringComparison.Ordinal))
		{
			return NetTillerIntegrationGroups;
		}

		if (project.EndsWith(".Selenium.Tests.csproj", StringComparison.Ordinal))
		{
			return project.Contains(".Wasm.", StringComparison.Ordinal) ? _wasmBrowserGroups : _browserGroups;
		}

		if (project.StartsWith("test/berth/", StringComparison.Ordinal))
		{
			return [.. _berthLegs.Select(static leg => "berth-" + leg), .. _berthRuntimeGroups];
		}

		return _folders.Where(folder => project.StartsWith(folder.Prefix, StringComparison.Ordinal)).Select(static folder => folder.Groups).FirstOrDefault() ?? [];
	}

	/// <summary>
	/// Judges the runs of a config: each runs a project of the product of its group, each test project of the Linux filter
	/// runs on Linux, and the projects that have to run on Windows do.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <param name="testProjects">The test projects of the Linux solution filter, as paths from the root of the repository.</param>
	/// <returns>One message per problem; empty when every project sits in its group.</returns>
	public static List<string> FindViolations(CiConfig config, IEnumerable<string> testProjects)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(testProjects);

		List<string> violations =
		[
			.. config.Runs
				.Where(static pair => pair.Run.IsTest && !GroupsFor(pair.Run.Project!).Contains(pair.Group.Id, StringComparer.Ordinal))
				.Select(static pair => $"{pair.Group.Id}: run '{pair.Run.Title}' runs {pair.Run.Project}, which belongs to {Describe(GroupsFor(pair.Run.Project!))}."),
		];

		HashSet<string> linux = RunOn(config, CiConfig.LINUX);
		HashSet<string> windows = RunOn(config, CiConfig.WINDOWS);
		violations.AddRange(config.Runs.Where(static pair => pair.Run.IsTest).Select(static pair => pair.Run.Project!).Distinct(StringComparer.Ordinal).Where(ProjectsNeverRun.Contains).Select(static project => $"{project}: a run runs it, and CI may not."));
		foreach (string project in testProjects.Where(static project => !ProjectsNeverRun.Contains(project)))
		{
			if (!linux.Contains(project))
			{
				violations.Add($"{project}: no run on Linux runs it; it belongs to {Describe(GroupsFor(project))}.");
			}

			if (!windows.Contains(project)
				&& (CiTestSelectionRules.IsSshTestProject(project) || _windowsProjects.Contains(project, StringComparer.Ordinal))
				&& !_sshProjectsNotRunOnWindows.Contains(project, StringComparer.Ordinal))
			{
				violations.Add($"{project}: no run on Windows runs it.");
			}
		}

		return violations;
	}

	/// <summary>
	/// Judges the test projects that only the Windows CI solution filter holds: each runs on Windows from the Windows build output, unless it is declared as not run.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <param name="windowsOnlyTestProjects">The test projects of the Windows CI filter that the Linux filter leaves out.</param>
	/// <returns>One message per project that CI would build and never run; empty when there is none.</returns>
	public static List<string> FindWindowsOnlyViolations(CiConfig config, IEnumerable<string> windowsOnlyTestProjects)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(windowsOnlyTestProjects);

		HashSet<string> run =
		[
			.. config.Runs
				.Where(static pair => pair.Run.IsTest && pair.Group.Runtimes.IsEmpty && pair.Group.WindowsBuild && pair.Group.OsOf(pair.Run).Contains(CiConfig.WINDOWS))
				.Select(static pair => pair.Run.Project!),
		];
		return
		[
			.. windowsOnlyTestProjects
				.Where(project => !run.Contains(project) && !WindowsProjectsNotRun.Contains(project))
				.Select(static project => $"{project}: only the Windows CI solution filter holds it and no run of a group with windowsBuild runs it on Windows."),
		];
	}

	/// <summary>
	/// Judges the comparisons of a workflow with a value of the matrix: each compared value belongs to an entry of the matrix of
	/// its job, because a misspelled one leaves its step unrun while the other rules still count it.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per comparison with a value that no entry of the matrix has; empty when there is none.</returns>
	public static List<string> FindUnknownLegViolations(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, WorkflowJob> jobs = CiWorkflowText.ReadJobs(workflow);
		List<string> violations = [];
		string? job = null;
		foreach (string raw in workflow.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			if (line.TrimStart().StartsWith('#'))
			{
				continue;
			}

			if (line.Length > 3 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ' && line.EndsWith(':'))
			{
				job = line[2..^1];
				continue;
			}

			foreach (Match comparison in _matrixComparison.Matches(line))
			{
				string key = comparison.Groups["key"].Value;
				string value = comparison.Groups["value"].Value;
				if (job is null || !jobs.TryGetValue(job, out WorkflowJob? current)
					|| !current.Matrix.Any(entry => string.Equals(entry.GetValueOrDefault(key)?.Trim('\'', '"'), value, StringComparison.Ordinal)))
				{
					violations.Add($"{job}: compares matrix.{key} with '{value}', which no entry of the matrix of the job has.");
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Judges the groups with runtimes: those of wslc and those of wsl each run every test project of a module that CI may run.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <param name="testProjects">The test projects of the Linux solution filter, as paths from the root of the repository.</param>
	/// <returns>One message per runtime and project; empty when both run every module.</returns>
	public static List<string> FindModuleViolations(CiConfig config, IEnumerable<string> testProjects)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(testProjects);

		string[] modules = [.. testProjects.Where(static project => project.StartsWith(BERTH_MODULE_TESTS, StringComparison.Ordinal) && !ProjectsNeverRun.Contains(project))];
		List<string> violations = [];
		foreach (string runtime in _moduleRuntimes)
		{
			HashSet<string> run =
			[
				.. config.Runs
					.Where(pair => pair.Run.IsTest && pair.Group.Runtimes.Contains(runtime))
					.Select(static pair => pair.Run.Project!),
			];
			violations.AddRange(modules.Where(project => !run.Contains(project)).Select(project => $"{runtime}: no group runs {project}."));
		}

		return violations;
	}

	/// <summary>
	/// Judges where the groups with runtimes run: nerdctl on Linux alone, every other runtime on Windows alone and from the
	/// Windows build output, whose compiled-in paths the tests of Berth read.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per group that runs elsewhere; empty when there is none.</returns>
	public static List<string> FindRuntimeViolations(CiConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		return
		[
			.. config.Groups
				.Where(static group => !group.Runtimes.IsEmpty)
				.Where(static group => !(group.Runtimes is ["nerdctl"] && group.Os is [CiConfig.LINUX])
					&& !(!group.Runtimes.Contains("nerdctl") && group.Os is [CiConfig.WINDOWS] && group.WindowsBuild))
				.Select(static group => $"{group.Id}: nerdctl runs on Linux alone, and every other runtime on Windows alone with windowsBuild."),
		];
	}

	/// <summary>
	/// Judges whether every job of Berth gates the packages: the publish job needs the Linux tests and a job per matrix of the
	/// runtimes; none of these has a condition; no job of the test workflow has one or continues on error, because a skipped
	/// job or a hidden failure does not fail the call; and the workflow of the branches runs both matrices of the runtimes and
	/// holds no other job with steps of its own than the one of Docker and the one that computes the matrices.
	/// </summary>
	/// <param name="publishWorkflow">The text of the workflow of the products, which publishes.</param>
	/// <param name="branchWorkflow">The text of the workflow of the branches.</param>
	/// <param name="testWorkflow">The text of the workflow that runs the test groups.</param>
	/// <returns>One message per problem; empty when every job of Berth gates the packages.</returns>
	public static List<string> FindBerthGateViolations(string publishWorkflow, string branchWorkflow, string testWorkflow)
	{
		ArgumentNullException.ThrowIfNull(publishWorkflow);
		ArgumentNullException.ThrowIfNull(branchWorkflow);
		ArgumentNullException.ThrowIfNull(testWorkflow);

		Dictionary<string, WorkflowJob> publish = CiWorkflowText.ReadJobs(publishWorkflow);
		List<string> violations = [];
		List<string> gates = [BERTH_DOCKER_GATE];
		foreach (string matrix in _runtimeMatrices)
		{
			string[] calls = [.. CallsOfTheMatrix(publishWorkflow, matrix)];
			gates.AddRange(calls);
			if (calls.Length == 0)
			{
				violations.Add($"{CiWorkflowText.MAIN}: no job runs the matrix {matrix}, so its jobs do not gate {PUBLISH_JOB}.");
			}

			if (!CallsOfTheMatrix(branchWorkflow, matrix).Any())
			{
				violations.Add($"{BERTH_WORKFLOW}: no job runs the matrix {matrix}.");
			}
		}

		if (!publish.TryGetValue(PUBLISH_JOB, out WorkflowJob? release))
		{
			violations.Add($"{PUBLISH_JOB}: the job is missing from {CiWorkflowText.MAIN}.");
		}
		else
		{
			// A status function in the condition replaces the implicit success() of the jobs it needs.
			if (release.Condition is { } condition && _statusFunctions.Any(function => condition.Contains(function, StringComparison.Ordinal)))
			{
				violations.Add($"{PUBLISH_JOB}: its if: calls a status function, so it can run although a job that it needs failed.");
			}

			violations.AddRange(gates.Where(gate => !release.Needs.Contains(gate, StringComparer.Ordinal))
				.Select(static gate => $"{PUBLISH_JOB}: does not need {gate}, so a failed test of Berth does not stop the packages."));
		}

		violations.AddRange(gates.Where(gate => publish.TryGetValue(gate, out WorkflowJob? job) && job.Condition is not null)
			.Select(static gate => $"{gate}: has an if:, so a run can skip it."));

		Dictionary<string, WorkflowJob> called = CiWorkflowText.ReadJobs(testWorkflow);
		if (called.Count == 0)
		{
			violations.Add($"{CiWorkflowText.TEST}: has no job.");
		}

		violations.AddRange(called.Values.Where(static job => job.Condition is not null)
			.Select(static job => $"{CiWorkflowText.TEST}: the job {job.Name} has an if:, and a skipped job does not fail the call."));
		if (testWorkflow.Split('\n').Any(static line => line.TrimStart(' ', '-').StartsWith("continue-on-error:", StringComparison.Ordinal)))
		{
			violations.Add($"{CiWorkflowText.TEST}: continue-on-error hides a failure from {PUBLISH_JOB}.");
		}

		violations.AddRange(CiWorkflowText.ReadJobs(branchWorkflow).Values
			.Where(static job => job.Uses is null
				? job.Name is not BERTH_DOCKER_JOB and not PREPARE_JOB
				: job.Uses is not ("./" + CiWorkflowText.BUILD) and not ("./" + CiWorkflowText.TEST))
			.Select(static job => $"{BERTH_WORKFLOW}: the job {job.Name} does not gate {PUBLISH_JOB}; a test of Berth belongs in a group of the CI config."));

		return violations;
	}

	// The keys of the jobs that run the test workflow with a matrix of prepare.
	private static IEnumerable<string> CallsOfTheMatrix(string workflow, string matrix) =>
		CiWorkflowText.Jobs(workflow)
			.Where(job => job.Value.Contains("uses: ./" + CiWorkflowText.TEST) && job.Value.Contains($"matrix: ${{{{ needs.prepare.outputs.{matrix} }}}}"))
			.Select(static job => job.Key);

	private static HashSet<string> RunOn(CiConfig config, string os) =>
		config.Runs.Where(pair => pair.Run.IsTest && pair.Group.Runtimes.IsEmpty && pair.Group.OsOf(pair.Run).Contains(os)).Select(static pair => pair.Run.Project!).ToHashSet(StringComparer.Ordinal);

	private static string Describe(IReadOnlyList<string> groups)
		=> groups.Count == 0 ? "no group (its folder is not mapped to a product)" : string.Join(" or ", groups);
}
