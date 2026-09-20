// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// What the token bucket records for a refusal: the count in the counter of refusals, and, when the refusal is the first for a table that has no room, the one log message of the bucket.
/// </summary>
/// <remarks>
/// <para>
/// Every refusal is one measurement of the counter (<see cref="ResilienceInstruments.RateLimitRejected"/>), whatever the reason; the message tells why the refusals of a kind begin, so a host that reads logs and not metrics sees a table that is too small. The guard asks for the message once for each episode of
/// saturation, not for each refusal; an episode ends when a device without a bucket is admitted again, so a flood of devices that arrive one after the other while buckets are freed one after the other can still write about one message for each bucket that was freed (a floor of one message for each interval is a possible later bound).
/// The message is written outside the lock of the guard. Nothing but the capacity of the table is written: no host, device, credential domain, site or reason text.
/// </para>
/// <para>
/// <b>Nothing here changes a decision.</b> The count and the message are written by two separate steps, and a fault of either (a listener of the meter that throws, a logger that throws) is swallowed, except when the process runs out of memory: the refusal stays the refusal that was decided (it never turns into a failure of the guard),
/// and a fault of the listener never takes away the message of the same refusal, nor the other way round.
/// </para>
/// </remarks>
/// <param name="rejected">The counter of refusals, or <see langword="null"/> for a guard that counts nothing.</param>
/// <param name="logger">The logger of the message, or <see langword="null"/> for none.</param>
/// <param name="capacity">The most buckets the table holds, which is all the message says about the table.</param>
internal sealed partial class TokenBucketTelemetry(Counter<long>? rejected, ILogger? logger, int capacity)
{
	/// <summary>Records one refusal.</summary>
	/// <param name="saturationBegan"><see langword="true"/> when the refusal is the first for a full table since a device without a bucket was last admitted: the message of a saturated table is then written.</param>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never change the decision it follows; a process that runs out of memory is not caught.")]
	internal void Rejected(bool saturationBegan)
	{
		try
		{
			rejected?.Add(1);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}

		try
		{
			if (saturationBegan && logger is not null)
			{
				TableSaturated(logger, capacity);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Logs that every bucket of the table is in use, so a device that has no bucket is refused until one is free.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="capacity">The most buckets the table holds.</param>
	[LoggerMessage(EventId = ResilienceLogBlock.TOKEN_BUCKET_SATURATED, EventName = "TokenBucketSaturated", Level = LogLevel.Warning, Message = "The token bucket table is full of buckets in use, so attempts for devices without a bucket are refused until one is free. Capacity={Capacity}.")]
	private static partial void TableSaturated(ILogger logger, int capacity);
}
