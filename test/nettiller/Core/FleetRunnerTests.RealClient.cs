// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

public sealed partial class FleetRunnerTests
{
	// ---------------------------------------------------------------- the real client

	/// <summary>
	/// Verifies a whole run over the real client and scripted devices: each target gets a session of its own, the operation runs on it, and every session is closed and every slot released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_OverTheRealClient_RunsEachTargetOnASessionOfItsOwnAndClosesIt()
	{
		// Arrange
		using ClientRig rig = new(time: _time);
		FleetRunner runner = new(rig.Client, _time);

		static async Task<string> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			CommandResult reply = await session.SendCommandAsync("uname -r", cancellationToken: cancellationToken);
			return $"{target.Host}={reply.Output}";
		}

		// Act
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(3), Operation, cancellationToken: Ct);

		// Assert
		Assert.Equal(["device-0.example.com=6.8.0-generic", "device-1.example.com=6.8.0-generic", "device-2.example.com=6.8.0-generic"], results.Select(static result => result.Value));
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(3, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.All(rig.Transports.Scripts, static script => Assert.True(script.LoggedOut));
	}

	/// <summary>
	/// Verifies that a target which the real client refuses at once (no device type is known for it) is that target's failure, and the others run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_OverTheRealClient_ReportsATargetTheClientRefusesAsFailed()
	{
		// Arrange
		using ClientRig rig = new(time: _time);
		FleetRunner runner = new(rig.Client, _time);
		DeviceTarget[] targets = [new("device-0.example.com", DeviceType: "no_such_device_type"), new("device-1.example.com")];

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(targets, static (_, _, _) => Task.FromResult(1), cancellationToken: Ct);

		// Assert
		Assert.Equal([FleetOutcome.Failed, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.IsAssignableFrom<NetTillerException>(results[0].Error);
	}

	// ---------------------------------------------------------------- the limit of one target over the real client

	/// <summary>
	/// Verifies the limit of a target over the real client when the device stops answering in the middle of a command: the target is <see cref="FleetOutcome.TimedOut"/> when the time runs out, its session is closed and its slot
	/// released, and the next target runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_EndsATargetWhoseDeviceStopsAnsweringAndClosesItsSession()
	{
		// Arrange
		using ClientRig rig = new(static options => options.ReadTimeout = TimeSpan.FromMinutes(2), time: _time);
		FleetRunner runner = new(rig.Client, _time);

		async Task<string> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			if (IndexOf(target) == 0)
			{
				// The device takes the command and never answers.
				rig.Transports.Transports[0].Responder = static _ => [];
			}

			return (await session.SendCommandAsync("uname -r", cancellationToken: cancellationToken)).Output;
		}

		// Act: the scripted device moves the fake clock on in slices of a second while the session waits for an answer that never comes, so the time of the first target runs out by itself; nothing else moves the clock, and the second
		// target, which starts after it, needs no time to pass.
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(2), Operation, new FleetOptions { MaxDegreeOfParallelism = 1, PerTargetTimeout = _halfMinute }, Ct);

		// Assert
		Assert.Equal([FleetOutcome.TimedOut, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.IsType<TimeoutException>(results[0].Error);
		Assert.True(results[0].Duration >= _halfMinute);
		Assert.Equal("6.8.0-generic", results[1].Value);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(2, rig.Events.Events.Count(static name => name == "transport:dispose"));
	}

	/// <summary>
	/// Verifies that the limit of a target covers the wait for the slot of its device: a target which finds the only slot of the device held by someone else is <see cref="FleetOutcome.TimedOut"/> when the time runs out, never
	/// connects, takes no slot, and leaves the holder alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_EndsATargetThatWaitsForTheSlotOfItsDevice()
	{
		// Arrange
		using ClientRig rig = new(static options => options.SessionAcquireTimeout = TimeSpan.FromMinutes(5), time: _time);
		FleetRunner runner = new(rig.Client, _time);
		ConcurrencyProbe probe = new();
		await using DeviceSessionLease holder = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			return Task.FromResult(1);
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync([ClientRig.Target], Operation, new FleetOptions { PerTargetTimeout = _halfMinute }, Ct);
		await FleetWait.UntilAsync(() => rig.Leases.Requests.Count == 2, "the target asked for the slot that the holder has");
		_time.Advance(_halfMinute);
		IReadOnlyList<FleetResult<int>> results = await run;
		int heldWhileTheHolderHoldsIt = rig.InProcess!.TrackedKeyCount;
		int releasedWhileTheHolderHoldsIt = rig.Leases.Releases;
		await holder.DisposeAsync();

		// Assert
		FleetResult<int> result = Assert.Single(results);
		Assert.Equal(FleetOutcome.TimedOut, result.Outcome);
		Assert.IsType<TimeoutException>(result.Error);
		Assert.NotNull(result.StartedAt);
		Assert.True(result.Duration >= _halfMinute);
		Assert.Equal(0, probe.Entered);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(1, heldWhileTheHolderHoldsIt);
		Assert.Equal(0, releasedWhileTheHolderHoldsIt);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess.TrackedKeyCount);
	}

	// ---------------------------------------------------------------- the limit of one device

	/// <summary>
	/// Verifies that two targets of one device (the same <see cref="DeviceTarget.DeviceKey"/>) respect <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> however many places the run has: with one slot the second target
	/// waits for the first, with two they run together.
	/// </summary>
	/// <param name="slots">The slots of the device.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 180_000)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task RunAsync_WithTwoTargetsOfOneDevice_RespectsTheSlotsOfTheDevice(int slots)
	{
		// Arrange
		using ClientRig rig = new(
			options =>
			{
				options.MaxConcurrentSessionsPerDevice = slots;
				options.SessionAcquireTimeout = TimeSpan.FromMinutes(5);
			},
			time: _time);
		FleetRunner runner = new(rig.Client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource release = NewGate();
		DeviceTarget[] targets = [new("10.0.0.1", DeviceKey: "CMDB-17"), new("10.0.0.2", DeviceKey: "CMDB-17")];

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await release.Task.WaitAsync(cancellationToken);
			return 1;
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(targets, Operation, cancellationToken: Ct);
		await FleetWait.UntilAsync(() => rig.Leases.Requests.Count == 2, "both targets asked for a slot");
		await FleetWait.UntilAsync(() => probe.Current == slots, "the slots of the device taken");
		await FleetWait.SettleAsync();
		int insideWhileHeld = probe.Current;
		release.SetResult();
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal(slots, insideWhileHeld);
		Assert.Equal(slots, probe.Max);
		Assert.Equal(2, probe.Entered);
		Assert.All(results, static result => Assert.True(result.Succeeded));
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}
}
