// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>What the Terraform steps may work on. Everything is refused until it is listed or allowed here.</summary>
public sealed class TerraformStepOptions
{
	/// <summary>Gets or sets the absolute path of the <c>terraform</c> or <c>tofu</c> program that the operator installed.</summary>
	/// <value>Empty by default, so that nothing runs.</value>
	public string BinaryPath { get; set; } = string.Empty;

	/// <summary>Gets or sets the absolute folder that holds the configuration directories.</summary>
	/// <value>Empty by default, so that nothing runs. A directory outside it, also through a link, is refused.</value>
	public string WorkspaceRoot { get; set; } = string.Empty;

	/// <summary>Gets the workspaces that a request may name, by name.</summary>
	/// <value>Names compare by the character.</value>
	public IDictionary<string, TerraformWorkspaceOptions> Workspaces { get; } = new Dictionary<string, TerraformWorkspaceOptions>(StringComparer.Ordinal);

	/// <summary>Gets or sets the absolute folder of the saved plans, which hold secrets.</summary>
	/// <value>
	/// Empty by default, so that nothing runs. It is created for the account of the worker only. On Unix a folder that others can read or write is
	/// refused. Plan and apply need the same folder.
	/// </value>
	public string PlanDirectory { get; set; } = string.Empty;

	/// <summary>Gets or sets a value indicating whether <c>Terraform/Apply</c> is allowed.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowApply { get; set; }

	/// <summary>Gets or sets a value indicating whether a plan may remove resources, replacements included.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowDestroy { get; set; }

	/// <summary>Gets or sets how long a saved plan can be applied; older plan files are removed.</summary>
	/// <value>24 hours by default.</value>
	public TimeSpan PlanRetention { get; set; } = TimeSpan.FromHours(24);

	/// <summary>Gets or sets how long an apply that is asked to stop may take before it is killed.</summary>
	/// <value>Five minutes by default.</value>
	public TimeSpan ApplyStopGracePeriod { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets the names of the variables of the worker that the program gets, such as <c>HOME</c> or credentials of a provider.</summary>
	/// <value>Empty by default, so that the program gets none.</value>
	public IList<string> InheritedEnvironment { get; } = [];

	/// <summary>Gets or sets how long one run of the program may take.</summary>
	/// <value>30 minutes by default. Each of init, plan, show, apply and output is one run.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(30);

	/// <summary>Gets or sets the most bytes read of the JSON form of a plan or of the outputs.</summary>
	/// <value>16 MiB by default. A plan or outputs beyond it are refused.</value>
	public int MaxPlanJsonBytes { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets the most characters kept of the output of an apply, of the resource list and of the outputs.</summary>
	/// <value>65,536 by default.</value>
	public int MaxOutputLength { get; set; } = 65_536;
}
