// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script;

/// <summary>One program that the Script step may run.</summary>
public sealed class ScriptCommandOptions
{
	/// <summary>Gets or sets the program.</summary>
	/// <value>
	/// An absolute path. A batch file (<c>.bat</c>, <c>.cmd</c>) is refused, and so is a program that lies below a working
	/// root, directly or through a link.
	/// </value>
	public string FileName { get; set; } = string.Empty;

	/// <summary>Gets the arguments that every run passes first.</summary>
	/// <value>
	/// The arguments. Empty by default. An argument that is a fully qualified path below a working root, directly or through
	/// a link, is refused.
	/// </value>
	public IList<string> FixedArguments { get; } = [];

	/// <summary>Gets or sets a value indicating whether a request may add arguments.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowArguments { get; set; }

	/// <summary>Gets or sets the pattern that each argument of a request has to match as a whole.</summary>
	/// <value>A regular expression, or <see langword="null"/> for any argument.</value>
	public string? ArgumentPattern { get; set; }

	/// <summary>Gets or sets a value indicating whether a request may write to the standard input of the program.</summary>
	/// <value>
	/// <see langword="false"/> by default. A shell or an interpreter runs what it reads there when it gets no script file.
	/// </value>
	public bool AllowStandardInput { get; set; }

	/// <summary>Gets the variables that a request may set.</summary>
	/// <value>Names. Empty by default. <c>LD_*</c>, <c>DYLD_*</c> and <c>BASH_ENV</c> are refused when the host starts.</value>
	public IList<string> AllowedEnvironment { get; } = [];
}
