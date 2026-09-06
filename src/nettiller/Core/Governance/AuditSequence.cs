// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The counter that numbers the audit events of one container: <see cref="AuditEvent.Sequence"/>.
/// </summary>
/// <remarks>
/// <para>
/// There is one counter for the container, shared by the audit filter of every credential domain, because the sinks are shared by every domain: a counter for each filter would give two domains the same numbers on one sink.
/// The container registers it as a singleton; it holds no state but the last number.
/// </para>
/// <para>
/// A number is taken when an event is created, with an atomic increment, so no two events get the same number and a number is greater than every number taken before it. The numbers are not dense: an event that is created and
/// then lost (a sink that failed) leaves a gap, and a consumer must not read a gap as a missing record. The counter starts at zero in each container, so the first event of a container is 1 (two containers in one process count on their own); it does not survive a restart.
/// </para>
/// </remarks>
internal sealed class AuditSequence
{
	private long _last;

	/// <summary>Takes the next number.</summary>
	/// <returns>A positive number greater than every number that this counter has given before.</returns>
	internal long Next() => Interlocked.Increment(ref _last);
}
