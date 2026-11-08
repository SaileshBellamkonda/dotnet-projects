// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// End-to-end tests of the real <c>NetTiller.DTFx</c> <c>NetTiller/Port/Down</c> orchestration against a real
/// containerlab-deployed node: a real Durable Task worker runs the real orchestration and the real
/// <c>NetTiller.DTFx.Activities</c> activities, which open a real SSH session over the wire to a real OpenSSH server running
/// inside a containerlab node. The lab is the class's shared lab (<see cref="PortDownLab"/>, one deployment for all the tests of the class); the tests skip with a reason when no Docker engine answers, and
/// fail when one answers but the lab cannot be brought up.
/// </summary>
/// <remarks>
/// <para>
/// The lab is three linux-kind nodes: <c>n1</c> runs the real OpenSSH server the orchestration connects to, published on its container port 2222 with <c>NET_ADMIN</c> added (the <c>linux</c> kind is privileged by
/// default, so the capability documents the intent rather than being what makes <c>ip link set</c> work on <c>n1</c>); <c>n2</c> is an <c>alpine:3.20</c> peer with <c>NET_ADMIN</c>; <c>n3</c> is a second OpenSSH server whose user has no
/// <c>sudo</c> rights. <c>n1</c> and <c>n2</c> are joined by one veth link per test (<c>n1:ethK</c> — <c>n2:ethK</c>), so each test owns its interface and the tests share no link state.
/// </para>
/// <para>
/// A veth pair's carrier state mirrors its peer's administrative state: bringing <c>n2</c>'s interface
/// administratively down leaves <c>n1</c>'s own interface administratively up but without <c>LOWER_UP</c> — a real,
/// externally-caused "port down" condition (not an operator shutdown of <c>n1</c> itself), which is exactly the
/// <see cref="PortState.OperDown"/> condition this orchestration's remediation targets. Because the fault is on the
/// peer, not on <c>n1</c>, bouncing <c>n1</c>'s own interface cannot restore it unless the test also repairs the peer: the remediation test asserts the
/// orchestration still runs its real bounce commands against the real device and correctly reports
/// <see cref="PortDownOutcome.StillDown"/>, and the restored, flapping and recovered tests repair or break the peer at a moment they learn from the device or the orchestration's history, never from a sleep.
/// </para>
/// <para>
/// The tests assert, besides the outcome, the fields the outcome implies (initial and final state, bounce attempts, planned commands, diagnostics), what the orchestration's history shows (how many status batches and child
/// pushes it scheduled) and what the device looks like afterwards. The secrecy scan of <see cref="NetTillerWorkerHost"/> runs on every finished orchestration and its children.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "PortDown")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownOrchestrationContainerLabTests(PortDownLab labFixture) : IClassFixture<PortDownLab>
{
	private const string PUSH_ORCHESTRATION = "NetTiller/Config/Push";

	private const string SEND_ACTIVITY = "NetTiller/Command/Send";

	private const string SEND_BATCH_ACTIVITY = "NetTiller/Command/SendBatch";

	private const string DETECT_ACTIVITY = "NetTiller/Device/Detect";

	private static readonly TimeSpan _stateTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _historyTimeout = TimeSpan.FromSeconds(120);

	/// <summary>Diagnose-only: a real down interface is read and diagnosed, and nothing is changed on the device.</summary>
	[Fact]
	public async Task RunAsync_DiagnoseOnly_ReturnsRealDiagnosticsForOperDownInterfaceWithoutChangingTheDevice()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.DIAGNOSE_INTERFACE;

		// Break the link from the peer's side only: n1's own interface is never touched here, so its OperDown state is a real, externally-caused condition.
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: false, cancellationToken);

		NetTillerOptions deviceOptions = ClabLabs.DeviceOptions(lab, "n1", labFixture.Password);
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(deviceOptions, cancellationToken);

		PortDownInputV2 input = new(ClabLabs.Target(lab, "n1"), [interfaceName])
		{
			Actions = PortDownActions.Diagnose,
		};

		(OrchestrationState state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.DoesNotContain(labFixture.Password, state.Output ?? string.Empty, StringComparison.Ordinal);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		PortDownInterfaceResultV2 interfaceResult = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, interfaceResult.Outcome);
		Assert.NotNull(interfaceResult.Diagnostics);
		Assert.NotEmpty(interfaceResult.Diagnostics!);

		// "Diagnose" alone must never touch the device: n1's own interface is still administratively up (the admin "UP" flag is still present in its flag list),
		// exactly as the peer-down left it. Its operational state stays "state DOWN" regardless (n2 is still down), so that is not checked here.
		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_ADMIN_UP, show.Stdout);
	}

	/// <summary>Diagnose and remediate: a real bounce runs against the device for a real down interface, and the orchestration correctly reports it could not be restored (the fault is on the peer, not on the bounced interface itself).</summary>
	[Fact]
	public async Task RunAsync_DiagnoseAndRemediate_RunsRealBounceAndReportsStillDownWhenThePeerStaysDown()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.REMEDIATE_INTERFACE;

		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: false, cancellationToken);

		NetTillerOptions deviceOptions = ClabLabs.DeviceOptions(lab, "n1", labFixture.Password);
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(deviceOptions, cancellationToken);

		PortDownInputV2 input = new(ClabLabs.Target(lab, "n1"), [interfaceName])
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

		(OrchestrationState state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.DoesNotContain(labFixture.Password, state.Output ?? string.Empty, StringComparison.Ordinal);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		PortDownInterfaceResultV2 interfaceResult = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.StillDown, interfaceResult.Outcome);
		Assert.Equal(1, interfaceResult.BounceAttempts);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);

		// The bounce's last real command against the device is "ip link set dev <if> up" (confirmed in this orchestration's own BounceAsync): n1's interface is
		// left administratively up, not shut down, even though the orchestration correctly reports the interface as still down overall.
		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_ADMIN_UP, show.Stdout);
	}

	/// <summary>An interface that is up (the peer is up too, so it has carrier) is reported as already up and nothing but the one status batch is sent.</summary>
	[Fact]
	public async Task RunAsync_InterfaceWithCarrier_ReportsAlreadyUpAfterOneStatusBatch()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.ALREADY_UP_INTERFACE;

		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_LOWER_UP, _stateTimeout, cancellationToken);

		PortDownRun run = await RunAsync(lab, FastInput(lab, interfaceName) with { AllowPatterns = [$"^{interfaceName}$"] }, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(interfaceName, interfaceResult.Interface);
		Assert.Equal(PortState.Up, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.AlreadyUp, interfaceResult.Outcome);
		Assert.Equal(PortState.Up, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.Null(interfaceResult.Diagnostics);
		Assert.Null(interfaceResult.PlannedCommands);
		Assert.False(interfaceResult.RequiresOperator);
		Assert.Equal("linux", run.Result.DeviceType);
		Assert.False(run.Result.DeviceTypeDetected);
		Assert.Equal(1, run.History.Scheduled(SEND_BATCH_ACTIVITY));
		Assert.Single(run.Tree);
	}

	/// <summary>An interface that does not exist on the device (<c>eth99</c>) is reported as not found, before any diagnostic or bounce.</summary>
	[Fact]
	public async Task RunAsync_InterfaceThatDoesNotExist_ReportsNotFoundWithoutDiagnosticsOrBounce()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = "eth99";

		PortDownRun run = await RunAsync(lab, FastInput(lab, interfaceName) with { AllowPatterns = [$"^{interfaceName}$"] }, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(interfaceName, interfaceResult.Interface);
		Assert.Equal(PortState.NotFound, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.NotFound, interfaceResult.Outcome);
		Assert.Equal(PortState.NotFound, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.Null(interfaceResult.Diagnostics);
		Assert.Null(interfaceResult.PlannedCommands);
		Assert.Equal(1, run.History.Scheduled(SEND_BATCH_ACTIVITY));
		Assert.Single(run.Tree);
	}

	/// <summary>An interface that was shut down on the device itself is administratively down, not a port-down fault: it is left as found and still down afterwards.</summary>
	[Fact]
	public async Task RunAsync_InterfaceShutDownOnTheDevice_SkipsAsAdminDownAndLeavesItDown()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.ADMIN_DOWN_INTERFACE;

		await ClabLabs.SetLinkAsync(lab, "n1", interfaceName, up: false, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_ADMIN_DOWN, _stateTimeout, cancellationToken);

		PortDownRun run = await RunAsync(lab, FastInput(lab, interfaceName) with { AllowPatterns = [$"^{interfaceName}$"] }, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.AdminDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, interfaceResult.Outcome);
		Assert.Equal(PortState.AdminDown, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.False(interfaceResult.RequiresOperator);
		Assert.NotNull(interfaceResult.Diagnostics);
		Assert.Equal(4, interfaceResult.Diagnostics!.Count);
		Assert.Single(run.Tree);

		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_ADMIN_DOWN, show.Stdout);
	}

	/// <summary>A Linux interface with no allow pattern in the request is not remediated (the Linux profile requires an explicit allow): skipped by policy, no bounce, and the device is untouched.</summary>
	[Fact]
	public async Task RunAsync_LinuxInterfaceWithoutAllowPattern_SkipsByPolicyWithoutBounce()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.NO_ALLOW_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		PortDownRun run = await RunAsync(lab, FastInput(lab, interfaceName), cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, interfaceResult.Outcome);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.Null(interfaceResult.PlannedCommands);
		Assert.NotNull(interfaceResult.Diagnostics);
		Assert.Single(run.Tree);
		await AssertLeftAsAFaultAsync(lab, interfaceName, cancellationToken);
	}

	/// <summary>A deny pattern wins over an allow pattern that also matches: the interface is skipped by policy, no bounce, and the device is untouched.</summary>
	[Fact]
	public async Task RunAsync_InterfaceMatchingADenyPattern_SkipsByPolicyEvenWhenAllowed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.DENY_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		PortDownRun run = await RunAsync(lab, FastInput(lab, interfaceName) with { AllowPatterns = [@"^eth\d+$"], DenyPatterns = [$"^{interfaceName}$"] }, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, interfaceResult.Outcome);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.Null(interfaceResult.PlannedCommands);
		Assert.Single(run.Tree);
		await AssertLeftAsAFaultAsync(lab, interfaceName, cancellationToken);
	}

	/// <summary>A dry run plans the bounce (the exact commands) without waiting out the hold-down, sending a push or touching the device.</summary>
	[Fact]
	public async Task RunAsync_DryRun_PlansTheBounceWithoutTouchingTheDeviceOrWaiting()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.PLANNED_INTERFACE;

		await BreakFromPeerAsync(lab, interfaceName, cancellationToken);

		// A ten-minute hold-down would stall the run if a dry run waited it out.
		PortDownInputV2 input = FastInput(lab, interfaceName) with { DryRun = true, AllowPatterns = [$"^{interfaceName}$"], HoldDown = TimeSpan.FromMinutes(10) };
		PortDownRun run = await RunAsync(lab, input, cancellationToken);

		PortDownInterfaceResultV2 interfaceResult = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, interfaceResult.InitialState);
		Assert.Equal(PortDownOutcome.Planned, interfaceResult.Outcome);
		Assert.Equal(PortState.OperDown, interfaceResult.FinalState);
		Assert.Equal(0, interfaceResult.BounceAttempts);
		Assert.Equal([$"ip link set dev {interfaceName} down", $"ip link set dev {interfaceName} up"], interfaceResult.PlannedCommands);
		Assert.NotNull(interfaceResult.Diagnostics);
		Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		Assert.Single(run.Tree);
		await AssertLeftAsAFaultAsync(lab, interfaceName, cancellationToken);
	}

	/// <summary>Several interfaces in one request are read in one batch and each ends with its own outcome, in the order they were named.</summary>
	[Fact]
	public async Task RunAsync_DownAndUpInterfaceInOneRequest_ReportsEachWithItsOwnOutcomeInOrder()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string downInterface = PortDownLab.MULTI_DOWN_INTERFACE;
		const string upInterface = PortDownLab.MULTI_UP_INTERFACE;

		await BreakFromPeerAsync(lab, downInterface, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", upInterface, ClabLabs.INTERFACE_LOWER_UP, _stateTimeout, cancellationToken);

		PortDownRun run = await RunAsync(lab, new PortDownInputV2(ClabLabs.Target(lab, "n1"), [downInterface, upInterface]) { Actions = PortDownActions.Diagnose }, cancellationToken);

		Assert.Equal(2, run.Result.Interfaces.Count);
		PortDownInterfaceResultV2 down = run.Result.Interfaces[0];
		Assert.Equal(downInterface, down.Interface);
		Assert.Equal(PortState.OperDown, down.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, down.Outcome);
		Assert.NotNull(down.Diagnostics);
		Assert.Equal(4, down.Diagnostics!.Count);
		PortDownInterfaceResultV2 up = run.Result.Interfaces[1];
		Assert.Equal(upInterface, up.Interface);
		Assert.Equal(PortState.Up, up.InitialState);
		Assert.Equal(PortDownOutcome.AlreadyUp, up.Outcome);
		Assert.Null(up.Diagnostics);

		// One status batch for both interfaces plus one diagnostic batch for the one that is down.
		Assert.Equal(2, run.History.Scheduled(SEND_BATCH_ACTIVITY));
		Assert.Single(run.Tree);
	}

	/// <summary>
	/// A name that repeats an earlier one is refused by the input validation, which is why the orchestration's <see cref="PortDownOutcome.Duplicate"/> outcome cannot arise on Linux (it needs two different inputs the
	/// device reports under one name, and a Linux device reports no name): the run faults before it contacts the device.
	/// </summary>
	[Fact]
	public async Task RunAsync_RepeatedInterfaceName_IsRefusedByValidationBeforeAnythingIsSent()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = PortDownLab.MULTI_DOWN_INTERFACE;

		NetTillerOptions deviceOptions = ClabLabs.DeviceOptions(lab, "n1", labFixture.Password);
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(deviceOptions, cancellationToken);
		PortDownInputV2 input = new(ClabLabs.Target(lab, "n1"), [interfaceName, PortDownLab.MULTI_UP_INTERFACE, interfaceName]) { Actions = PortDownActions.Diagnose };

		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		(OrchestrationState state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: cancellationToken);

		Assert.Equal(OrchestrationStatus.Failed, state.OrchestrationStatus);
		Assert.Null(result);
		Assert.Contains("repeats the name of an earlier interface", state.Output, StringComparison.Ordinal);
		ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
		Assert.NotNull(history);
		Assert.Equal(0, history!.Scheduled(SEND_BATCH_ACTIVITY));
		Assert.Equal(0, history.Scheduled(DETECT_ACTIVITY));
	}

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

	/// <summary>Reads the serialized result of the first completed activity of one operation.</summary>
	private static string FirstCompletedResult(ClabHistory history, string operation)
	{
		HashSet<int> scheduled = [.. history.Events.Where(entry => entry.Type == ClabHistory.TASK_SCHEDULED && entry.Name?.EndsWith(operation, StringComparison.Ordinal) == true).Select(static entry => entry.EventId)];
		ClabHistory.Entry? completed = history.Events.FirstOrDefault(entry => entry.Type == ClabHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId));
		Assert.NotNull(completed);
		return completed!.Result ?? string.Empty;
	}

	/// <summary>Breaks the link from the peer's side only and waits until <c>n1</c> shows the interface administratively up without carrier, the condition the orchestration must find.</summary>
	private static async Task BreakFromPeerAsync(DeployedContainerLab lab, string interfaceName, CancellationToken cancellationToken)
	{
		await ClabLabs.SetLinkAsync(lab, "n2", interfaceName, up: false, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, "n1", interfaceName, ClabLabs.INTERFACE_NO_CARRIER, _stateTimeout, cancellationToken);
	}

	/// <summary>Asserts that a test that must not touch the device left the interface exactly as the peer-down made it: administratively up, without carrier.</summary>
	private static async Task AssertLeftAsAFaultAsync(DeployedContainerLab lab, string interfaceName, CancellationToken cancellationToken)
	{
		ContainerLabExecResult show = await lab.ExecAsync("n1", $"ip link show {interfaceName}", cancellationToken);
		Assert.Matches(ClabLabs.INTERFACE_NO_CARRIER, show.Stdout);
	}

	/// <summary>
	/// Whether the orchestration is waiting out its stabilization period: both child pushes of the bounce have finished, the last single status read that completed saw the carrier (<c>LOWER_UP</c>), and a timer was created
	/// after it. Only the stabilization wait follows a status read that saw the interface up.
	/// </summary>
	/// <param name="history">The orchestration's history.</param>
	/// <returns><see langword="true"/> when the stabilization wait has started.</returns>
	private static bool StabilizationWaitStarted(ClabHistory history)
	{
		if (history.ChildrenFinished(PUSH_ORCHESTRATION) < 2)
		{
			return false;
		}

		Dictionary<int, string> names = history.Events
			.Where(static entry => entry.Type == ClabHistory.TASK_SCHEDULED && entry.Name is not null)
			.ToDictionary(static entry => entry.EventId, static entry => entry.Name!);
		int lastRead = -1;
		for (int index = 0; index < history.Events.Count; index++)
		{
			ClabHistory.Entry entry = history.Events[index];
			if (entry.Type == ClabHistory.TASK_COMPLETED && names.TryGetValue(entry.TaskScheduledId, out string? name) && name.EndsWith(SEND_ACTIVITY, StringComparison.Ordinal))
			{
				lastRead = index;
			}
		}

		if (lastRead < 0 || history.Events[lastRead].Result?.Contains("LOWER_UP", StringComparison.Ordinal) != true)
		{
			return false;
		}

		return history.Events.Skip(lastRead + 1).Any(static entry => entry.Type == ClabHistory.TIMER_CREATED);
	}

	/// <summary>The input of a test: the Linux target, every timer shortened so nothing waits longer than the scenario needs, and one bounce attempt.</summary>
	private static PortDownInputV2 FastInput(DeployedContainerLab lab, string interfaceName, string node = "n1") =>
		new(ClabLabs.Target(lab, node), [interfaceName])
		{
			Actions = PortDownActions.DiagnoseAndRemediate,
			HoldDown = TimeSpan.Zero,
			BounceDelay = TimeSpan.FromSeconds(1),
			MaxBounceAttempts = 1,
			RecoveryInterval = TimeSpan.FromSeconds(1),
			RecoveryTimeout = TimeSpan.FromSeconds(5),
			StabilizationPeriod = TimeSpan.Zero,
		};

	private async Task<PortDownRun> RunAsync(DeployedContainerLab lab, PortDownInputV2 input, CancellationToken cancellationToken, string node = "n1", Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions deviceOptions = ClabLabs.DeviceOptions(lab, node, labFixture.Password);
		configure?.Invoke(deviceOptions);
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(deviceOptions, cancellationToken);
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		return await FinishAsync(host, instance, cancellationToken);
	}

	/// <summary>Waits for the run to finish (the host scans the run and its children for the worker's credentials), checks it completed with a successful device result and reads its history tree.</summary>
	private async Task<PortDownRun> FinishAsync(NetTillerWorkerHost host, OrchestrationInstance instance, CancellationToken cancellationToken)
	{
		(OrchestrationState state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.DoesNotContain(labFixture.Password, state.Output ?? string.Empty, StringComparison.Ordinal);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		Assert.Null(result.ErrorCode);
		Assert.False(result.Unsupported);

		IReadOnlyList<(OrchestrationState State, ClabHistory History)> tree = await host.GetTreeAsync(instance.InstanceId);
		return new PortDownRun(result, tree[0].History, tree);
	}

	/// <summary>A finished port-down run: the result, the orchestration's own history, and the histories of the whole tree (the run first, then its child pushes).</summary>
	private sealed record PortDownRun(PortDownResultV2 Result, ClabHistory History, IReadOnlyList<(OrchestrationState State, ClabHistory History)> Tree);
}
