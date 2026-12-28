// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script;

/// <summary>The options of the Script step, named by the service key of <c>AddScriptSteps</c>.</summary>
public sealed class ScriptStepOptions
{
	/// <summary>Gets the programs that the step may run.</summary>
	/// <value>The commands by name. Names are compared case-sensitively. Empty by default, so every command is refused.</value>
	public IDictionary<string, ScriptCommandOptions> Commands { get; } = new Dictionary<string, ScriptCommandOptions>(StringComparer.Ordinal);

	/// <summary>Gets or sets how long a program may run when the request gives no time.</summary>
	/// <value>5 minutes by default.</value>
	public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the longest time that a request may ask for.</summary>
	/// <value>1 hour by default.</value>
	public TimeSpan MaxTimeout { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets the largest number of characters kept of the standard output and of the standard error.</summary>
	/// <value>The number for each of the two, 65,536 by default.</value>
	public int MaxOutputLength { get; set; } = 65_536;

	/// <summary>Gets the folders below which a request may name a working folder.</summary>
	/// <value>Absolute paths. With none, every working folder of a request is refused.</value>
	public IList<string> AllowedWorkingRoots { get; } = [];

	/// <summary>Gets the variables of the worker that every program receives.</summary>
	/// <value>Names. Empty by default: a program inherits nothing.</value>
	public IList<string> InheritedEnvironment { get; } = [];
}
