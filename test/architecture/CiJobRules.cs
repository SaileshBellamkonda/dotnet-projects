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
/// </remarks>
internal static class CiJobRules
{
	private const string BROWSER_JOB = "test-browser";

	private const string WASM_BROWSER_JOB = "test-browser-wasm";

	// Longest prefix first where one is below another.
	private static readonly (string Prefix, string Job)[] _folders =
	[
		("test/architecture/", "test-architecture"),
		("test/foundation/", "test-foundation"),
		("test/apps/Cli/", "test-foundation"),
		("test/apps/Workflow/", "test-workflow"),
		("test/workflow/", "test-workflow"),
		("test/samples/Agents/", "test-workflow"),
		("test/samples/Web/", "test-workflow"),
		("test/samples/DTFx/", "test-dtfx"),
		("test/dtfx/", "test-dtfx"),
		("test/opsrotaplus/", "test-opsrotaplus"),
		("test/logmgmt/", "test-logmgmt"),
		("test/servicenow/", "test-servicenow"),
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
	/// Judges the test steps of a workflow: each runs a project of the product of its job, and each test project has a step.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <param name="testProjects">The test projects that CI has to run, as paths from the root of the repository.</param>
	/// <returns>One message per problem; empty when every project sits in its job.</returns>
	public static List<string> FindViolations(string workflow, IEnumerable<string> testProjects)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(testProjects);

		List<WorkflowTestStep> steps = CiTestSelectionRules.ReadSteps(workflow);
		List<string> violations = [];

		foreach (WorkflowTestStep step in steps)
		{
			if (step.Project is { } project && !JobsFor(project).Contains(step.Job, StringComparer.Ordinal))
			{
				violations.Add($"{step.Job}: step '{step.Name}' runs {project}, which belongs to {Describe(JobsFor(project))}.");
			}
		}

		HashSet<string> run = steps.Select(static step => step.Project).OfType<string>().ToHashSet(StringComparer.Ordinal);
		violations.AddRange(testProjects.Where(project => !run.Contains(project)).Select(project => $"{project}: no step runs it; it belongs to {Describe(JobsFor(project))}."));

		return [.. violations.Distinct(StringComparer.Ordinal)];
	}

	private static string Describe(IReadOnlyList<string> jobs)
		=> jobs.Count == 0 ? "no job (its folder is not mapped to a product)" : string.Join(" or ", jobs);
}
