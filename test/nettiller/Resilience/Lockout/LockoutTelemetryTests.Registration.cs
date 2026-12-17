// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

public sealed partial class LockoutTelemetryTests
{
	/// <summary>
	/// Verifies, through the verb and a container, that the meter of NetTiller publishes exactly the three counters of the lockout guard with the pinned names, units and descriptions, in that order, and that the guard of the container writes under its own category and counts through the instruments that the container published.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_PublishesTheThreeCounters_AndRecordsThroughThem()
	{
		// Arrange
		using InstrumentCapture instruments = new(_meters);
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<ILogger<DeviceLockoutGuard>>(new TypedEventLogger<DeviceLockoutGuard>(_logger));
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 1));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceLockoutGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<DeviceLockoutGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), Refused());
		_ = await guard.EvaluateAsync(Attempt(), Ct);

		// Assert
		Assert.Equal(
			[
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.locks", "{lock}", "The times a pair of a device and credentials reached the refusal limit of the lockout guard and was locked for the cooldown.", "Counter`1"),
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.refusals", "{attempt}", "The attempts to connect to a device that the lockout guard refused because the pair of the device and its credentials was locked.", "Counter`1"),
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.overflows", "{pair}", "The pairs of a device and credentials that were refused by the device and met a full table of the lockout guard: an idle entry was replaced, or the pair was not counted.", "Counter`1"),
			],
			instruments.Named("nettiller.lockout."));
		Assert.Equal((1, 1), (Count(LOCKS), Count(REFUSALS)));
		Assert.Equal([14005], Ids());
		Assert.Equal(["GoldBull.NetTiller.Resilience.Lockout.DeviceLockoutGuard"], _logger.Categories);
	}

	/// <summary>
	/// Verifies that a container without the telemetry of NetTiller still gets a working lockout guard: the pair is locked and its attempts are refused, and nothing is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_WhenTheContainerHasNoTelemetry_StillLocksAndRefuses()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 1));
		_ = services.RemoveAll<NetTillerTelemetry>();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceLockoutGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<DeviceLockoutGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), Refused());
		bool allowed = (await AskAsync(guard, Attempt(), Ct)).Allowed;

		// Assert
		Assert.False(allowed);
	}
}
