// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents the compact, safe form of a check result.
/// </summary>
public sealed record DiagnosticReport
{
	/// <summary>Gets the outcome of the check.</summary>
	/// <value>The outcome of the whole result, including what is left out of the report.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets why the run as a whole is not clean.</summary>
	/// <value>The redacted explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the warnings and errors, grouped by id and message.</summary>
	/// <value>Errors first, then ordered by id and path.</value>
	public required IReadOnlyList<DiagnosticGroup> Groups { get; init; }

	/// <summary>Gets how many groups are not listed.</summary>
	/// <value>The count.</value>
	public int OmittedGroups { get; init; }

	/// <summary>Gets how many information diagnostics are not listed; they are not findings.</summary>
	/// <value>The count.</value>
	public int OmittedInformation { get; init; }

	/// <summary>Gets the projects without a complete result.</summary>
	/// <value>The projects, ordered by path.</value>
	public required IReadOnlyList<ProjectProblem> Problems { get; init; }

	/// <summary>Gets how many projects without a complete result are not listed.</summary>
	/// <value>The count.</value>
	public int OmittedProblems { get; init; }
}
