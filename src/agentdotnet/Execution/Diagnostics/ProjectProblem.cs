// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Represents a project without a complete result.
/// </summary>
public sealed record ProjectProblem
{
	/// <summary>Gets the project.</summary>
	/// <value>The project file path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the target framework.</summary>
	/// <value>The target framework moniker, or <see langword="null"/>.</value>
	public string? TargetFramework { get; init; }

	/// <summary>Gets what is wrong.</summary>
	/// <value><see cref="CheckOutcome.Unknown"/> or <see cref="CheckOutcome.NotRun"/>.</value>
	public required CheckOutcome Status { get; init; }

	/// <summary>Gets why.</summary>
	/// <value>The redacted explanation, cut to the limit, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets how many projects have this status for this reason.</summary>
	/// <value>At least 1; <see cref="Project"/> is the first of them.</value>
	public int Count { get; init; } = 1;

	/// <summary>Gets the projects that follow <see cref="Project"/> with the same status and reason.</summary>
	/// <value>The first of them, at most 4, so <see cref="Count"/> says how many there are.</value>
	public IReadOnlyList<string> OtherProjects { get; init; } = [];
}
