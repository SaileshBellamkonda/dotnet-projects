// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents one place where a diagnostic occurs.
/// </summary>
public sealed record DiagnosticLocation
{
	/// <summary>Gets the file.</summary>
	/// <value>The path, or <see langword="null"/> when the diagnostic names none.</value>
	public string? File { get; init; }

	/// <summary>Gets the line.</summary>
	/// <value>The one-based line, or <see langword="null"/>.</value>
	public int? Line { get; init; }

	/// <summary>Gets the column.</summary>
	/// <value>The one-based column, or <see langword="null"/>.</value>
	public int? Column { get; init; }

	/// <summary>Gets a project that reported it.</summary>
	/// <value>The first such project by path, or <see langword="null"/>.</value>
	public string? Project { get; init; }

	/// <summary>Gets the target frameworks that reported it.</summary>
	/// <value>The distinct frameworks in order; empty when none is known.</value>
	public IReadOnlyList<string> TargetFrameworks { get; init; } = [];
}
