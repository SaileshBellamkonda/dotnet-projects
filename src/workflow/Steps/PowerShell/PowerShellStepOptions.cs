// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>What the PowerShell step may run and where. Everything is refused until it is listed here.</summary>
public sealed class PowerShellStepOptions
{
	/// <summary>Gets or sets the absolute path of the <c>pwsh</c> program that the operator installed.</summary>
	/// <value>Empty by default, so that nothing runs.</value>
	public string PwshPath { get; set; } = string.Empty;

	/// <summary>Gets or sets the absolute folder that holds the script files.</summary>
	/// <value>Empty by default, so that nothing runs. A script outside it, also through a link, is refused.</value>
	public string ScriptRoot { get; set; } = string.Empty;

	/// <summary>Gets the scripts that a request may name, by name.</summary>
	/// <value>Names compare by the character.</value>
	public IDictionary<string, PowerShellScriptOptions> Scripts { get; } = new Dictionary<string, PowerShellScriptOptions>(StringComparer.Ordinal);

	/// <summary>Gets the hosts that a connection of a target may name.</summary>
	/// <value>Compared without case. Empty by default, so that every remote target is refused.</value>
	public IList<string> AllowedHosts { get; } = [];

	/// <summary>Gets or sets how long a run may take when the request names no time.</summary>
	/// <value>Five minutes by default.</value>
	public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the longest time a request may name.</summary>
	/// <value>One hour by default.</value>
	public TimeSpan MaxTimeout { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets the most characters kept of the output, and of the errors.</summary>
	/// <value>65,536 by default.</value>
	public int MaxOutputLength { get; set; } = 65_536;
}
