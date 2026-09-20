// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// What the circuit breaker records: a counter of the transitions of its circuits, a counter of the devices that met a full table, and three log messages.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only bounded values leave this class.</b> The one tag is the outcome, a value of a small closed set (<see cref="ResilienceInstruments"/>): opened, half_opened, closed for the transitions, replaced, untracked for the table. The state of a circuit is never a tag, and neither is a device:
/// a device is not a bounded value, so there is no series for it, and no message names one. The messages say that a circuit opened or closed and give the limits of the guard (the failure threshold, the cooldown, the capacity of the table), nothing of the device.
/// </para>
/// <para>
/// <b>Nothing here changes a decision.</b> The guard calls <see cref="Record"/> after it has left its lock, with what happened as flags. A listener or a logger that throws is swallowed (except when the process runs out of memory): a fault that escaped would turn an allowed attempt into a refusal of the
/// client, and an allowed probe that the client never learns about leaves its circuit half open for good. The counters and the messages are written by two separate steps, so a listener that throws never takes away the message of the same transition, and a logger that throws never takes away the count.
/// </para>
/// <para>
/// <b>The messages are bounded by episodes, not by time.</b> They are written outside the lock, and the message of a full table only when an episode begins; an episode ends whenever a newcomer is tracked again (room made by a replacement, by a connection that clears a circuit, or by an entry that ended), so a sustained flood
/// of devices that arrive staggered can still write about one warning for each slot that was freed. A floor of one message for each cooldown is a possible later bound. The counters are not bounded this way: every occurrence is one measurement.
/// </para>
/// </remarks>
internal sealed partial class CircuitBreakerTelemetry
{
	private readonly Counter<long>? _transitions;

	private readonly Counter<long>? _overflows;

	private readonly ILogger? _logger;

	private readonly int _failureThreshold;

	private readonly double _cooldownMs;

	private readonly int _capacity;

	/// <summary>Initializes a new instance of the <see cref="CircuitBreakerTelemetry"/> class.</summary>
	/// <param name="meter">The meter to create the counters on, or <see langword="null"/> for a breaker that counts nothing.</param>
	/// <param name="logger">The logger of the messages, or <see langword="null"/> for none.</param>
	/// <param name="failureThreshold">The failures in a row that open a circuit, as the message of an opened circuit says it.</param>
	/// <param name="cooldown">The time an open circuit waits before it lets a probe through, as the message says it.</param>
	/// <param name="capacity">The most devices the table holds, as the message of a full table says it.</param>
	internal CircuitBreakerTelemetry(Meter? meter, ILogger? logger, int failureThreshold, TimeSpan cooldown, int capacity)
	{
		_transitions = meter is null ? null : ResilienceInstruments.CircuitTransitions.CreateCounter(meter);
		_overflows = meter is null ? null : ResilienceInstruments.CircuitOverflows.CreateCounter(meter);
		_logger = logger;
		_failureThreshold = failureThreshold;
		_cooldownMs = cooldown.TotalMilliseconds;
		_capacity = capacity;
	}

	/// <summary>Records what happened in one decision or one outcome of the guard.</summary>
	/// <param name="events">What happened; <see cref="BreakerEvents.None"/> records nothing.</param>
	/// <remarks>The counters and the messages are written by two separate steps, so a fault of one (a listener that throws, a logger that throws) never takes away the other and never reaches the caller; a process that runs out of memory is not caught.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never change a decision of the guard it follows; a process that runs out of memory is not caught.")]
	internal void Record(BreakerEvents events)
	{
		if (events == BreakerEvents.None)
		{
			return;
		}

		try
		{
			// A circuit that opens again after a failed probe is an opened circuit too: the outcome says what happened, the message says it once.
			if ((events & (BreakerEvents.Opened | BreakerEvents.Reopened)) != 0)
			{
				ResilienceInstruments.Count(_transitions, ResilienceInstruments.OpenedTag);
			}

			if ((events & BreakerEvents.HalfOpened) != 0)
			{
				ResilienceInstruments.Count(_transitions, ResilienceInstruments.HalfOpenedTag);
			}

			if ((events & BreakerEvents.Closed) != 0)
			{
				ResilienceInstruments.Count(_transitions, ResilienceInstruments.ClosedTag);
			}

			if ((events & BreakerEvents.Replaced) != 0)
			{
				ResilienceInstruments.Count(_overflows, ResilienceInstruments.ReplacedTag);
			}

			if ((events & BreakerEvents.Untracked) != 0)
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

			if ((events & BreakerEvents.Opened) != 0)
			{
				CircuitOpened(_logger, _failureThreshold, _cooldownMs);
			}

			if ((events & BreakerEvents.Closed) != 0)
			{
				CircuitClosed(_logger);
			}

			if ((events & BreakerEvents.UntrackedBegan) != 0)
			{
				CircuitUntracked(_logger, _capacity);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Logs that a circuit opened after repeated connect failures; connects to that device are refused for the cooldown.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="failureThreshold">The failures in a row that open a circuit.</param>
	/// <param name="cooldownMs">The time an open circuit waits before it lets a probe through, in milliseconds.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.CIRCUIT_OPENED, EventName = "CircuitOpened", Level = LogLevel.Warning, Message = "A circuit opened after repeated connect failures, so connects to that device are refused for the cooldown. FailureThreshold={FailureThreshold}, CooldownMs={CooldownMs}.")]
	private static partial void CircuitOpened(ILogger logger, int failureThreshold, double cooldownMs);

	/// <summary>Logs that a circuit closed because a device that had failed to connect answered again.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.CIRCUIT_CLOSED, EventName = "CircuitClosed", Level = LogLevel.Information, Message = "A circuit closed: a device that had failed to connect answered again.")]
	private static partial void CircuitClosed(ILogger logger);

	/// <summary>Logs that the table is full and no circuit could be replaced, so a device that failed to connect is not tracked and is allowed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="capacity">The most devices the table holds.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.CIRCUIT_UNTRACKED, EventName = "CircuitUntracked", Level = LogLevel.Warning, Message = "The circuit table is full and no circuit could be replaced, so a device that failed to connect is not tracked and is allowed. Capacity={Capacity}.")]
	private static partial void CircuitUntracked(ILogger logger, int capacity);
}
