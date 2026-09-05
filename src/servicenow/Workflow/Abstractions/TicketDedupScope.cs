// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Specifies which tickets a ticket is compared with when duplicates are looked for.
/// </summary>
/// <remarks>
/// <para>
/// Groups are ordered; a group with a lower order is more primary. Use <see cref="TicketDedupScopes.Resolve"/> to turn the optional
/// scope of an input into the effective one: one group means <see cref="WithinGroup"/>, two or more mean <see cref="CrossGroup"/>.
/// </para>
/// </remarks>
public enum TicketDedupScope
{
	/// <summary>A ticket is compared only with the primaries of its own group. With several groups, each group is deduplicated on its own and nothing crosses a group boundary.</summary>
	WithinGroup = 0,

	/// <summary>A ticket is compared only with the unclaimed tickets of lower-order groups. Two tickets of the same group are never compared.</summary>
	CrossGroup = 1,

	/// <summary>A ticket is compared with the primaries of lower-order groups first and then with those of its own group.</summary>
	All = 2,
}
