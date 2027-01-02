// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>One script that the PowerShell step may run.</summary>
public sealed class PowerShellScriptOptions
{
	/// <summary>Gets or sets the script file, a path below <see cref="PowerShellStepOptions.ScriptRoot"/> that ends in <c>.ps1</c>.</summary>
	/// <value>A path relative to the root, or an absolute path inside it.</value>
	public string File { get; set; } = string.Empty;

	/// <summary>Gets the parameter names that a request may pass.</summary>
	/// <value>Compared without case, as PowerShell does. Empty by default, so that a request passes none.</value>
	public IList<string> Parameters { get; } = [];

	/// <summary>Gets the parameters that the step fills itself, as name to <c>secret:{scheme}:{reference}</c>.</summary>
	/// <value>A request cannot pass them, and their values are taken out of the result.</value>
	public IDictionary<string, string> SecretParameters { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the names of the connections that the script may run on.</summary>
	/// <value>Compared by the character. Empty by default, so that every remote target is refused.</value>
	public IList<string> AllowedTargets { get; } = [];

	/// <summary>Gets or sets a value indicating whether the script may run on the worker itself, with no target.</summary>
	/// <value><see langword="false"/> by default, so that a script meant for a remote host cannot be run on the worker.</value>
	public bool AllowLocal { get; set; }
}
