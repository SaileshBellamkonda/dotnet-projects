// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>One configuration directory that the Terraform steps may work in.</summary>
public sealed class TerraformWorkspaceOptions
{
	/// <summary>Gets or sets the configuration directory, below <see cref="TerraformStepOptions.WorkspaceRoot"/>.</summary>
	/// <value>A path relative to the root, or an absolute path inside it.</value>
	public string Directory { get; set; } = string.Empty;

	/// <summary>Gets the variables that the step fills itself, as name to <c>secret:{scheme}:{reference}</c>.</summary>
	/// <value>A request cannot pass them, and their values are taken out of results.</value>
	public IDictionary<string, string> SecretVariables { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
