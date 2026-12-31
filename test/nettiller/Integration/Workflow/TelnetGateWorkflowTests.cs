// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The Telnet gate through the workflows. The worker decides nothing about Telnet: it passes the request of the Telnet credential domain to the client, and the Telnet package refuses it as <c>Unsupported</c>, a
/// failure no retry can change. Every test runs against a scripted device that would answer, so that a refusal cannot be an accident of an unreachable one: the device must see no connection, the policy that allows
/// three attempts must make one, and no timer may be created.
/// </summary>
/// <param name="fixture">The two hosts of this class.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class TelnetGateWorkflowTests(TelnetGateFixture fixture) : IClassFixture<TelnetGateFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string TELNET_TYPE = "cisco_ios";

	private static DeviceRunInputV2 Input(DeviceTargetV2 target) => new(target, new CommandRunSpecV2(["show version"])) { Retry = WorkflowOperations.Retry(3) };

	/// <summary>
	/// Verifies that a request in the Telnet credential domain is refused by the Telnet package while it is switched off: <c>Unsupported</c>, the message says Telnet is disabled, one attempt, no connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnATelnetDeviceTypeWhileTelnetIsSwitchedOff_IsRefusedByThePackageAfterOneAttempt()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceRunResultV2> run = await fixture.SwitchedOff.RunDeviceAsync(Input(WorkflowOperations.Target(device, TELNET_TYPE, serviceKey: WorkflowDomain.TELNET)), TestContext.Current.CancellationToken);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("Telnet is disabled", result.Error, StringComparison.Ordinal);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(0, run.History.TimerCreatedCount());
		Assert.Equal(0, device.AcceptedSessions);
	}

	/// <summary>
	/// Verifies that the same device type in the SSH credential domain is not touched by the gate: it connects and runs the command on the same worker.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnTheSshDeviceTypeOfTheSameFamily_IsNotRefused()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceRunResultV2> run = await fixture.SwitchedOff.RunDeviceAsync(Input(WorkflowOperations.Target(device, "cisco_ios")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Completed.Outcome);
		Assert.Equal(1, device.AcceptedSessions);
	}

	/// <summary>
	/// Verifies that the wait for a Telnet device ends at the first probe although there is time left: the refusal is <c>Unsupported</c>, final and without a timer, because a device that is refused for its transport
	/// does not become reachable by waiting. The refusal is raised before a probe is made, so the category travels in the code of the failure.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_OnATelnetDeviceTypeWhileTelnetIsSwitchedOff_GivesUpAtOnceAndReportsAFinalFailure()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceWaitInputV2 input = new(WorkflowOperations.Target(device, TELNET_TYPE, serviceKey: WorkflowDomain.TELNET)) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(1) };

		// Act
		WorkflowRun<DeviceProbeResultV2> run = await fixture.SwitchedOff.RunWaitAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceProbeResultV2 probe = run.Completed;
		Assert.False(probe.Connected);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, probe.ErrorCode);
		Assert.False(probe.IsRetriable);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.TEST_CONNECTION));
		Assert.Equal(0, run.History.TimerCreatedCount());
		Assert.Equal(0, device.AcceptedSessions);
	}

	/// <summary>
	/// Verifies that in a fleet the refusal costs one device and no more: the Telnet device is a failed entry with <c>Unsupported</c> after one attempt, and the SSH device next to it succeeds.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnAFleetWithATelnetDevice_FailsOnlyThatDevice()
	{
		// Arrange
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer telnetDevice = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer sshDevice = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = [WorkflowOperations.Target(telnetDevice, TELNET_TYPE, "telnet", WorkflowDomain.TELNET), WorkflowOperations.Target(sshDevice, "cisco_ios", "ssh")];

		// Act
		WorkflowRun<FleetResultV2> run = await fixture.SwitchedOff.RunFleetAsync(new FleetRunInputV2(targets, new CommandRunSpecV2(["show version"])) { Retry = WorkflowOperations.Retry(3) }, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Completed.Summary;
		Assert.Equal(1, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		FleetDeviceEntryV2 refused = Assert.Single(summary.Devices, static device => device.Name == "telnet");
		Assert.True(refused.Failed);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, refused.ErrorCode);
		Assert.False(Assert.Single(summary.Devices, static device => device.Name == "ssh").Failed);
		Assert.Equal(0, telnetDevice.AcceptedSessions);
		Assert.Equal(1, sshDevice.AcceptedSessions);
	}
}
