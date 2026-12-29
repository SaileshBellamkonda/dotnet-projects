// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Which alerts to list. Every filter that is set has to match.
/// </summary>
public sealed record AlertQuery
{
	/// <summary>The most alerts a page holds.</summary>
	public const int MaxPageSize = 500;

	/// <summary>Gets the states to list.</summary>
	/// <value>The states, or <see langword="null"/> or empty for every state.</value>
	public IReadOnlyList<AlertStatus>? Statuses { get; init; }

	/// <summary>Gets the severities to list.</summary>
	/// <value>The severities, or <see langword="null"/> or empty for every severity.</value>
	public IReadOnlyList<AlertSeverity>? Severities { get; init; }

	/// <summary>Gets the assignment group whose alerts to list.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/>, or <see langword="null"/> for every group.</value>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>Gets the person whose alerts to list.</summary>
	/// <value>The <see cref="User.Id"/> of the assignee, or <see langword="null"/> for every alert.</value>
	public Guid? AssigneeUserId { get; init; }

	/// <summary>Gets the earliest time an alert may have opened.</summary>
	/// <value>The time in UTC, included, or <see langword="null"/>.</value>
	public DateTime? OpenedFrom { get; init; }

	/// <summary>Gets the time an alert has to have opened before.</summary>
	/// <value>The time in UTC, excluded, or <see langword="null"/>.</value>
	public DateTime? OpenedBefore { get; init; }

	/// <summary>Gets the most alerts the page holds.</summary>
	/// <value>From 1 to <see cref="MaxPageSize"/>; 100 by default.</value>
	public int PageSize { get; init; } = 100;

	/// <summary>Gets where the page starts.</summary>
	/// <value>The <see cref="AlertPage.ContinuationToken"/> of the page before, or <see langword="null"/> for the first page.</value>
	public string? ContinuationToken { get; init; }
}
