// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// <c>NetTiller/Device/WaitUntilReachable</c> against scripted SSH devices: the probe that the orchestration repeats on durable timers, and what the failure data of a probe tells it about whether
/// another probe can help. A refusal that no repetition can change ends the wait at the first probe, with the category and the retry flag of the failure in the result; a refusal that can
/// change (nothing listens yet) is probed again until the deadline.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceWaitOrchestrationTests(DtfxFixture fixture) : IClassFixture<DtfxFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	// The window of the wait that must be probed again. The orchestration measures it on its own clock, so the round trip of the first probe uses it up: that probe took 1.2 to 1.5 s in a whole run on
	// 32 cores (0.25 s alone, and up to 4.8 s before the project ran on the server collector), and one more interval of a second has to fit after it.
	private static readonly TimeSpan _refusedWindow = TimeSpan.FromSeconds(8);

	private DtfxHost Host => fixture.Host;

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	private static DeviceWaitInputV2 Wait(DeviceTargetV2 target, TimeSpan timeout) => new(target)
	{
		Timeout = timeout,
		Interval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(1),
	};

	/// <summary>Verifies that a device that accepts the first probe ends the wait at once: one probe, no timer, and a result with no failure data.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_OnAReachableDevice_EndsAtTheFirstProbe()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DtfxRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(DtfxOperations.Target(device, "cisco_ios"), TimeSpan.FromSeconds(30)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.True(probe.Connected);
		Assert.Null(probe.ErrorCode);
		Assert.Null(probe.FailureKind);
		Assert.Null(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.Count(DtfxHistory.TIMER_CREATED));
	}

	/// <summary>
	/// Verifies that a refused login ends the wait at the first probe although there is time left: the failure is <c>AuthenticationFailed</c> and not retriable, so the orchestration neither waits on a timer nor
	/// probes again (a second login with the same password could lock the account).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenTheLoginIsRefused_GivesUpAtOnceAndReportsAFinalFailure()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount("somebody-else", "another-password"), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DtfxRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(DtfxOperations.Target(device, "cisco_ios"), TimeSpan.FromSeconds(60)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, probe.FailureKind);
		Assert.False(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.Count(DtfxHistory.TIMER_CREATED));
		Assert.Equal(1, device.AcceptedSessions);
	}

	/// <summary>Verifies that a host key that does not match the pin ends the wait at the first probe: <c>HostKeyRejected</c>, not retriable, no timer.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenTheHostKeyDoesNotMatchThePin_GivesUpAtOnceAndReportsAFinalFailure()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DtfxRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(DtfxOperations.Target(device, "cisco_ios", serviceKey: DtfxDomain.BAD_PIN), TimeSpan.FromSeconds(60)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.HostKeyRejected, probe.FailureKind);
		Assert.False(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.Count(DtfxHistory.TIMER_CREATED));
	}

	/// <summary>
	/// Verifies that a refused connection is probed again until the deadline: each wait between two probes is a durable timer, and the result that comes back at the deadline carries the failure of the last
	/// probe, <c>ConnectFailed</c>, as retriable.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenNothingListens_ProbesUntilTheDeadlineAndReportsARetriableFailure()
	{
		// Arrange
		DeviceTargetV2 target = DtfxOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed");

		// Act
		DtfxRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(target, _refusedWindow), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.ConnectFailed, probe.FailureKind);
		Assert.True(probe.IsRetriable);
		int probes = run.History.Scheduled(DtfxOperations.TEST_CONNECTION);
		run.Expect(probes >= 2, $"A refused connection is probed again; the run probed {probes} time(s).");
		run.Expect(probes - 1 == run.History.Count(DtfxHistory.TIMER_CREATED), $"Each wait between two probes is a durable timer; the run probed {probes} time(s) and created {run.History.Count(DtfxHistory.TIMER_CREATED)} timer(s).");
	}
}
