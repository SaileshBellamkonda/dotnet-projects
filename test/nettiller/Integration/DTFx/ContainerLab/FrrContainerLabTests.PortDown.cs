// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class FrrContainerLabTests
{
	#region Port down

	/// <summary>Verifies diagnose-only against a port whose peer is really down: FRR says <c>line protocol is down</c> with the <c>UP</c> flag, the classifier calls it operationally down, the diagnostic runs, and the router is left untouched.</summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesAPeerDownPortAndRunsTheRealDiagnostic()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.DIAGNOSE_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.Diagnose), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port1 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, port1.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, port1.Outcome);
		Assert.Equal(Port(port), port1.DeviceInterface);
		DeviceCommandResultV2 diagnostic = Assert.Single(port1.Diagnostics!);
		Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}");
		Assert.Contains("line protocol is down", diagnostic.Output, StringComparison.Ordinal);
		Assert.Contains("flags: <UP,BROADCAST,MULTICAST>", diagnostic.Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies a port that is up, a port the router does not have and the management interface against the real router in one status read: <c>eth2</c> and <c>eth0</c> (the SSH path) are up, so the orchestration
	/// reports <c>AlreadyUp</c> for both with remediation requested and pushes nothing (the management-interface deny list is never consulted, because policy is evaluated only for a port that is operationally down);
	/// <c>eth9</c> answers <c>% Can't find interface eth9</c> and is <c>NotFound</c>.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnUpPortTheManagementInterfaceAndAMissingPort_ClassifiesEachAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(
			host, PortDownInput(Target(lab), [Port(FrrLab.STEADY_PORT), "eth0", FrrLab.MISSING_INTERFACE], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		Assert.Equal(3, result.Interfaces.Count);
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
		Assert.Equal("eth0", result.Interfaces[1].DeviceInterface);
		PortDownInterfaceResultV2 missing = result.Interfaces[2];
		Assert.Equal(PortState.NotFound, missing.InitialState);
		Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
		Assert.Null(missing.Diagnostics);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a port an operator shut down against the real router: FRR reports <c>Interface ethN is down</c> with <c>Shutdown config is Enabled by CLI</c> (and never the word "administratively"), the
	/// classifier calls it administratively down, and with remediation requested the orchestration leaves it alone (<c>SkippedAdminDown</c>, no push), so the port is still shut down afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnAdministrativelyShutDownPort_SkipsItAndLeavesItShutDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.ADMIN_DOWN_PORT;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		await ShutDownPortAsync(host, lab, port, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port3 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.AdminDown, port3.InitialState);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, port3.Outcome);
		Assert.Equal(0, port3.BounceAttempts);
		Assert.Contains($"Interface {Port(port)} is down", Assert.Single(port3.Diagnostics!).Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), $@"^Interface {Port(port)} is down$", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>Verifies the dry run against a port whose peer is really down: the orchestration plans the real bounce (<c>interface ethN</c> + <c>shutdown</c>, then <c>interface ethN</c> + <c>no shutdown</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.PLANNED_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, planned.InitialState);
		Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
		Assert.Equal([$"interface {Port(port)}", "shutdown", $"interface {Port(port)}", "no shutdown"], planned.PlannedCommands);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>Verifies the policy against a port whose peer is really down: a deny pattern naming the port stops the remediation (<c>SkippedByPolicy</c>), nothing is pushed, and the port is not shut down.</summary>
	[Fact]
	public async Task PortDown_WithADenyPatternForAPeerDownPort_SkipsByPolicyWithoutPushing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.POLICY_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { DenyPatterns = [$"^{Port(port)}$"] };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		Assert.Equal(0, blocked.BounceAttempts);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the profile's management-interface deny list on a REAL operationally down interface. <c>eth0</c> itself cannot be down (it carries the SSH session), so the test creates a veth pair named
	/// <c>eth0.7</c> / <c>nt-m7</c> inside the node and leaves the far end down: the router reports <c>eth0.7</c> as <c>line protocol is down</c> (OperDown), its name matches the profile's management pattern
	/// <c>^eth0(\.\d+)?$</c>, and the orchestration reports <c>SkippedByPolicy</c> and pushes nothing, with no deny pattern in the request.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADownInterfaceNamedLikeTheManagementInterface_IsSkippedByTheProfilesDenyList()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string name = "eth0.7";
		ContainerLabExecResult created = await lab.ExecAsync(FrrLab.FRR_NODE, $"ip link add {name} type veth peer name nt-m7", cancellationToken);
		Assert.True(created.ExitCode == 0, $"ip link add: {created.Stdout}{created.Stderr}");
		ContainerLabExecResult up = await lab.ExecAsync(FrrLab.FRR_NODE, $"ip link set {name} up", cancellationToken);
		Assert.True(up.ExitCode == 0, $"ip link set: {up.Stdout}{up.Stderr}");
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, name, @"^Interface \S+ is up, line protocol is down$", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [name], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(name, blocked.DeviceInterface);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a REAL recovery: the peer's end of the link is down, the orchestration shuts the port down (a configured <c>shutdown</c>) and, while it waits out the bounce delay, the peer comes back; the
	/// <c>no shutdown</c> that follows brings the port up with carrier and the orchestration reports <c>Restored</c>. The peer is brought up by an event (the shutdown push finishing in the orchestration's history), not a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerComesBackDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.RESTORED_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(5) };

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		_ = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
			TimeSpan.FromSeconds(60),
			"the shutdown push to finish",
			cancellationToken);
		await ClabLabs.SetLinkAsync(lab, FrrLab.PEER_NODE, Port(port), up: true, cancellationToken);
		(OrchestrationState state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.ErrorCode}: {result.Error}");
		PortDownInterfaceResultV2 restored = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, restored.InitialState);
		Assert.True(restored.Outcome == PortDownOutcome.Restored, $"{restored.Outcome} {restored.ErrorCode}: {restored.Error}");
		Assert.Equal(1, restored.BounceAttempts);
		Assert.Equal(PortState.Up, restored.FinalState);
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), $@"^Interface {Port(port)} is up, line protocol is up$", TimeSpan.FromSeconds(10), cancellationToken);
		Assert.Contains("Shutdown config is Disabled by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the peer stays down, so after the real shutdown and no-shutdown pushes the port is still operationally down and the orchestration reports
	/// <c>StillDown</c> after one attempt. The port is left administratively enabled (<c>no shutdown</c>), not shut down.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerStaysDown_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STILL_DOWN_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { RecoveryTimeout = TimeSpan.FromSeconds(5) };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 stillDown = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, stillDown.InitialState);
		Assert.True(stillDown.Outcome == PortDownOutcome.StillDown, $"{stillDown.Outcome} {stillDown.ErrorCode}: {stillDown.Error}");
		Assert.Equal(1, stillDown.BounceAttempts);
		Assert.Equal(PortState.OperDown, stillDown.FinalState);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Equal(2, history.ChildInstanceIds.Count);
		string after = await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken);
		Assert.Matches($@"(?m)^Interface {Port(port)} is up, line protocol is down$", after);
		Assert.Contains("Shutdown config is Disabled by CLI", after, StringComparison.Ordinal);
	}

	#endregion
}
