// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Provides the rule that turns the optional <see cref="TicketDedupInputV1.Scope"/> into the scope a run actually uses.
/// </summary>
/// <remarks>
/// <para>
/// The orchestration resolves the scope once and reports the effective value in <see cref="TicketDedupResultV1.EffectiveScope"/>, so
/// the caller can see which comparisons were made. With several groups the default is <see cref="TicketDedupScope.CrossGroup"/>, which
/// does not report two duplicates that sit in the same group; ask for <see cref="TicketDedupScope.All"/> to find those too.
/// </para>
/// </remarks>
public static class TicketDedupScopes
{
	/// <summary>
	/// Returns the effective scope for an optional scope and a number of assignment groups.
	/// </summary>
	/// <param name="scope">The scope the caller asked for, or <see langword="null"/> to let the number of groups decide.</param>
	/// <param name="groupCount">The number of assignment groups in the run.</param>
	/// <returns>
	/// <paramref name="scope"/> when it has a value; otherwise <see cref="TicketDedupScope.WithinGroup"/> for one group (or fewer) and
	/// <see cref="TicketDedupScope.CrossGroup"/> for two or more.
	/// </returns>
	public static TicketDedupScope Resolve(TicketDedupScope? scope, int groupCount)
		=> scope ?? (groupCount > 1 ? TicketDedupScope.CrossGroup : TicketDedupScope.WithinGroup);
}
