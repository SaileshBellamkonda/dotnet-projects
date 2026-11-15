// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// What the tests of the token bucket share: the attempts they ask the guard about, the guard over a fake clock, and a capture of the counter of refusals.
/// </summary>
internal static class TokenBucketFixtures
{
	/// <summary>Creates the attempt of a call to a device.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="domain">The credential domain, or <see langword="null"/> for the default one.</param>
	/// <param name="host">The host of the device.</param>
	/// <param name="number">The number of the attempt.</param>
	/// <returns>The attempt.</returns>
	internal static ConnectionAttempt Attempt(string identity = "edge-1", string? domain = null, string host = "10.0.0.1", int number = 1) => new()
	{
		Operation = new PolicyContext
		{
			Kind = DeviceOperationKind.SendCommand,
			Host = host,
			Port = 22,
			DeviceType = "cisco_ios",
			Identity = identity,
			CredentialDomain = domain,
		},
		Number = number,
		MaxAttempts = 8,
		Purpose = ConnectionPurpose.Session,
		CredentialFingerprint = "fingerprint-1",
	};

	/// <summary>Creates the guard over a fake clock.</summary>
	/// <param name="clock">The clock the guard reads.</param>
	/// <param name="burst">The size of a bucket.</param>
	/// <param name="refillSeconds">The time in which one attempt comes back, in seconds.</param>
	/// <param name="maxKeys">The most buckets that are kept.</param>
	/// <param name="siteOf">How the site of an attempt is found, or <see langword="null"/>.</param>
	/// <param name="rejected">The counter of refusals, or <see langword="null"/>.</param>
	/// <returns>The guard.</returns>
	internal static TokenBucketGuard Guard(ManualTimeProvider clock, int burst = 3, int refillSeconds = 10, int maxKeys = 100, Func<PolicyContext, string?>? siteOf = null, Counter<long>? rejected = null) =>
		new(new TokenBucketOptions { Burst = burst, RefillInterval = TimeSpan.FromSeconds(refillSeconds), MaxKeys = maxKeys, SiteOf = siteOf }, clock, rejected);

	/// <summary>Asks the guard whether an attempt may be made.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <returns>The decision.</returns>
	internal static async Task<ConnectionGuardDecision> AskAsync(TokenBucketGuard guard, ConnectionAttempt attempt) =>
		await guard.EvaluateAsync(attempt, TestContext.Current.CancellationToken);

	/// <summary>Tells the guard that an attempt it allowed ended.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="result">How the attempt ended.</param>
	/// <returns>A task that completes when the guard has been told.</returns>
	internal static async Task TellAsync(TokenBucketGuard guard, ConnectionAttempt attempt, ConnectionAttemptResult result) =>
		await guard.ObserveAsync(attempt, new ConnectionAttemptOutcome { Result = result });

	/// <summary>Asks the guard about one device again and again, and counts what it allowed before its first refusal.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt, asked for again each time.</param>
	/// <param name="limit">The most questions to ask.</param>
	/// <returns>The number of attempts that were allowed in a row.</returns>
	internal static async Task<int> AllowedInARowAsync(TokenBucketGuard guard, ConnectionAttempt attempt, int limit = 1000)
	{
		int allowed = 0;
		while (allowed < limit && (await AskAsync(guard, attempt)).Allowed)
		{
			allowed++;
		}

		return allowed;
	}
}

/// <summary>
/// A clock that ticks at a frequency of its own and is moved by a test in either direction: the fake clock of the tests that need a clock that goes back, or a clock that ticks less often than the refill interval.
/// </summary>
/// <param name="frequency">The number of ticks in a second.</param>
/// <param name="start">The first timestamp.</param>
internal sealed class SettableClock(long frequency, long start = 0) : TimeProvider
{
	private long _ticks = start;

	/// <inheritdoc/>
	public override long TimestampFrequency => frequency;

	/// <inheritdoc/>
	public override long GetTimestamp() => Interlocked.Read(ref _ticks);

	/// <summary>Sets the timestamp, which may be earlier than the one before.</summary>
	/// <param name="ticks">The new timestamp.</param>
	public void Set(long ticks) => _ = Interlocked.Exchange(ref _ticks, ticks);

	/// <summary>Moves the timestamp forward.</summary>
	/// <param name="ticks">The number of ticks.</param>
	public void Advance(long ticks) => _ = Interlocked.Add(ref _ticks, ticks);
}

/// <summary>
/// A counter of refusals on a meter of its own, with a listener that records every measurement: the value, and the number of tags it carried.
/// </summary>
internal sealed class RejectionCapture : IDisposable
{
	private readonly Meter _meter = new("test.token-bucket");

	private readonly MeterListener _listener = new();

	private readonly ConcurrentQueue<(long Value, int TagCount)> _measurements = new();

	/// <summary>Initializes a new instance of the <see cref="RejectionCapture"/> class.</summary>
	internal RejectionCapture()
	{
		Counter = ResilienceInstruments.RateLimitRejected.CreateCounter(_meter);
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter, _meter))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((_, value, tags, _) => _measurements.Enqueue((value, tags.Length)));
		_listener.Start();
	}

	/// <summary>Gets the counter to give to the guard.</summary>
	/// <value>The counter.</value>
	internal Counter<long> Counter { get; }

	/// <summary>Gets the sum of the values that were recorded.</summary>
	/// <value>The sum.</value>
	internal long Total => _measurements.Sum(static measurement => measurement.Value);

	/// <summary>Gets the number of measurements that were recorded.</summary>
	/// <value>The number of measurements.</value>
	internal int Count => _measurements.Count;

	/// <summary>Gets the largest number of tags that one measurement carried.</summary>
	/// <value>The number of tags, zero when nothing was recorded.</value>
	internal int MostTags => _measurements.Select(static measurement => measurement.TagCount).DefaultIfEmpty(0).Max();

	/// <inheritdoc/>
	public void Dispose()
	{
		_listener.Dispose();
		_meter.Dispose();
	}
}
