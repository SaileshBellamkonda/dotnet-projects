// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// A named, inclusive block of log event ids that one area of a library owns.
/// </summary>
/// <remarks>
/// <para>
/// A library that reserves blocks of event ids (for example <c>1000-1099</c> for connections, <c>1100-1199</c> for pools) can
/// list them as <see cref="LogEventRange"/> values and let <see cref="LogEventRangeValidator"/> keep the list well-formed and
/// every <c>[LoggerMessage]</c> / <c>[LocalizedLoggerMessage]</c> id inside one block. The record is not sealed so a library can
/// carry its own facts about a block (an owner, the file that holds it) by deriving from it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// internal sealed record WorkflowLogRange(string Area, int First, int Last, string Holder) : LogEventRange(Area, First, Last);
/// </code>
/// </example>
public record LogEventRange
{
	/// <summary>
	/// Initializes a new instance of the <see cref="LogEventRange"/> record.
	/// </summary>
	/// <param name="area">The name of the area that owns the block.</param>
	/// <param name="first">The first event id of the block.</param>
	/// <param name="last">The last event id of the block, inclusive.</param>
	/// <exception cref="ArgumentException"><paramref name="area"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is not positive, or <paramref name="last"/> is below <paramref name="first"/>.</exception>
	public LogEventRange(string area, int first, int last)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(area);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(first);
		ArgumentOutOfRangeException.ThrowIfLessThan(last, first);

		Area = area;
		First = first;
		Last = last;
	}

	/// <summary>
	/// Gets the name of the area that owns the block.
	/// </summary>
	public string Area { get; }

	/// <summary>
	/// Gets the first event id of the block.
	/// </summary>
	public int First { get; }

	/// <summary>
	/// Gets the last event id of the block, inclusive.
	/// </summary>
	public int Last { get; }

	/// <summary>
	/// Determines whether an event id lies inside the block.
	/// </summary>
	/// <param name="eventId">The event id to test.</param>
	/// <returns><see langword="true"/> when <paramref name="eventId"/> is between <see cref="First"/> and <see cref="Last"/>, inclusive.</returns>
	public bool Contains(int eventId) => eventId >= First && eventId <= Last;

	/// <summary>
	/// Determines whether this block shares any event id with another block.
	/// </summary>
	/// <param name="other">The block to compare with.</param>
	/// <returns><see langword="true"/> when the two blocks overlap.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
	public bool Overlaps(LogEventRange other)
	{
		ArgumentNullException.ThrowIfNull(other);

		return First <= other.Last && other.First <= Last;
	}
}
