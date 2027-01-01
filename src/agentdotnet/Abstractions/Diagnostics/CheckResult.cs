// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Represents the result of a check.
/// </summary>
public sealed record CheckResult
{
	/// <summary>Gets what the run as a whole established apart from the diagnostics.</summary>
	/// <value><see cref="CheckOutcome.Clean"/> only when every project to check is known and was checked.</value>
	public required CheckOutcome Status { get; init; }

	/// <summary>Gets why <see cref="Status"/> is not clean.</summary>
	/// <value>The explanation, which may quote build output, or <see langword="null"/> when there is none.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the results per project.</summary>
	/// <value>The project results; empty by default.</value>
	public IReadOnlyList<ProjectDiagnostics> Projects { get; init; } = [];

	/// <summary>Gets the diagnostics that are not listed under one of <see cref="Projects"/>.</summary>
	/// <value>The diagnostics; empty by default.</value>
	public IReadOnlyList<BuildDiagnostic> Diagnostics { get; init; } = [];

	/// <summary>Gets the outcome of the check.</summary>
	/// <value><see cref="Status"/> combined with <see cref="Diagnostics"/> and the outcome of every project.</value>
	public CheckOutcome Outcome
	{
		get
		{
			CheckOutcome combined = CheckOutcomeRules.Combine(Status, Diagnostics);
			foreach (ProjectDiagnostics project in Projects)
			{
				combined = CheckOutcomeRules.Combine(combined, project.Outcome);
			}

			return combined;
		}
	}
}
