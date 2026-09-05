// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// What the matcher found.
/// </summary>
/// <param name="Duplicates">
/// The duplicates, by the group of the primary, the identifier of the primary, and the group of the duplicate, in the order they were found. Only a primary with at least one duplicate appears.
/// </param>
/// <param name="Primaries">The primaries the scope reports, by identifier: within a group only those that have at least one duplicate; across groups or all, every primary, with or without duplicates.</param>
/// <param name="PrimaryCounts">For each group (by its position), the number of its tickets that <paramref name="Primaries"/> reports. It counts tickets, so two that share an identifier count twice.</param>
/// <param name="DuplicateCounts">For each group (by its position), the number of its tickets that were found to duplicate a primary.</param>
/// <param name="Comparisons">The number of times the rule was evaluated.</param>
/// <param name="Truncated"><see langword="true"/> when the matcher stopped at the comparison budget, so the result is partial.</param>
internal sealed record TicketMatchResult(
	Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> Duplicates,
	Dictionary<string, TicketRecordV1> Primaries,
	IReadOnlyList<int> PrimaryCounts,
	IReadOnlyList<int> DuplicateCounts,
	long Comparisons,
	bool Truncated);
