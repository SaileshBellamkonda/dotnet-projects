// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The event-id blocks that a package outside <c>NetTiller.Core</c> reserves for its log messages, and the check that keeps one package from using an id that this assembly or another package already owns.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a package does.</b> A package names its block as constants: an area, the first and the last id (a <see cref="LogEventRange"/>), and an owner, which is the constant that every verb of the package passes as its owner. Its own test asks
/// <see cref="Check(string, LogEventRange)"/> whether the block is free, which must return nothing, and checks the ids of its log methods against the same block with <see cref="LogEventRangeValidator.ValidateEventIds"/>, so an id that leaves the block fails the
/// test of the package and not a dashboard. The block comes from the range that was set aside for the package: a new first-party package takes a block from 14000 to 18999, the test packages use 19000 to 19999, and a package of a third party takes a block from 20000.
/// A package that carries one of the rows that this assembly sets aside for plugin families reserves that row in place and takes nothing from 14000.
/// </para>
/// <para>
/// <b>What the check refuses.</b> A block that shares an id with a block of this assembly (<see cref="Core"/>), and a block that shares an id with a block that another package reserved earlier in the same process. The two refusals have fixed text that names no
/// owner, area or id of the caller. A block is reserved by the first check that accepts it; a refused block is not recorded. Asking again for exactly the block that the same owner holds is accepted and changes nothing, so a test may check its block every time it runs.
/// </para>
/// <para>
/// <b>What it does not do.</b> The registry holds the blocks that were checked in this process, so it sees the packages that the process loaded and no others; the owners of the packages agree the blocks out of band, which is what keeps two packages that are never loaded together
/// apart. The ids of a block are not read from the package: the package test does that with <see cref="LogEventRangeValidator"/>. The rows of the internal registry that are set aside for plugin families are not blocks of this assembly, so a package may reserve one.
/// </para>
/// <para>
/// The methods are safe to call from several threads: one check at a time reads and writes the reservations, so of several overlapping blocks that are checked at the same moment exactly one is accepted.
/// </para>
/// </remarks>
public static class LogEventBlocks
{
	/// <summary>The text of the refusal of a block that shares an id with a block of this assembly.</summary>
	internal const string OVERLAPS_CORE_MESSAGE = "The log-event block overlaps a block that NetTiller.Core keeps for itself. Choose a block outside the blocks of NetTiller.Core, in the range that was set aside for the package.";

	/// <summary>The text of the refusal of a block that shares an id with a block that a package reserved earlier in the process.</summary>
	internal const string OVERLAPS_RESERVED_MESSAGE = "The log-event block overlaps a block that a package reserved earlier in this process. Each package keeps its event ids in a block of its own; choose the block that was set aside for the package.";

	private static readonly Lock _gate = new();

	private static readonly List<(string Owner, LogEventRange Block)> _reserved = [];

	/// <summary>Gets the blocks of event ids that this assembly keeps for itself.</summary>
	/// <value>The blocks, in order of their first id, as plain <see cref="LogEventRange"/> values: the rows of the internal registry that a plugin package may use are not part of the list, and neither are the owner and the holder of a row.</value>
	/// <remarks>A block that a package reserves must not share an id with any of these.</remarks>
	public static IReadOnlyList<LogEventRange> Core { get; } = Array.AsReadOnly([.. NetTillerLogEvents.Ranges
		.Where(static range => range.Owner == LogEventOwner.Core)
		.Select(static range => new LogEventRange(range.Area, range.First, range.Last))]);

	/// <summary>Checks the block that a package asks for, and reserves it when nothing refuses it.</summary>
	/// <param name="owner">The owner of the package: the constant that its verbs pass as their owner, which is the full name of its assembly.</param>
	/// <param name="block">The block that the package asks for: an area, the first id and the last id.</param>
	/// <returns>The reasons why the block is refused, in fixed text, the one for a block of this assembly first; empty when the block is free and now reserved for <paramref name="owner"/>, or when it is exactly the block that <paramref name="owner"/> reserved before.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="block"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is empty or white space.</exception>
	/// <remarks>
	/// <para>
	/// A refusal is a returned reason, not an exception: the check is meant to be asserted on in the test of a package. A refused block is not reserved. At most one reason of each kind is returned, however many blocks the block overlaps.
	/// </para>
	/// <para>
	/// The block is compared by its first and its last id, so a type that derives from <see cref="LogEventRange"/> is treated like the range it carries.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<string> Check(string owner, LogEventRange block)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(block);

		List<string> violations = [];
		if (Core.Any(core => core.Overlaps(block)))
		{
			violations.Add(OVERLAPS_CORE_MESSAGE);
		}

		lock (_gate)
		{
			bool held = false;
			bool overlapsReserved = false;
			foreach ((string reservedBy, LogEventRange reserved) in _reserved)
			{
				if (reserved.First == block.First && reserved.Last == block.Last && string.Equals(reservedBy, owner, StringComparison.Ordinal))
				{
					held = true;
				}
				else if (reserved.Overlaps(block))
				{
					overlapsReserved = true;
				}
			}

			if (overlapsReserved)
			{
				violations.Add(OVERLAPS_RESERVED_MESSAGE);
			}

			if (violations.Count == 0 && !held)
			{
				_reserved.Add((owner, new LogEventRange(block.Area, block.First, block.Last)));
			}
		}

		return violations;
	}

	/// <summary>Gets the blocks that were reserved in this process, with the owner of each, in the order in which they were reserved.</summary>
	/// <returns>A snapshot: later reservations are not in it.</returns>
	internal static IReadOnlyList<(string Owner, LogEventRange Block)> Reserved()
	{
		lock (_gate)
		{
			return [.. _reserved];
		}
	}
}
