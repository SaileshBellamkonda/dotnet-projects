// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Architecture;

/// <summary>
/// Which job of the CI workflow runs which test project: the jobs of a product, decided by the folder of the project. Also
/// which jobs of Berth gate the packages.
/// </summary>
/// <remarks>
/// <para>
/// A project belongs to <c>test-&lt;product&gt;</c> of the product whose code it tests. The folder below <c>test/</c> names the
/// product, except for the apps and the samples, which belong to the product they run or demonstrate. Two kinds of test have
/// jobs of their own, because their runners differ: the browser tests and the integration hosts of NetTiller with their
/// ContainerLab labs (<see cref="NetTillerIntegrationJobs"/>).
/// </para>
/// <para>
/// A job that runs longer than 30 minutes is cancelled, so work that does not fit is split, by folder too: the NetTiller
/// drivers and NetTiller on the orchestration engines have their own jobs, and so do the browser tests of the WebAssembly host.
/// </para>
/// <para>
/// The job that builds the other platforms (<c>build-other-os</c>) holds only the test steps that Windows needs:
/// <c>WinNative.Tests</c>, <c>NetTiller.Protocol.RestConf.Tests</c> and <c>NetTiller.Protocol.NetConf.Tests</c> without a filter, the path guard classes of
/// <c>NetTiller.Core.Tests</c>, and the SSH test projects,
/// the SSH command-line tool's included, without the pending cases, because that product is supported on Windows as well as on
/// Linux. Each SSH test project of the Linux solution filter must have such a step, unless all of its tests need Linux
/// containers. For a project of the Linux solution filter a step of this job comes on top of
/// the step in the job of the product and does not replace it; a test project that only the Windows CI solution filter holds has no other job (<see cref="FindWindowsOnlyViolations"/>).
/// The step rules do not read the <c>if:</c> of a step, so they do not tell on which leg of the matrix a step runs;
/// <see cref="FindUnknownLegViolations"/> checks that a compared value names a leg.
/// </para>
/// <para>
/// Berth runs containers on more than one runtime, so its modules are also tested by the module jobs of a workflow of its own,
/// one job per runtime, whose matrix lists the projects of each leg (<see cref="FindModuleLegViolations"/>).
/// </para>
/// <para>
/// The workflow of the products and the one of the branches both call the workflow of the runtimes, so that each of its jobs
/// gates the packages (<see cref="FindBerthGateViolations"/>).
/// </para>
/// </remarks>
internal static class CiJobRules
{
	/// <summary>The workflow that runs the tests of Berth on a push to a branch on which the workflow of the products does not run.</summary>
	public const string BERTH_WORKFLOW = ".github/workflows/berth.yml";

	/// <summary>
	/// The workflow that runs the tests of Berth on the runtimes that the jobs of the products do not cover. Other workflows call it,
	/// and each of its jobs gates the packages.
	/// </summary>
	public const string BERTH_RUNTIMES_WORKFLOW = ".github/workflows/berth-runtimes.yml";

	private const string BERTH_CALL = "./" + BERTH_RUNTIMES_WORKFLOW;

	// The one job of Berth that pack does not reach through the call: the job of the products runs the same tests on the same engine.
	private const string BERTH_DOCKER_JOB = "docker";

	private const string BERTH_DOCKER_GATE = "test-berth";

	private const string PACK_JOB = "pack";

	private const string BERTH_MODULE_TESTS = "test/berth/Modules/";

	private const string BROWSER_JOB = "test-browser";

	private const string WASM_BROWSER_JOB = "test-browser-wasm";

	private const string OTHER_PLATFORMS_JOB = "build-other-os";

	// The jobs of the workflow of the runtimes that run the tests of the modules, one per runtime.
	private static readonly string[] _berthModuleJobs = ["wslc-modules", "wsl-modules"];

