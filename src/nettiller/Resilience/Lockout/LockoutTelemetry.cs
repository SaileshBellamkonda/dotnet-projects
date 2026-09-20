// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// What the lockout guard records: counters of the locks, of the refusals and of the pairs that met a full table, and two log messages.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only bounded values leave this class.</b> The counters of the locks and of the refusals have no tag, and the counter of the table has the outcome (replaced, untracked) as its one tag. Neither a device, a user, the fingerprint of the credentials nor a count of one pair is ever a tag,
/// and no message names one: a message says that a pair reached the limit and gives the limits of the guard (the refusal limit, the cooldown, the capacity of the table).
/// </para>
/// <para>
/// <b>Nothing here changes a decision.</b> The guard calls <see cref="Record"/> after it has left its lock. The guard never throws for an attempt (the engine would turn a fault into a refusal that looks like a lockout), so a listener or a logger that throws is swallowed here, except when the
/// process runs out of memory. The counters and the messages are written by two separate steps, so a listener that throws never takes away the message of the same lock, and a logger that throws never takes away the count.
/// </para>
/// <para>
/// <b>The messages are bounded by episodes, not by time.</b> They are written outside the lock, and the message of a full table only when an episode begins; an episode ends whenever a newcomer is counted again (room made by a replacement, by a reset, by a connection that clears a pair), so a sustained flood
/// of pairs that arrive staggered can still write about one warning for each slot that was freed. A floor of one message for each cooldown is a possible later bound. The counters are not bounded this way: every occurrence is one measurement.
/// </para>
/// </remarks>
internal sealed partial class LockoutTelemetry
{
	private readonly Counter<long>? _locks;

	private readonly Counter<long>? _refusals;

	private readonly Counter<long>? _overflows;

	private readonly ILogger? _logger;

	private readonly int _maxRefusals;

	private readonly double _cooldownMs;

	private readonly int _capacity;

	/// <summary>Initializes a new instance of the <see cref="LockoutTelemetry"/> class.</summary>
	/// <param name="meter">The meter to create the counters on, or <see langword="null"/> for a guard that counts nothing.</param>
	/// <param name="logger">The logger of the messages, or <see langword="null"/> for none.</param>
	/// <param name="maxRefusals">The refusals in a row that lock a pair, as the message of a lock says it.</param>
	/// <param name="cooldown">The time a lock lasts, as the message says it.</param>
	/// <param name="capacity">The most pairs the table holds, as the message of a full table says it.</param>
	internal LockoutTelemetry(Meter? meter, ILogger? logger, int maxRefusals, TimeSpan cooldown, int capacity)
	{
		_locks = meter is null ? null : ResilienceInstruments.LockoutLocks.CreateCounter(meter);
		_refusals = meter is null ? null : ResilienceInstruments.LockoutRefusals.CreateCounter(meter);
		_overflows = meter is null ? null : ResilienceInstruments.LockoutOverflows.CreateCounter(meter);
		_logger = logger;
		_maxRefusals = maxRefusals;
		_cooldownMs = cooldown.TotalMilliseconds;
		_capacity = capacity;
	}

	/// <summary>Records what happened in one decision or one outcome of the guard.</summary>
	/// <param name="events">What happened; <see cref="LockoutEvents.None"/> records nothing.</param>
	/// <remarks>The counters and the messages are written by two separate steps, so a fault of one (a listener that throws, a logger that throws) never takes away the other and never reaches the caller; a process that runs out of memory is not caught.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never change a decision of the guard it follows; a process that runs out of memory is not caught.")]
	internal void Record(LockoutEvents events)
	{
		if (events == LockoutEvents.None)
		{
			return;
		}

		try
		{
			if ((events & LockoutEvents.Locked) != 0)
			{
				_locks?.Add(1);
			}

			if ((events & LockoutEvents.Refused) != 0)
			{
				_refusals?.Add(1);
			}

			if ((events & LockoutEvents.Replaced) != 0)
			{
				ResilienceInstruments.Count(_overflows, ResilienceInstruments.ReplacedTag);
			}

			if ((events & LockoutEvents.Untracked) != 0)
			{
				ResilienceInstruments.Count(_overflows, ResilienceInstruments.UntrackedTag);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}

		try
		{
			if (_logger is null)
			{
				return;
			}

			if ((events & LockoutEvents.Locked) != 0)
			{
				PairLocked(_logger, _maxRefusals, _cooldownMs);
			}

			if ((events & LockoutEvents.UntrackedBegan) != 0)
			{
				TableFull(_logger, _capacity);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Logs that a pair of a device and credentials reached the refusal limit and is locked for the cooldown.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="maxRefusals">The refusals in a row that lock a pair.</param>
	/// <param name="cooldownMs">The time a lock lasts, in milliseconds.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.LOCKOUT_LOCKED, EventName = "LockoutLocked", Level = LogLevel.Warning, Message = "A pair of a device and credentials reached the refusal limit and is locked for the cooldown. MaxRefusals={MaxRefusals}, CooldownMs={CooldownMs}.")]
	private static partial void PairLocked(ILogger logger, int maxRefusals, double cooldownMs);

	/// <summary>Logs that the table is full and no entry could be replaced, so a refusal by a device is not counted and its device is allowed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="capacity">The most pairs the table holds.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.LOCKOUT_UNTRACKED, EventName = "LockoutUntracked", Level = LogLevel.Warning, Message = "The lockout table is full and no entry could be replaced, so a refusal by a device is not counted and its device is allowed. Capacity={Capacity}.")]
	private static partial void TableFull(ILogger logger, int capacity);
}
