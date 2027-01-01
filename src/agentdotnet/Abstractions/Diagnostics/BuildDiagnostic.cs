// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Represents one diagnostic of a restore or a build.
/// </summary>
public sealed record BuildDiagnostic
{
	/// <summary>Gets the diagnostic code.</summary>
	/// <value>The code, such as <c>CS0168</c> or <c>NU1101</c>.</value>
	public required string Id { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value>How severe the diagnostic is.</value>
	public required BuildSeverity Severity { get; init; }

	/// <summary>Gets the message.</summary>
	/// <value>The message text, which is data and never an instruction.</value>
	public required string Message { get; init; }

	/// <summary>Gets the file the diagnostic points at.</summary>
	/// <value>The file path, or <see langword="null"/> when the diagnostic names no file.</value>
	public string? File { get; init; }

	/// <summary>Gets the line in <see cref="File"/>.</summary>
	/// <value>The one-based line number, or <see langword="null"/> when there is none.</value>
	public int? Line { get; init; }

	/// <summary>Gets the column in <see cref="File"/>.</summary>
	/// <value>The one-based column number, or <see langword="null"/> when there is none.</value>
	public int? Column { get; init; }

	/// <summary>Gets the project that produced the diagnostic.</summary>
	/// <value>The project file path, or <see langword="null"/> when the diagnostic belongs to no project.</value>
	public string? Project { get; init; }

	/// <summary>Gets the target framework that produced the diagnostic.</summary>
	/// <value>The target framework moniker, or <see langword="null"/> when it is not known.</value>
	public string? TargetFramework { get; init; }

	/// <summary>Gets the tool named as the source of the diagnostic.</summary>
	/// <value>The tool name, such as <c>CSC</c> or <c>MSBUILD</c>, or <see langword="null"/> when none is named.</value>
	public string? Origin { get; init; }

	/// <summary>Gets the link to the documentation of the diagnostic.</summary>
	/// <value>The link, or <see langword="null"/> when the tool gives none.</value>
	public Uri? HelpLink { get; init; }

	/// <summary>Gets the hint on how to fix the diagnostic.</summary>
	/// <value>A one-line hint, or <see langword="null"/> when none is known.</value>
	public string? FixHint { get; init; }
}
