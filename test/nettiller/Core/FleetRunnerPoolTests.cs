// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a <see cref="FleetRunner"/> run does with the session pool of the client: it never pools its own sessions, whatever <see cref="NetTillerOptions.SessionPoolEnabled"/> says, so while pooling is off a run creates
/// no pool object, timer or state, and while it is on a run neither uses nor feeds the pool and an idle pooled session of a device does not block a target of the run.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1069:Test methods with a Timeout should reference TestContext.Current.CancellationToken", Justification = "The tests reach the token through the Ct property of the class, which the analyzer does not follow. The timeout is a guard against a hang, because a hung test would hold the shared test lock.")]
public sealed class FleetRunnerPoolTests
{
	private static readonly string[] _poolInstruments =
	[
		NetTillerTelemetryNames.METRIC_POOL_HITS,
		NetTillerTelemetryNames.METRIC_POOL_MISSES,
		NetTillerTelemetryNames.METRIC_POOL_EVICTIONS,
		NetTillerTelemetryNames.METRIC_POOL_DISCARDS,
	];

	private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget[] Targets(int count) =>
		[.. Enumerable.Range(0, count).Select(static index => new DeviceTarget($"device-{index}.example.com", Name: index.ToString(CultureInfo.InvariantCulture)))];

	private static void Pooled(NetTillerOptions options)
	{
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
	}

	private static async Task<string> Uname(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) =>
		(await session.SendCommandAsync("uname -r", cancellationToken: cancellationToken)).Output;

	/// <summary>
	/// Verifies the invariant of the default: with pooling off, a run (with and without a limit for each target, and streamed) creates no pool, starts no timer that outlives it, and records nothing in the pool instruments;
	/// every session is closed and every slot released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithPoolingOff_CreatesNoPoolObjectTimerOrState()
	{
		// Arrange
		using ClientRig rig = new(time: _time);
		FleetRunner runner = new(rig.Client, _time);

		// Act
		IReadOnlyList<FleetResult<string>> plain = await runner.RunAsync(Targets(3), Uname, cancellationToken: Ct);
		IReadOnlyList<FleetResult<string>> limited = await runner.RunAsync(Targets(3), Uname, new FleetOptions { PerTargetTimeout = _minute }, Ct);
		List<FleetResult<string>> streamed = [];
		await foreach (FleetResult<string> result in runner.RunStreamingAsync(Targets(3), Uname, new FleetOptions { PerTargetTimeout = _minute }, Ct))
		{
			streamed.Add(result);
		}

		// Assert
		Assert.False(rig.Client.HasPool);
		Assert.Equal(0, _time.LiveTimerCount);
		FleetResult<string>[] all = [.. plain, .. limited, .. streamed];
		Assert.Equal(9, all.Length);
		Assert.All(all, static result => Assert.Equal("6.8.0-generic", result.Value));
		Assert.Equal(9, rig.Transports.Requests.Count);
		Assert.Equal(9, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.All(rig.Transports.Scripts, static script => Assert.True(script.LoggedOut));
		Assert.Equal(default, rig.Telemetry.HealthCounters.PoolCounts());
		foreach (string name in _poolInstruments)
		{
			Assert.Empty(rig.Observation.Of(name));
		}
	}

	/// <summary>
	/// Verifies that, with pooling on, a run still opens, runs and closes a session for every target: nothing is kept for the next call, no slot stays held, the pool records no hit and no miss, and it starts no timer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithPoolingOn_NeverPoolsItsSessions()
	{
		// Arrange
		using ClientRig rig = new(Pooled, time: _time);
		FleetRunner runner = new(rig.Client, _time);

		// Act
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(3), Uname, new FleetOptions { PerTargetTimeout = _minute }, Ct);

		// Assert
		Assert.True(rig.Client.HasPool);
		Assert.All(results, static result => Assert.Equal("6.8.0-generic", result.Value));
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(3, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.All(rig.Transports.Scripts, static script => Assert.True(script.LoggedOut));
		Assert.Equal(default, rig.Telemetry.HealthCounters.PoolCounts());
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that an idle pooled session of a device, which holds the only slot of the device, does not block a target of the run: the client closes it, as it does for every call that does not use the pool, and the target runs
	/// on a session of its own.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAnIdlePooledSessionOnTheDevice_ClosesItAndRunsTheTarget()
	{
		// Arrange
		using ClientRig rig = new(Pooled, time: _time);
		FleetRunner runner = new(rig.Client, _time);
		DeviceTarget device = ClientRig.Target;
		_ = await rig.Client.SendCommandAsync(device, "uname -r", cancellationToken: Ct);

		// Act
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync([device], Uname, cancellationToken: Ct);

		// Assert
		FleetResult<string> result = Assert.Single(results);
		Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
		Assert.Equal("6.8.0-generic", result.Value);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.All(rig.Transports.Scripts, static script => Assert.True(script.LoggedOut));
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(0, rig.Telemetry.HealthCounters.PoolCounts().Hits);
	}

	/// <summary>
	/// Verifies that a run leaves the idle pooled sessions of other devices alone: only a target that is refused its slot makes the client close the idle pooled sessions of its own device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithPoolingOn_LeavesTheIdleSessionsOfOtherDevicesPooled()
	{
		// Arrange
		using ClientRig rig = new(Pooled, time: _time);
		FleetRunner runner = new(rig.Client, _time);
		DeviceTarget pooledDevice = new("pooled.example.com");
		_ = await rig.Client.SendCommandAsync(pooledDevice, "uname -r", cancellationToken: Ct);

		// Act
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(2), Uname, cancellationToken: Ct);

		// Assert
		Assert.All(results, static result => Assert.True(result.Succeeded));
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.False(rig.Transports.Scripts[0].LoggedOut);
		Assert.Equal(1, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(2, rig.Leases.Releases);
	}
}
