// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of an audit sink, stated by its harness. Every flag defaults to the behaviour of a store that keeps every event it is given, in the order it was written, and the harness clears the flags that do not hold.
/// </summary>
public sealed class AuditSinkContractCapabilities
{
	/// <summary>Gets whether the store keeps the events that were written one after the other in the order they were written.</summary>
	/// <value>
	/// <see langword="true"/> by default. A store that is written from several workers and read back unordered clears the flag; the scenarios then match what was stored by <see cref="AuditEvent.Sequence"/> and no longer check the
	/// order, except that they still require every event exactly once.
	/// </value>
	public bool KeepsOrder { get; init; } = true;

	/// <summary>Gets whether the store may keep fewer events than it was given.</summary>
	/// <value>
	/// <see langword="false"/> by default. A sink that queues the event and may drop it (the documentation of the seam allows it for a sink that cannot keep up) sets the flag: a scenario then accepts a store that holds some
	/// of what was written, and never an event that was not written, nor one twice. The scenarios write a few events, far below any sensible limit, so a sink that drops them without being bounded fails.
	/// </value>
	public bool IsBounded { get; init; }
}
