// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The limits that protect a device and a worker, on the real wire: the per-device session gate (two orchestrations on one device run one after the other, and a slot that
/// stays taken becomes <c>DeviceBusy</c>) and the request-override policy of a single-device domain. The activity timeout (<c>Timeout</c>) has a class of its own,
/// <see cref="ActivityLimitOrchestrationTests"/>.
/// </summary>
/// <param name="fixture">The host of the tests that use the default configuration.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GateAndTimeoutOrchestrationTests(DtfxFixture fixture) : IClassFixture<DtfxFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string HOLD = "show hold";

	private static readonly TimeSpan _soon = TimeSpan.FromSeconds(60);

	private DtfxHost Host => fixture.Host;

	private static DeviceRunInputV2 Input(DeviceTargetV2 target, string command, int attempts, TimeSpan? readTimeout = null) =>
		new(target, new CommandRunSpecV2([command]) { ReadTimeout = readTimeout }) { Retry = DtfxOperations.Retry(attempts) };

	#region Gate

	/// <summary>
	/// Verifies that two orchestrations on the same device do not overlap: while the first holds the device's only session slot (its command has not finished), the second
	/// activity is waiting for the slot and no second SSH connection reaches the device; once the first is released, the second connects and both succeed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_TwoOrchestrationsOnOneDevice_RunOneAfterTheOther()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using HoldLatch latch = new(HOLD);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(latch.ServerOptions, customize: scripted => scripted.Outputs[HOLD] = ["held output"], cancellationToken: testToken);
		DeviceTargetV2 target = DtfxOperations.Target(device, "cisco_ios");

		try
		{
			// Act
			OrchestrationInstance first = await Host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, Input(target, HOLD, attempts: 1, readTimeout: TimeSpan.FromSeconds(20)));
			await DtfxHost.UntilAsync(() => Task.FromResult(latch.Entered), _soon, "the device to receive the held command", testToken);
			OrchestrationInstance second = await Host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, Input(target, "show version", attempts: 1));
			await DtfxHost.UntilAsync(
				async () => (await Host.GetTreeAsync(second.InstanceId)).Any(static node => node.History.Scheduled(DtfxOperations.SEND_BATCH) > 0),
				_soon,
				"the second orchestration to schedule its activity",
				testToken);

			// The second activity is running by now and waits for the slot; no second connection may reach the device while the first holds it.
			await DtfxHost.HoldsAsync(() => device.AcceptedSessions == 1, TimeSpan.FromSeconds(1), "only the first session is open while it holds the slot", testToken);
			int sessionsWhileHeld = device.AcceptedSessions;
			latch.Release();

			DtfxRun<DeviceRunResultV2> firstRun = await Host.WaitAsync<DeviceRunResultV2>(first, DtfxHost.OrchestrationDeadline, testToken);
			DtfxRun<DeviceRunResultV2> secondRun = await Host.WaitAsync<DeviceRunResultV2>(second, DtfxHost.OrchestrationDeadline, testToken);

			// Assert
			Assert.Equal(1, sessionsWhileHeld);
			Assert.Equal(DeviceOutcome.Succeeded, firstRun.Completed.Outcome);
			Assert.Equal(DeviceOutcome.Succeeded, secondRun.Completed.Outcome);
			Assert.Contains("held output", Assert.Single(firstRun.Completed.Commands!.Results).Output, StringComparison.Ordinal);
			Assert.Equal(2, device.AcceptedSessions);
		}
		finally
		{
			latch.Release();
		}
	}

	/// <summary>
	/// Verifies that a slot that stays taken longer than the acquire timeout is <c>DeviceBusy</c> on the wire, and that the code is a retriable one: the second orchestration is
	/// scheduled twice when its policy allows two attempts, and each attempt fails on the gate without ever opening a connection of its own.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenTheSlotStaysTakenPastTheAcquireTimeout_FailsDeviceBusyAndIsRetried()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DtfxHostOptions options = new() { Domains = [DtfxDomain.Default], ConfigureCore = static (_, core) => core.SessionAcquireTimeout = TimeSpan.FromSeconds(1) };
		await using DtfxHost host = await DtfxHost.StartAsync(options, testToken);
		using HoldLatch latch = new(HOLD);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(latch.ServerOptions, cancellationToken: testToken);
		DeviceTargetV2 target = DtfxOperations.Target(device, "cisco_ios");

		try
		{
			// Act
			OrchestrationInstance first = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, Input(target, HOLD, attempts: 1, readTimeout: TimeSpan.FromSeconds(20)));
			await DtfxHost.UntilAsync(() => Task.FromResult(latch.Entered), _soon, "the device to receive the held command", testToken);
			DtfxRun<DeviceRunResultV2> second = await host.RunDeviceAsync(Input(target, "show version", attempts: 2), testToken);
			latch.Release();
			DtfxRun<DeviceRunResultV2> firstRun = await host.WaitAsync<DeviceRunResultV2>(first, DtfxHost.OrchestrationDeadline, testToken);

			// Assert
			Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, second.Completed.ErrorCode);
			Assert.Equal(2, second.History.Scheduled(DtfxOperations.SEND_BATCH));
			Assert.Equal(2, second.History.Count(DtfxHistory.TASK_FAILED));
			Assert.Single(device.Devices);

			// The first orchestration is not the subject of this test: it only has to end (its command was released and it either finished or ran into its own read timeout).
			Assert.True(firstRun.State.OrchestrationStatus == OrchestrationStatus.Completed);
		}
		finally
		{
			latch.Release();
		}
	}

	#endregion

	#region Request override

	/// <summary>
	/// Verifies a single-device domain with request overrides switched off: the orchestration always sends the host, port and device type of its target, and because they equal
	/// the domain's configured ones that is not an override, so the run works; a target that names another port is refused as <c>Unsupported</c> and is not retried.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithRequestOverridesOffOnASingleDeviceDomain_RunsTheConfiguredDeviceAndRefusesAnother()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: testToken);
		await using ScriptedSshServer other = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: testToken);
		DtfxHostOptions options = new()
		{
			Domains = [DtfxDomain.Default],
			ConfigureCore = (_, core) =>
			{
				core.Host = ScriptedSshServer.Host;
				core.Port = device.Port;
				core.DeviceType = "cisco_ios";
			},
			ConfigureActivities = static (_, activity) => activity.AllowRequestConnectionOverride = false,
		};
		await using DtfxHost host = await DtfxHost.StartAsync(options, testToken);

		// Act
		DtfxRun<DeviceRunResultV2> configured = await host.RunDeviceAsync(Input(DtfxOperations.Target(device, "cisco_ios"), "show version", attempts: 1), testToken);
		DtfxRun<DeviceRunResultV2> another = await host.RunDeviceAsync(Input(DtfxOperations.Target(other, "cisco_ios"), "show version", attempts: 3), testToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, configured.Completed.Outcome);
		Assert.Equal(DeviceOutcome.Failed, another.Completed.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, another.Completed.ErrorCode);
		Assert.Equal(1, another.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(0, other.AcceptedSessions);
	}

	#endregion
}
