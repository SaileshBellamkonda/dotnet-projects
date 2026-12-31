// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Device/WaitUntilReachable</c> against scripted SSH devices: the probe that the workflow repeats on durable timers, and what the failure data of a probe tells it about whether another probe can
/// help. A refusal that no repetition can change ends the wait at the first probe, with the category and the retry flag of the failure in the result; a refusal that can change (nothing listens yet) is probed again
/// until the deadline.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class DeviceWaitWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	private static DeviceWaitInputV2 Wait(DeviceTargetV2 target, TimeSpan timeout) => new(target)
	{
		Timeout = timeout,
		Interval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(1),
	};

	/// <summary>
	/// Verifies that a device that accepts the first probe ends the wait at once: one probe, no timer, and a result with no failure data.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_OnAReachableDevice_EndsAtTheFirstProbe()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(WorkflowOperations.Target(device, "cisco_ios"), TimeSpan.FromSeconds(30)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.True(probe.Connected);
		Assert.Null(probe.ErrorCode);
		Assert.Null(probe.FailureKind);
		Assert.Null(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.TimerCreatedCount());
	}

	/// <summary>
	/// Verifies that a refused login ends the wait at the first probe although there is time left: the failure is <c>AuthenticationFailed</c> and not retriable, so the workflow neither waits on a timer nor probes
	/// again (a second login with the same password could lock the account).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenTheLoginIsRefused_GivesUpAtOnceAndReportsAFinalFailure()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(OnlyAccount("somebody-else", "another-password"), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(WorkflowOperations.Target(device, "cisco_ios"), TimeSpan.FromSeconds(60)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.AuthenticationFailed, probe.FailureKind);
		Assert.False(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.TimerCreatedCount());
		Assert.Equal(1, device.AcceptedSessions);
	}

	/// <summary>
	/// Verifies that a host key that does not match the pin ends the wait at the first probe: <c>HostKeyRejected</c>, not retriable, and no timer.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenTheHostKeyDoesNotMatchThePin_GivesUpAtOnceAndReportsAFinalFailure()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(WorkflowOperations.Target(device, "cisco_ios", serviceKey: WorkflowDomain.BAD_PIN), TimeSpan.FromSeconds(60)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.HostKeyRejected, probe.FailureKind);
		Assert.False(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.TimerCreatedCount());
	}

	/// <summary>
	/// Verifies that a refused connection is probed again until the deadline: each wait between two probes is a durable timer, and the result that comes back at the deadline carries the failure of the last probe,
	/// <c>ConnectFailed</c>, as retriable.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhenNothingListens_ProbesUntilTheDeadlineAndReportsARetriableFailure()
	{
		// Arrange
		DeviceTargetV2 target = WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed");

		// Act
		// The window holds the first probe and one more: a refused connection takes some 2 s to report on Windows.
		WorkflowRun<DeviceProbeResultV2> run = await Host.RunWaitAsync(Wait(target, TimeSpan.FromSeconds(8)), TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, probe.ErrorCode);
		Assert.Equal(DeviceFailureKind.ConnectFailed, probe.FailureKind);
		Assert.True(probe.IsRetriable);
		Assert.True(run.History.Scheduled(WorkflowOperations.TEST_CONNECTION) >= 2, "A refused connection is probed again.");
		Assert.Equal(run.History.Scheduled(WorkflowOperations.TEST_CONNECTION) - 1, run.History.TimerCreatedCount());
	}
}
