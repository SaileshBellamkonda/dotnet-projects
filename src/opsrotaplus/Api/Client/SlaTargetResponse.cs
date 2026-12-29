// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The time within which alerts of a group and severity are to be resolved.
/// </summary>
public sealed record SlaTargetResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</summary>
	/// <value>The severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</value>
	public required string Severity { get; init; }

	/// <summary>Gets the minutes to resolve.</summary>
	/// <value>The minutes to resolve.</value>
	public required int ResolveMinutes { get; init; }

	/// <summary>Gets the percentage of the time after which a reminder goes out.</summary>
	/// <value>The percentage of the time after which a reminder goes out.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public required bool IsActive { get; init; }

	/// <summary>Gets when it was created, in UTC.</summary>
	/// <value>When it was created, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when it was last changed, in UTC.</summary>
	/// <value>When it was last changed, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
