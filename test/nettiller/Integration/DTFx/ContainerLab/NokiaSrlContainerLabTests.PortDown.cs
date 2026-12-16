// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class NokiaSrlContainerLabTests
{
	#region Port down

	/// <summary>Verifies diagnose-only against a port whose peer is really down: the router says <c>lower-layer-down</c>, the classifier calls it operationally down, the four real diagnostics all run, and the router is left untouched.</summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesAPeerDownPortAndRunsTheRealDiagnostics()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.DIAGNOSE_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.Diagnose), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port1 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, port1.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, port1.Outcome);
		Assert.Equal(Interface(port), port1.DeviceInterface);
		IReadOnlyList<DeviceCommandResultV2> diagnostics = port1.Diagnostics!;
		Assert.Equal(4, diagnostics.Count);
		Assert.All(diagnostics, static diagnostic => Assert.True(diagnostic.IsSuccess(), $"{diagnostic.Command}: {diagnostic.ErrorCode} {diagnostic.Error}"));
		Assert.Contains("lower-layer-down", diagnostics[0].Output, StringComparison.Ordinal);
		Assert.Matches(@"Down reason\s*:\s*lower-layer-down", diagnostics[1].Output);
		Assert.Contains("oper-state down", diagnostics[2].Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a port that is up, and the management interface, against the real router: <c>ethernet-1/2</c> and <c>mgmt0</c> (the SSH path) are both up, so the orchestration reports <c>AlreadyUp</c> for both,
	/// with remediation requested, and pushes nothing. The management-interface deny list is never consulted, because policy is evaluated only for a port that is operationally down.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAPortThatIsUpAndTheManagementInterface_ReportsAlreadyUpAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(NokiaSrlLab.ALREADY_UP_PORT), "mgmt0"], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		Assert.Equal(2, result.Interfaces.Count);
		Assert.All(result.Interfaces, static item =>
		{
			Assert.Equal(PortState.Up, item.InitialState);
			Assert.Equal(PortDownOutcome.AlreadyUp, item.Outcome);
			Assert.Equal(0, item.BounceAttempts);
		});
		Assert.Equal(Interface(NokiaSrlLab.ALREADY_UP_PORT), result.Interfaces[0].DeviceInterface);
		Assert.Equal("mgmt0", result.Interfaces[1].DeviceInterface);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a port an operator disabled against the real router: the router reports <c>port-admin-disabled</c>, the classifier calls it administratively down, and with remediation requested the orchestration
	/// leaves it alone (<c>SkippedAdminDown</c>, no push), so the port is still disabled afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnAdministrativelyDisabledPort_SkipsItAndLeavesItDisabled()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.ADMIN_DOWN_PORT;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		await DisablePortAsync(host, lab, port, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port3 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.AdminDown, port3.InitialState);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, port3.Outcome);
		Assert.Equal(0, port3.BounceAttempts);
		Assert.NotEmpty(port3.Diagnostics!);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "disable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a port the router does not have against the real device: <c>show interface ethernet-1/99</c> prints two rule lines and nothing between them (no error text), which the profile's NotFound pattern
	/// has to recognise; the same run's multi-interface status read classifies a down port, an up port and the missing one in one session.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAPortTheRouterDoesNotHave_ReportsNotFoundAlongsideTheOthers()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int downPort = NokiaSrlLab.MULTI_DOWN_PORT;
		const int upPort = NokiaSrlLab.MULTI_UP_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(downPort), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, downPort, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, _) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(downPort), Interface(upPort), "ethernet-1/99"], PortDownActions.Diagnose), cancellationToken);

		// Assert
		Assert.Equal(3, result.Interfaces.Count);
		Assert.Equal((PortState.OperDown, PortDownOutcome.Diagnosed), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
		PortDownInterfaceResultV2 missing = result.Interfaces[2];
		Assert.Equal(PortState.NotFound, missing.InitialState);
		Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
		Assert.Null(missing.Diagnostics);
	}

	/// <summary>Verifies the dry run against a port whose peer is really down: the orchestration plans the real bounce (<c>set / interface ... admin-state disable</c> then <c>enable</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.PLANNED_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, planned.InitialState);
		Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
		Assert.Equal([$"set / interface {Interface(port)} admin-state disable", $"set / interface {Interface(port)} admin-state enable"], planned.PlannedCommands);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>Verifies the policy against a port whose peer is really down: a deny pattern naming the port stops the remediation (<c>SkippedByPolicy</c>), nothing is pushed, and the port stays administratively enabled.</summary>
	[Fact]
	public async Task PortDown_WithADenyPatternForAPeerDownPort_SkipsByPolicyWithoutPushing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.POLICY_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { DenyPatterns = [$"^{Regex.Escape(Interface(port))}$"] };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		Assert.Equal(0, blocked.BounceAttempts);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a REAL recovery: the peer's end of the link is down, the orchestration shuts the port down administratively (a committed <c>set</c>) and, while it waits out the bounce delay, the peer comes back; the
	/// no-shutdown that follows brings the port up with carrier and the orchestration reports <c>Restored</c>. The peer is brought up by an event (the shutdown push finishing in the orchestration's history), not a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerComesBackDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.RESTORED_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(6) };

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		_ = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
			TimeSpan.FromSeconds(150),
			"the shutdown push to finish",
			cancellationToken);
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: true, cancellationToken);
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
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "up", TimeSpan.FromSeconds(10), cancellationToken);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the peer stays down, so after the real shutdown and no-shutdown pushes the port is still operationally down and the orchestration reports
	/// <c>StillDown</c> after one attempt. The port is left administratively enabled, not shut down.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerStaysDown_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.STILL_DOWN_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { RecoveryTimeout = TimeSpan.FromSeconds(12) };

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
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(10), cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", TimeSpan.FromSeconds(10), cancellationToken);
	}

	#endregion
}
