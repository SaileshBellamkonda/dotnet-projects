// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>A delivery of any sender in one shape.</summary>
/// <remarks>Every text in it is untrusted input with its length capped and its control characters removed.</remarks>
public sealed record AlertSignalV1
{
	/// <summary>Gets the source.</summary>
	/// <value>The hook the delivery arrived on, followed by the organisation when the sender names one.</value>
	public required string Source { get; init; }

	/// <summary>Gets the group key.</summary>
	/// <value>The sender's key of the group, which stays the same for later deliveries of the group.</value>
	public required string GroupKey { get; init; }

	/// <summary>Gets the status.</summary>
	/// <value>The state of the group.</value>
	public required AlertSignalStatusV1 Status { get; init; }

	/// <summary>Gets the labels.</summary>
	/// <value>The labels that all alerts of the group share.</value>
	public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the annotations.</summary>
	/// <value>The annotations that all alerts of the group share.</value>
	public IReadOnlyDictionary<string, string> Annotations { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the members.</summary>
	/// <value>The alerts of the delivery.</value>
	public IReadOnlyList<AlertSignalMemberV1> Members { get; init; } = [];

	/// <summary>Gets the severity.</summary>
	/// <value>The severity that routing read, or <see langword="null"/> for the default of the alert service.</value>
	public AlertSeverity? Severity { get; init; }

	/// <summary>Gets the ticket reference.</summary>
	/// <value>The ticket reference that routing read, or <see langword="null"/>.</value>
	public string? TicketReference { get; init; }

	/// <summary>Gets the truncated count.</summary>
	/// <value>The number of alerts that are not in <see cref="Members"/>, cut by the sender or by the parser.</value>
	public int TruncatedCount { get; init; }

	/// <summary>Gets whether the parser cut anything.</summary>
	/// <value><see langword="true"/> when the parser cut a text or left out an entry.</value>
	public bool Trimmed { get; init; }
}
