// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Which job of the CI workflow runs which test project: the jobs of a product, decided by the folder of the project.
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
/// The rule does not read the <c>if:</c> of a step, so it does not tell on which leg of the matrix a step runs.
/// </para>
/// </remarks>
internal static class CiJobRules
{
	private const string BROWSER_JOB = "test-browser";

	private const string WASM_BROWSER_JOB = "test-browser-wasm";

	private const string OTHER_PLATFORMS_JOB = "build-other-os";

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
		("test/workflow/Steps/RabbitMq/", "test-workflow-brokers"),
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
		violations.AddRange(testProjects.Where(project => !run.Contains(project)).Select(project => $"{project}: no step runs it; it belongs to {Describe(JobsFor(project))}."));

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
