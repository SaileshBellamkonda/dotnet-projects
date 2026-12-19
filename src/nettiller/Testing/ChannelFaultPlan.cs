// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The faults of an in-memory channel, applied to what the server side writes to its stream, which is what a protocol client receives.
/// </summary>
/// <remarks>
/// <para>
/// A fault names a message by its number, starting at 1. <see cref="Empty"/> takes one write for one message; <see cref="Delimited"/> ends a
/// message at the delimiter, however the bytes were written. The plan knows no protocol.
/// </para>
/// <para>A plan is immutable: every method returns a new one. Each channel counts its own messages.</para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed class ChannelFaultPlan
{
	internal enum FaultKind
	{
		Drop,

		Delay,

		CloseMid,

		Truncate,

		Corrupt,
	}

	internal readonly record struct Rule(FaultKind Kind, int Message, int Bytes, TimeSpan Time);

	// The longest delay: a year of the manual clock, which a test never reaches.
	private static readonly TimeSpan _maximumDelay = TimeSpan.FromDays(365);

	private readonly Rule[] _rules;

	private ChannelFaultPlan(Rule[] rules, byte[] delimiter)
	{
		_rules = rules;
		Delimiter = delimiter;
	}

	/// <summary>Gets the plan without faults, in which one write is one message.</summary>
	/// <value>The plan.</value>
	public static ChannelFaultPlan Empty { get; } = new([], []);

	internal byte[] Delimiter { get; }

	/// <summary>Makes a plan without faults in which a message ends with a delimiter.</summary>
	/// <param name="delimiter">The bytes that end a message and belong to it.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="delimiter"/> is empty.</exception>
	public static ChannelFaultPlan Delimited(ReadOnlySpan<byte> delimiter) =>
		delimiter.IsEmpty ? throw new ArgumentException("A delimiter must not be empty.", nameof(delimiter)) : new([], delimiter.ToArray());

	/// <summary>Does not deliver a message.</summary>
	/// <param name="message">The number of the message.</param>
	/// <returns>The plan with the fault.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="message"/> is not positive.</exception>
	public ChannelFaultPlan DropMessage(int message) => With(FaultKind.Drop, message, 0, TimeSpan.Zero);

	/// <summary>Delivers a message, and every message after it, later.</summary>
	/// <param name="message">The number of the message.</param>
	/// <param name="delay">How much later, measured with the clock of the channel.</param>
	/// <returns>The plan with the fault.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="message"/> is not positive, or <paramref name="delay"/> is negative or longer than a year.</exception>
	public ChannelFaultPlan DelayMessage(int message, TimeSpan delay)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(delay, _maximumDelay);

		return With(FaultKind.Delay, message, 0, delay);
	}

	/// <summary>Loses the connection when the reader has received the first bytes of a message.</summary>
	/// <param name="message">The number of the message.</param>
	/// <param name="bytes">How many bytes of the message arrive; a shorter message arrives whole.</param>
	/// <returns>The plan with the fault.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="message"/> is not positive or <paramref name="bytes"/> is negative.</exception>
	public ChannelFaultPlan CloseMidMessage(int message, int bytes) => With(FaultKind.CloseMid, message, bytes, TimeSpan.Zero);

	/// <summary>Delivers only the first bytes of a message and keeps the channel open.</summary>
	/// <param name="message">The number of the message.</param>
	/// <param name="bytes">How many bytes of the message arrive.</param>
	/// <returns>The plan with the fault.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="message"/> is not positive or <paramref name="bytes"/> is negative.</exception>
	public ChannelFaultPlan Truncate(int message, int bytes) => With(FaultKind.Truncate, message, bytes, TimeSpan.Zero);

	/// <summary>Damages the framing of a message: inverts the last byte of its delimiter, or the first byte of a message of a plan without one.</summary>
	/// <param name="message">The number of the message.</param>
	/// <returns>The plan with the fault.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="message"/> is not positive.</exception>
	public ChannelFaultPlan CorruptFraming(int message) => With(FaultKind.Corrupt, message, 0, TimeSpan.Zero);

	internal Rule? Find(FaultKind kind, int message)
	{
		foreach (Rule rule in _rules)
		{
			if (rule.Kind == kind && rule.Message == message)
			{
				return rule;
			}
		}

		return null;
	}

	private ChannelFaultPlan With(FaultKind kind, int message, int bytes, TimeSpan time)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(message);
		ArgumentOutOfRangeException.ThrowIfNegative(bytes);

		return new([.. _rules, new Rule(kind, message, bytes, time)], Delimiter);
	}
}
