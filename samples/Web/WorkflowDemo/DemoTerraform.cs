// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Web.WorkflowDemo.Platform;
using GoldBull.Workflow.Steps.Terraform;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The plan, approve and apply sample. It exists only when <c>Demo:Terraform:BinaryPath</c> names a <c>terraform</c> or <c>tofu</c> program of this
/// machine: without it the demo registers no step, no workflow and no approval group of it.
/// </summary>
/// <param name="BinaryPath">The program.</param>
/// <param name="PlanDirectory">Where the saved plans are kept.</param>
internal sealed record DemoTerraform(string BinaryPath, string PlanDirectory)
{
	/// <summary>The key of the program.</summary>
	public const string BINARY_PATH_KEY = "Demo:Terraform:BinaryPath";

	/// <summary>The key of the folder of the saved plans.</summary>
	public const string PLAN_DIRECTORY_KEY = "Demo:Terraform:PlanDirectory";

	/// <summary>The workspace of the sample, whose configuration the demo ships.</summary>
	public const string WORKSPACE = "demo";

	/// <summary>Reads the settings.</summary>
	/// <param name="configuration">The configuration to read.</param>
	/// <returns>The settings, or <see langword="null"/> when no program is configured.</returns>
	/// <exception cref="DemoStartupException">A path is not absolute.</exception>
	public static DemoTerraform? Read(IConfiguration configuration)
	{
		if (configuration[BINARY_PATH_KEY] is not { Length: > 0 } binary)
		{
			return null;
		}

		string plans = configuration[PLAN_DIRECTORY_KEY] is { Length: > 0 } configured
			? configured
			: Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoldBull", "WorkflowDemo", "terraform-plans");
		return Path.IsPathFullyQualified(binary) && Path.IsPathFullyQualified(plans)
			? new DemoTerraform(binary, plans)
			: throw new DemoStartupException($"{BINARY_PATH_KEY} and {PLAN_DIRECTORY_KEY} must be absolute paths.");
	}

	/// <summary>Sets the options of the Terraform steps.</summary>
	/// <param name="services">Where to register them.</param>
	public void Configure(IServiceCollection services)
		=> services.Configure<TerraformStepOptions>(options =>
		{
			options.BinaryPath = BinaryPath;
			options.WorkspaceRoot = Path.Join(AppContext.BaseDirectory, "terraform");
			options.PlanDirectory = PlanDirectory;
			options.AllowApply = true;
			options.Workspaces[WORKSPACE] = new TerraformWorkspaceOptions { Directory = WORKSPACE };
			options.InheritedEnvironment.Add("PATH");
			options.InheritedEnvironment.Add("HOME");
		});

	/// <summary>Registers the workflow and the steps on the worker of the platform hub.</summary>
	/// <param name="worker">The worker.</param>
	public static void Register(IWorkflowWorkerBuilder worker)
		=> worker.AddAnnotatedWorkflowsFrom(typeof(InfrastructureChangeWorkflow)).AddTerraformSteps();
}
