// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="LockRenewalLoop"/> (the algorithm <see cref="WorkflowDispatcher"/> first introduced and that
/// was later extracted) standalone, independent of any one
/// dispatcher's work-item type — the extraction's whole point is that a second dispatcher (the
/// <c>StepDispatcher</c>) can drive it against an unrelated work-item type without a second copy.
/// </summary>
/// <remarks>
/// Deliberately avoids asserting exact fake-clock-driven timing, for the same unavoidable-race reason documented
/// on <c>WorkItemPumpTests</c> and <c>WorkflowDispatcherTests</c>: the delay-clamping arithmetic is
/// proven as a pure function (no timing involved), and the loop's actually-fires/actually-stops behavior is
/// proven with tiny, configurable intervals against the real <see cref="System.TimeProvider"/> and a short,
/// deterministic real-time wait — never a fake clock advanced from outside.
/// </remarks>
public sealed class LockRenewalLoopTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData(3600, 30)] // far from expiry: raw (3600-30=3570s) clamps down to the 30s ceiling.
	[InlineData(40, 10)] // within the band: raw (40-30=10s) passes through unclamped.
	[InlineData(35, 5)] // exactly at the floor boundary: raw (35-30=5s) equals MinInterval.
	[InlineData(32, 5)] // just inside the margin: raw (32-30=2s) clamps up to the 5s floor.
	[InlineData(0, 5)] // exactly at expiry: raw (0-30=-30s) is negative and must still clamp to the floor, not to zero.
	[InlineData(-100, 5)] // already expired: raw (-100-30=-130s) is deeply negative — same floor, not a negative/zero delay.
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeDelay_ClampsToTheConfiguredBand(double lockedUntilOffsetSeconds, double expectedDelaySeconds)
	{
		DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		FixedTimeProvider timeProvider = new(now);
		LockRenewalLoop loop = new("loop", timeProvider, NullLogger.Instance);

		TimeSpan delay = loop.ComputeDelay(now.UtcDateTime.AddSeconds(lockedUntilOffsetSeconds));

		Assert.Equal(TimeSpan.FromSeconds(expectedDelaySeconds), delay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartIfNeeded_LockedUntilUtcIsMaxValue_ReturnsNull()
	{
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance);

		Task? renewTask = loop.StartIfNeeded(() => DateTime.MaxValue, "item-1", _ => Task.CompletedTask, CancellationToken.None);

		Assert.Null(renewTask);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartIfNeeded_NoRenewHook_ReturnsNull()
	{
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance);

		Task? renewTask = loop.StartIfNeeded(() => DateTime.UtcNow.AddMinutes(5), "item-1", renew: null, CancellationToken.None);

		Assert.Null(renewTask);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartIfNeeded_InvokesRenewRepeatedlyUntilCancelled()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
		};
		int renewCount = 0;
		TaskCompletionSource sawThreeRenewals = new();
		DateTime lockedUntilUtc = DateTime.UtcNow.AddMinutes(5);

		using CancellationTokenSource cancellation = new();
		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			_ =>
			{
				if (Interlocked.Increment(ref renewCount) >= 3)
				{
					sawThreeRenewals.TrySetResult();
				}

				return Task.CompletedTask;
			},
			cancellation.Token);

		Assert.NotNull(renewTask);
		await sawThreeRenewals.Task.WaitAsync(_assertionTimeout, ct);

		await cancellation.CancelAsync();
		await renewTask!.ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartIfNeeded_RenewThrowsNonFatalException_LoopKeepsRetrying()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
		};
		int renewCount = 0;
		bool leaseLost = false;
		TaskCompletionSource sawThreeRenewals = new();
		DateTime lockedUntilUtc = DateTime.UtcNow.AddMinutes(5);

		using CancellationTokenSource cancellation = new();
		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			_ =>
			{
				if (Interlocked.Increment(ref renewCount) >= 3)
				{
					sawThreeRenewals.TrySetResult();
				}

				throw new InvalidOperationException("simulated transient renewal failure");
			},
			cancellation.Token,
			onLeaseLost: () => leaseLost = true);

		Assert.NotNull(renewTask);
		await sawThreeRenewals.Task.WaitAsync(_assertionTimeout, ct);

		await cancellation.CancelAsync();
		await renewTask!.ConfigureAwait(true);

		// The lock's own expiry is still five minutes out, so a merely-transient failure must not be treated as a
		// lost lease — otherwise every renewal hiccup would trip the same "somebody else may already own this"
		// handling reserved for a genuinely stale lock.
		Assert.False(leaseLost);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartIfNeeded_RenewThrowsLeaseLostException_InvokesOnLeaseLostAndStopsWithoutThrowing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
		};
		int leaseLostCount = 0;
		DateTime lockedUntilUtc = DateTime.UtcNow.AddMinutes(5);

		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			_ => throw new LeaseLostException("simulated declared lease loss"),
			CancellationToken.None,
			onLeaseLost: () => Interlocked.Increment(ref leaseLostCount));

		Assert.NotNull(renewTask);
		await renewTask!.WaitAsync(_assertionTimeout, ct);

		Assert.Equal(1, leaseLostCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartIfNeeded_RenewKeepsFailingPastLockExpiry_InvokesOnLeaseLostAndStops()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
		};
		int leaseLostCount = 0;

		// Already at (not past) the lock's own expiry before the loop's first renewal attempt even runs — a
		// renewal failure once the lock has expired is indistinguishable from someone else already holding it, so
		// this must be treated as lost on the very first failure rather than retried like an ordinary one.
		DateTime lockedUntilUtc = DateTime.UtcNow;

		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			_ => throw new InvalidOperationException("simulated renewal failure past expiry"),
			CancellationToken.None,
			onLeaseLost: () => Interlocked.Increment(ref leaseLostCount));

		Assert.NotNull(renewTask);
		await renewTask!.WaitAsync(_assertionTimeout, ct);

		Assert.Equal(1, leaseLostCount);
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}
}
