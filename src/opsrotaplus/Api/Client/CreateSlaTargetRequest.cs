// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An SLA target to create.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateSlaTargetRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</summary>
	/// <value>The severity, <c>Low</c>, <c>Medium</c>, <c>High</c> or <c>Critical</c>.</value>
	public required string Severity { get; init; }

	/// <summary>Gets the minutes to resolve, at least 1.</summary>
	/// <value>The minutes to resolve, at least 1.</value>
	public required int ResolveMinutes { get; init; }

	/// <summary>Gets the percentage of the time after which a reminder goes out, 1 to 99.</summary>
	/// <value>The percentage of the time after which a reminder goes out, 1 to 99.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public bool IsActive { get; init; } = true;
}
