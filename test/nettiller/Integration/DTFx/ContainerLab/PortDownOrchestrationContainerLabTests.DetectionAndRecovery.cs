// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class PortDownOrchestrationContainerLabTests
{
	/// <summary>
	/// A target without a device type is detected over the real session (<c>uname -a</c> on a real kernel answers <c>linux</c>), and the detected type is the one every later request names, including the two child pushes of the
	/// bounce: the run goes all the way to the bounce and ends <see cref="PortDownOutcome.StillDown"/> because the peer stays down.
	/// </summary>
	[Fact]
	public async Task RunAsync_TargetWithoutDeviceType_DetectsLinuxAndRunsTheFullBounceWithTheDetectedType()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.DETECT_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		PortDownInputV2 input = new PortDownInputV2(ClabLabs.Target(lab, "n1", deviceType: null), [interfaceName]) with
		{
			Actions = PortDownActions.DiagnoseAndRemediate,
			AllowPatterns = [$"^{interfaceName}$"],
			HoldDown = TimeSpan.Zero,
			BounceDelay = TimeSpan.FromSeconds(1),
			MaxBounceAttempts = 1,
			RecoveryInterval = TimeSpan.FromSeconds(1),
			RecoveryTimeout = TimeSpan.FromSeconds(5),
			StabilizationPeriod = TimeSpan.Zero,
		};
		PortDownRun run = await RunAsync(lab, input, cancellationToken);

		Assert.Null(input.Target.DeviceType);
		Assert.True(run.Result.DeviceTypeDetected);
		Assert.Equal("linux", run.Result.DeviceType);
		Assert.False(run.Result.Unsupported);
		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.StillDown, interfaceResult.Outcome);
		Assert.Equal(1, interfaceResult.BounceAttempts);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);

		// The first live Device/Detect run: exactly one detection, and the requests after it carry the detected type.
		Assert.Equal(1, run.History.Completed(DETECT_ACTIVITY));
		using (JsonDocument detection = JsonDocument.Parse(FirstCompletedResult(run.History, DETECT_ACTIVITY)))
		{
			// uname -a on the real kernel scores the linux signature 95, and nothing else matches.
			Assert.True(detection.RootElement.GetProperty("connected").GetBoolean());
			Assert.Equal("linux", detection.RootElement.GetProperty("bestMatch").GetString());
			Assert.Equal(75, detection.RootElement.GetProperty("bestAccuracy").GetInt32());
			Assert.Equal(1, detection.RootElement.GetProperty("candidates").GetArrayLength());
		}

		Assert.Equal(2, run.History.ChildrenFinished(PUSH_ORCHESTRATION));
		ClabHistory.Entry[] statusBatches = [.. run.History.Events.Where(static entry => entry.Type == ClabHistory.TASK_SCHEDULED && entry.Name?.EndsWith(SEND_BATCH_ACTIVITY, StringComparison.Ordinal) == true)];
		Assert.NotEmpty(statusBatches);
		Assert.All(statusBatches, static entry => Assert.Contains("linux", entry.Input, StringComparison.OrdinalIgnoreCase));
		ClabHistory.Entry[] pushes = [.. run.History.Events.Where(static entry => entry.Type == ClabHistory.SUB_ORCHESTRATION_CREATED)];
		Assert.Equal(2, pushes.Length);
		Assert.All(pushes, static entry => Assert.Contains("linux", entry.Input, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>The shutdown is observed on the device, the peer comes back during the bounce delay, and the no-shutdown push brings the interface back with carrier: restored.</summary>
	[Fact]
	public async Task RunAsync_PeerComesBackDuringTheBounceDelay_RestoresTheInterface()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.RESTORED_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(ClabLabs.DeviceOptions(lab, "n1", labFixture.Password), cancellationToken);
		PortDownInputV2 input = FastInput(lab, interfaceName) with { AllowPatterns = [$"^{interfaceName}$"], BounceDelay = TimeSpan.FromSeconds(5), RecoveryTimeout = TimeSpan.FromSeconds(30) };
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

		// The orchestration's own shutdown push takes n1's interface administratively down, and only then does the bounce delay start: repair the peer in that window.
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_ADMIN_DOWN, TimeSpan.FromSeconds(90), cancellationToken);
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: true, cancellationToken);

		PortDownRun run = await FinishAsync(host, instance, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.Restored, interfaceResult.Outcome);
		Assert.Equal(1, interfaceResult.BounceAttempts);
		Assert.Equal(PortState.Up, interfaceResult.FinalState);
		Assert.False(interfaceResult.RequiresOperator);
		Assert.Equal(2, run.History.ChildrenFinished(PUSH_ORCHESTRATION));

		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_LOWER_UP, show.Stdout);
	}

	/// <summary>The interface comes back after the bounce and then loses carrier again during the stabilization period: flapping.</summary>
	[Fact]
	public async Task RunAsync_PeerDropsAgainDuringTheStabilizationPeriod_ReportsFlapping()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.FLAPPING_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(ClabLabs.DeviceOptions(lab, "n1", labFixture.Password), cancellationToken);
		PortDownInputV2 input = FastInput(lab, interfaceName) with
		{
			AllowPatterns = [$"^{interfaceName}$"],
			BounceDelay = TimeSpan.FromSeconds(5),
			RecoveryTimeout = TimeSpan.FromSeconds(30),
			StabilizationPeriod = TimeSpan.FromSeconds(10),
		};
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_ADMIN_DOWN, TimeSpan.FromSeconds(90), cancellationToken);
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: true, cancellationToken);

		// The no-shutdown push brings n1's interface up with carrier ...
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_LOWER_UP, TimeSpan.FromSeconds(90), cancellationToken);

		// ... but the peer may only be dropped once the orchestration has READ that carrier (dropping it earlier would fail its recovery poll: StillDown) and has started waiting out the stabilization period.
		_ = await host.WaitForHistoryAsync(instance.InstanceId, StabilizationWaitStarted, _historyTimeout, "the stabilization wait to start after a status read that saw the carrier", cancellationToken);
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: false, cancellationToken);

		PortDownRun run = await FinishAsync(host, instance, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.Flapping, interfaceResult.Outcome);
		Assert.Equal(1, interfaceResult.BounceAttempts);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);
		Assert.Equal(2, run.History.ChildrenFinished(PUSH_ORCHESTRATION));

		// The device is left administratively up (the bounce's last command), without carrier.
		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_NO_CARRIER, show.Stdout);
	}

	/// <summary>The interface recovers by itself while the orchestration waits out a long hold-down: it is read again, found up, and no bounce is sent.</summary>
	[Fact]
	public async Task RunAsync_PeerComesBackDuringTheHoldDown_ReportsRecoveredWithoutAction()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.RECOVERED_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(ClabLabs.DeviceOptions(lab, "n1", labFixture.Password), cancellationToken);
		PortDownInputV2 input = FastInput(lab, interfaceName) with { AllowPatterns = [$"^{interfaceName}$"], HoldDown = TimeSpan.FromSeconds(10) };
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

		// The first status batch has completed (it read the interface down), so the hold-down is under way or about to start: repair the peer.
		_ = await host.WaitForHistoryAsync(instance.InstanceId, static history => history.Completed(SEND_BATCH_ACTIVITY) >= 1, _historyTimeout, "the first status batch to complete", cancellationToken);
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: true, cancellationToken);

		PortDownRun run = await FinishAsync(host, instance, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.RecoveredWithoutAction, interfaceResult.Outcome);
		Assert.Equal(PortState.Up, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.NotNull(interfaceResult.Diagnostics);
		Assert.Equal(1, run.History.Count(ClabHistory.TIMER_CREATED));
		Assert.Single(run.Tree);

		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_LOWER_UP, show.Stdout);
	}

	/// <summary>
	/// A domain that has no enable secret cannot change a Linux device: its reads run as the plain user, but the shutdown push's session cannot enter configuration mode (<c>sudo -s</c> asks for a password, and with no
	/// enable secret configured the engine types nothing at that prompt, since an empty answer can lock an account), so the push fails with <c>AuthFailed</c>, nothing is changed, and the orchestration reports remediation
	/// failed with that code. (<c>n3</c>'s user has no <c>sudo</c> rights either, so a typed password would not have helped.)
	/// </summary>
	/// <remarks>
	/// The missing secret is the trigger, not the node alone: with a secret configured (the lab default) EVERY session elevates with <c>sudo -s</c> before it runs its body, reads included, so on <c>n3</c> the status read
	/// itself would fail and the device would end <see cref="DeviceOutcome.Failed"/> before any push. Omitting <c>NET_ADMIN</c> is not a trigger either (the <c>linux</c> kind is privileged by default).
	/// </remarks>
	[Fact]
	public async Task RunAsync_DeviceUserWithoutSudoRights_ReportsRemediationFailedAndLeavesTheInterfaceAlone()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.UNPRIVILEGED_INTERFACE;

		await ClabLabs.SetLinkAsync(lab, "n2", PortDownLab.UNPRIVILEGED_PEER_INTERFACE, up: false, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n3", interfaceName, ClabLabs.INTERFACE_NO_CARRIER, _stateTimeout, cancellationToken);

		// Without an enable secret the reads run as the plain user, so the status is read and the failure is in the change: its session cannot enter configuration mode (sudo -s asks for the secret the domain does
		// not have, and nothing is typed), and the short read timeout bounds any wait for a prompt.
		PortDownRun run = await RunAsync(
			lab,
			FastInput(lab, interfaceName, node: "n3") with { AllowPatterns = [$"^{interfaceName}$"] },
			cancellationToken,
			node: "n3",
			configure: static options =>
			{
				options.PrivilegedModeSecret = null;
				options.ReadTimeout = TimeSpan.FromSeconds(5);
			});

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.RemediationFailed, interfaceResult.Outcome);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, interfaceResult.ErrorCode);
		Assert.Contains("The device asked for the enable secret, but none is configured for this session, so nothing was typed.", interfaceResult.Error, StringComparison.Ordinal);
		Assert.Equal(1, interfaceResult.BounceAttempts);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);
		Assert.False(interfaceResult.RequiresOperator);
		Assert.NotNull(interfaceResult.Diagnostics);

		// Only the shutdown push ran, and nothing was sent after its failure: no delay, no no-shutdown push.
		Assert.Equal(1, run.History.ChildrenFinished(PUSH_ORCHESTRATION));
		Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		Assert.Equal(2, run.Tree.Count);

		ContainerLabExecResult show = await lab.ExecAsync("n3", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_NO_CARRIER, show.Stdout);
	}
}