	private static readonly Regex _matrixComparison = new(
		@"matrix\.(?<key>[A-Za-z0-9_-]+)\s*[!=]=\s*'(?<value>[^']*)'",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5));

	private const string SYSTEM_EXCLUSION = " --filter-not-trait Category=WindowsSystem";

	// The exact filter of each, empty for none. The test action splits it at white space and keeps quotes as part of a value.
	private static readonly (string Project, string Filter)[] _windowsSteps =
	[
		("test/foundation/WinNative/WinNative.Tests.csproj", string.Empty),
		("test/nettiller/Core/NetTiller.Core.Tests.csproj", "--filter-class *LocalPathGuard*"),
		("test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj", string.Empty),
		("test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj", string.Empty),
	];

	// Test projects of the Windows CI filter alone that no step runs: CI does not test Sap.GuiScripting or its testing package.
	private static readonly string[] _windowsProjectsNotRun =
	[
		"test/sap/GuiScripting/Sap.GuiScripting.Tests.csproj",
		"test/sap/Testing/Sap.GuiScripting.Testing.Tests.csproj",
	];

	// Test projects that CI builds, as part of their archive, and that no step may run. mongot in the image of the Atlas
	// Local module is licensed to holders of a bought MongoDB Atlas subscription only. Running the Couchbase Server, Db2
	// or Seq image accepts its agreement, as does using the RavenDB image, and the free Seq tier may not be used on behalf
	// of another person. DynamoDB Local is licensed to holders of an AWS account only, and the terms of the Kusto emulator
	// forbid use for commercial, non-profit or revenue-generating activities.
	private static readonly string[] _projectsNeverRun =
	[
		"test/berth/Modules/Couchbase/Berth.Modules.Couchbase.Tests.csproj",
		"test/berth/Modules/Db2/Berth.Modules.Db2.Tests.csproj",
		"test/berth/Modules/DynamoDb/Berth.Modules.DynamoDb.Tests.csproj",
		"test/berth/Modules/Kusto/Berth.Modules.Kusto.Tests.csproj",
		"test/berth/Modules/MongoDbAtlasLocal/Berth.Modules.MongoDbAtlasLocal.Tests.csproj",
		"test/berth/Modules/RavenDb/Berth.Modules.RavenDb.Tests.csproj",
		"test/berth/Modules/Seq/Berth.Modules.Seq.Tests.csproj",
	];

	// SSH test projects whose every test needs Linux containers, which the Windows runner cannot run.
	private static readonly string[] _sshProjectsNotRunOnWindows =
	[
		"test/ssh/Interop/Ssh.Interop.Tests.csproj",
	];

	// Longest prefix first where one is below another.
	private static readonly (string Prefix, string Job)[] _folders =
	[
		("test/architecture/", "test-architecture"),
		("test/foundation/", "test-foundation"),
		("test/apps/Cli/", "test-foundation"),
		("test/apps/OpsRotaPlus/", "test-opsrotaplus"),
		("test/apps/Workflow/", "test-workflow"),
		("test/workflow/Api/", "test-workflow-api"),
		("test/workflow/Store/Http/", "test-workflow-api"),
		("test/workflow/Steps/Kafka/", "test-workflow-brokers"),
		("test/workflow/Steps/RabbitMq/", "test-workflow-brokers"),
		("test/workflow/Steps/ServiceBus/", "test-workflow-brokers"),
		("test/workflow/Steps/Sqs/", "test-workflow-brokers"),
		("test/workflow/Steps/S3/", "test-workflow-storage"),
		("test/workflow/Steps/AzureBlob/", "test-workflow-storage"),
		("test/workflow/", "test-workflow"),
		("test/samples/Agents/", "test-workflow"),
		("test/samples/Web/", "test-workflow"),
		("test/samples/DTFx/", "test-dtfx"),
		("test/dtfx/", "test-dtfx"),
		("test/opsrotaplus/", "test-opsrotaplus"),
		("test/logmgmt/", "test-logmgmt"),
		("test/servicenow/", "test-servicenow"),
		("test/berth/", "test-berth"),
		(CiTestSelectionRules.SSH_TEST_FOLDER, "test-ssh"),
		("test/nettiller/Drivers/", "test-nettiller-drivers"),
		("test/nettiller/Workflow/", "test-nettiller-engines"),
		("test/nettiller/DTFx/", "test-nettiller-engines"),
		("test/nettiller/Samples/", "test-nettiller-engines"),
		("test/nettiller/", "test-nettiller"),
	];

	/// <summary>Gets the jobs that run the integration hosts of NetTiller and their labs.</summary>
	/// <value>The keys of the jobs below <c>jobs:</c>.</value>
	public static IReadOnlyList<string> NetTillerIntegrationJobs { get; } =
		[
			"test-nettiller-standalone",
			"test-nettiller-workflow",
			"test-nettiller-workflow-docker",
			"test-nettiller-dtfx",
			"test-nettiller-dtfx-docker",
			"test-clab",
			"test-clab-dtfx",
			"test-live",
		];

	/// <summary>Gets the jobs that may run a test project.</summary>
	/// <param name="project">The path of the project from the root of the repository, with forward slashes.</param>
	/// <returns>The keys of the jobs; empty when no job is meant for a project in that folder.</returns>
	public static IReadOnlyList<string> JobsFor(string project)
	{
		ArgumentNullException.ThrowIfNull(project);

		if (project.StartsWith("test/nettiller/Integration/", StringComparison.Ordinal))
		{
			return NetTillerIntegrationJobs;
		}

		if (project.EndsWith(".Selenium.Tests.csproj", StringComparison.Ordinal))
		{
			return [project.Contains(".Wasm.", StringComparison.Ordinal) ? WASM_BROWSER_JOB : BROWSER_JOB];
		}

		string? job = _folders.Where(folder => project.StartsWith(folder.Prefix, StringComparison.Ordinal)).Select(static folder => folder.Job).FirstOrDefault();
		return job is null ? [] : [job];
	}

	/// <summary>
	/// Judges the test steps of a workflow: each runs a project of the product of its job, the job of the other platforms holds
	/// no step but the Windows ones, each test project has a step in a job of its product, and each SSH test project also has one
	/// in the job of the other platforms.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <param name="testProjects">The test projects of the Linux solution filter, as paths from the root of the repository.</param>
	/// <returns>One message per problem; empty when every project sits in its job.</returns>
	public static List<string> FindViolations(string workflow, IEnumerable<string> testProjects)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(testProjects);

		List<WorkflowTestStep> steps = CiTestSelectionRules.ReadSteps(workflow);
		List<string> violations = [];

		foreach (WorkflowTestStep step in steps)
		{
			if (string.Equals(step.Job, OTHER_PLATFORMS_JOB, StringComparison.Ordinal))
			{
				if (!IsWindowsStep(step))
				{
					violations.Add($"{step.Job}: step '{step.Name}' is not a test step this job may hold: it may only run {DescribeWindowsSteps()}, each through the test action.");
				}
			}
			else if (step.Project is { } project && !JobsFor(project).Contains(step.Job, StringComparer.Ordinal))
			{
				violations.Add($"{step.Job}: step '{step.Name}' runs {project}, which belongs to {Describe(JobsFor(project))}.");
			}
		}

		HashSet<string> run = steps.Where(static step => !string.Equals(step.Job, OTHER_PLATFORMS_JOB, StringComparison.Ordinal))
			.Select(static step => step.Project).OfType<string>().ToHashSet(StringComparer.Ordinal);
		violations.AddRange(run.Where(static project => _projectsNeverRun.Contains(project, StringComparer.Ordinal))
			.Select(static project => $"{project}: a step runs it, and CI may not."));
		violations.AddRange(testProjects.Where(project => !run.Contains(project) && !_projectsNeverRun.Contains(project, StringComparer.Ordinal)).Select(project => $"{project}: no step runs it; it belongs to {Describe(JobsFor(project))}."));

		HashSet<string> runOnOtherPlatforms = steps.Where(static step => string.Equals(step.Job, OTHER_PLATFORMS_JOB, StringComparison.Ordinal))
			.Select(static step => step.Project).OfType<string>().ToHashSet(StringComparer.Ordinal);
		violations.AddRange(testProjects
			.Where(project => CiTestSelectionRules.IsSshTestProject(project)
				&& !runOnOtherPlatforms.Contains(project) && !_sshProjectsNotRunOnWindows.Contains(project, StringComparer.Ordinal))
			.Select(static project => $"{project}: no step of {OTHER_PLATFORMS_JOB} runs it; the SSH tests run on Windows too."));

		return [.. violations.Distinct(StringComparer.Ordinal)];
	}

	/// <summary>
	/// Judges the test projects that only the Windows CI solution filter holds: each needs a step in the job of the other platforms, unless it is declared as not run.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <param name="windowsOnlyTestProjects">The test projects of the Windows CI filter that the Linux filter leaves out, as paths from the root of the repository.</param>
	/// <returns>One message per project that CI would build and never run; empty when there is none.</returns>
	public static List<string> FindWindowsOnlyViolations(string workflow, IEnumerable<string> windowsOnlyTestProjects)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(windowsOnlyTestProjects);

		HashSet<string> run = CiTestSelectionRules.ReadSteps(workflow)
			.Where(static step => string.Equals(step.Job, OTHER_PLATFORMS_JOB, StringComparison.Ordinal))
			.Select(static step => step.Project).OfType<string>().ToHashSet(StringComparer.Ordinal);
		return
		[
			.. windowsOnlyTestProjects
				.Where(project => !run.Contains(project) && !_windowsProjectsNotRun.Contains(project, StringComparer.Ordinal))
				.Select(static project => $"{project}: only the Windows CI solution filter holds it and no step of {OTHER_PLATFORMS_JOB} runs it."),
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

		Dictionary<string, WorkflowJob> jobs = CiTimeoutRules.ReadJobs(workflow);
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
	/// Judges the legs of the module jobs of the workflow of the runtimes: the legs of each job hold every test project of a module,
	/// and none that CI may not run.
	/// </summary>
	/// <param name="workflow">The text of the workflow of the runtimes.</param>
	/// <param name="testProjects">The test projects of the Linux solution filter, as paths from the root of the repository.</param>
	/// <returns>One message per job and project; empty when the legs of every module job are complete.</returns>
	public static List<string> FindModuleLegViolations(string workflow, IEnumerable<string> testProjects)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(testProjects);

		Dictionary<string, WorkflowJob> jobs = CiTimeoutRules.ReadJobs(workflow);
		string[] modules = [.. testProjects.Where(static project => project.StartsWith(BERTH_MODULE_TESTS, StringComparison.Ordinal))];
		List<string> violations = [];

		foreach (string job in _berthModuleJobs)
		{
			HashSet<string> run = jobs.TryGetValue(job, out WorkflowJob? current)
				? current.Matrix.SelectMany(static entry => entry.GetValueOrDefault("projects", string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet(StringComparer.Ordinal)
				: [];

			violations.AddRange(_projectsNeverRun.Where(run.Contains).Select(project => $"{job}: a leg runs {project}, which CI may not run."));
			violations.AddRange(modules.Where(project => !run.Contains(project) && !_projectsNeverRun.Contains(project, StringComparer.Ordinal)).Select(project => $"{job}: no leg runs {project}."));
		}

		return violations;
	}

	/// <summary>
	/// Judges whether every job of Berth gates the packages: the pack job needs a job that calls the workflow of the runtimes and the
	/// job that runs what the docker job runs; none of these has a condition; no job of the called workflow has one or continues on
	/// error, because a skipped job or a hidden failure does not fail the call; and the workflow of the branches holds no job beside
	/// the docker job and the call.
	/// </summary>
	/// <param name="publishWorkflow">The text of the workflow of the products, which packs and publishes.</param>
	/// <param name="branchWorkflow">The text of the workflow of the branches.</param>
	/// <param name="runtimesWorkflow">The text of the workflow of the runtimes.</param>
	/// <returns>One message per problem; empty when every job of Berth gates the packages.</returns>
	public static List<string> FindBerthGateViolations(string publishWorkflow, string branchWorkflow, string runtimesWorkflow)
	{
		ArgumentNullException.ThrowIfNull(publishWorkflow);
		ArgumentNullException.ThrowIfNull(branchWorkflow);
		ArgumentNullException.ThrowIfNull(runtimesWorkflow);

		Dictionary<string, WorkflowJob> publish = CiTimeoutRules.ReadJobs(publishWorkflow);
		List<WorkflowJob> calls = [.. publish.Values.Where(static job => string.Equals(job.Uses, BERTH_CALL, StringComparison.Ordinal))];
		string[] gates = [BERTH_DOCKER_GATE, .. calls.Select(static job => job.Name)];
		List<string> violations = [];

		if (calls.Count == 0)
		{
			violations.Add($"{CiTimeoutRules.WORKFLOW}: no job calls {BERTH_CALL}, so none of its jobs gates {PACK_JOB}.");
		}

		if (!publish.TryGetValue(PACK_JOB, out WorkflowJob? pack))
		{
			violations.Add($"{PACK_JOB}: the job is missing from {CiTimeoutRules.WORKFLOW}.");
		}
		else
		{
			if (pack.Condition is not null)
			{
				violations.Add($"{PACK_JOB}: has an if:, so it can run although a job that it needs failed.");
			}

			violations.AddRange(gates.Where(gate => !pack.Needs.Contains(gate, StringComparer.Ordinal))
				.Select(static gate => $"{PACK_JOB}: does not need {gate}, so a failed test of Berth does not stop the packages."));
		}

		violations.AddRange(gates.Where(gate => publish.TryGetValue(gate, out WorkflowJob? job) && job.Condition is not null)
			.Select(static gate => $"{gate}: has an if:, so a run can skip it."));

		Dictionary<string, WorkflowJob> runtimes = CiTimeoutRules.ReadJobs(runtimesWorkflow);
		if (runtimes.Count == 0)
		{
			violations.Add($"{BERTH_RUNTIMES_WORKFLOW}: has no job.");
		}

		violations.AddRange(runtimes.Values.Where(static job => job.Condition is not null)
			.Select(static job => $"{BERTH_RUNTIMES_WORKFLOW}: the job {job.Name} has an if:, and a skipped job does not fail the call."));

		if (runtimesWorkflow.Split('\n').Any(static line => line.TrimStart(' ', '-').StartsWith("continue-on-error:", StringComparison.Ordinal)))
		{
			violations.Add($"{BERTH_RUNTIMES_WORKFLOW}: continue-on-error hides a failure from {PACK_JOB}.");
		}

		violations.AddRange(CiTimeoutRules.ReadJobs(branchWorkflow).Values
			.Where(static job => !string.Equals(job.Name, BERTH_DOCKER_JOB, StringComparison.Ordinal) && !string.Equals(job.Uses, BERTH_CALL, StringComparison.Ordinal))
			.Select(static job => $"{BERTH_WORKFLOW}: the job {job.Name} does not gate {PACK_JOB}; a job of Berth belongs in {BERTH_RUNTIMES_WORKFLOW}."));

		return violations;
	}

	private static bool IsWindowsStep(WorkflowTestStep step)
		=> !step.Direct && (IsSshStep(step) || _windowsSteps.Any(allowed => string.Equals(step.Project, allowed.Project, StringComparison.Ordinal)
			&& string.Equals(step.Options ?? string.Empty, allowed.Filter, StringComparison.Ordinal)));

	private static bool IsSshStep(WorkflowTestStep step)
		=> step.Project is { } project && CiTestSelectionRules.IsSshTestProject(project)
			// An SSH project with tests that need SYSTEM leaves those to the step that runs them as SYSTEM.
			&& (string.Equals(step.Options, CiTestSelectionRules.PENDING_EXCLUSION, StringComparison.Ordinal)
				|| string.Equals(step.Options, CiTestSelectionRules.PENDING_EXCLUSION + SYSTEM_EXCLUSION, StringComparison.Ordinal));

	private static string DescribeWindowsSteps()
		=> string.Join(", ", _windowsSteps.Select(static allowed => allowed.Project + (allowed.Filter.Length == 0 ? " without a filter" : $" with the filter '{allowed.Filter}'")))
			+ $" and the SSH test projects (below {CiTestSelectionRules.SSH_TEST_FOLDER}, and the SSH command-line tool's) with the filter '{CiTestSelectionRules.PENDING_EXCLUSION}'";

	private static string Describe(IReadOnlyList<string> jobs)
		=> jobs.Count == 0 ? "no job (its folder is not mapped to a product)" : string.Join(" or ", jobs);
}
