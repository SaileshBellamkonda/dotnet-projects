// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class MikroTikContainerLabTests
{
	#region Port down

	/// <summary>
	/// Verifies a running bridge, the loopback and an interface the router does not have in one status read: the bridge and <c>lo</c> run, so the orchestration reports <c>AlreadyUp</c> for both with remediation requested and pushes
	/// nothing; the name RouterOS has no interface for prints nothing at all, which the profile reads as <c>NotFound</c>.
	/// </summary>
	[Fact]
	public async Task PortDown_WithARunningBridgeTheLoopbackAndAMissingInterface_ClassifiesEachAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.UP_BRIDGE;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge}"], token);
					_ = await MikroTikNode.WaitForFlagsAsync(session, bridge, "R", _settles, token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [bridge, "lo", MikroTikLab.MISSING_INTERFACE], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);

			// Assert
			Assert.Equal(3, result.Interfaces.Count);
			Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
			Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
			PortDownInterfaceResultV2 missing = result.Interfaces[2];
			Assert.Equal(PortState.NotFound, missing.InitialState);
			Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
			Assert.Null(missing.Diagnostics);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal("R", flags);
		}
		finally
		{
			NoteLogins("PortDown (up, loopback, missing)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	/// <summary>
	/// Verifies a bridge an operator disabled against the real router: RouterOS flags it <c>X</c>, the classifier calls it administratively down, and with remediation requested the orchestration leaves it alone
	/// (<c>SkippedAdminDown</c>, no push, the diagnostics read), so the bridge is still disabled afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADisabledBridge_SkipsItAndLeavesItDisabled()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.ADMIN_DOWN_BRIDGE;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge} disabled=yes"], token);
					_ = await MikroTikNode.WaitForFlagsAsync(session, bridge, "X", _settles, token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [bridge], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.AdminDown, port.InitialState);
			Assert.Equal(PortDownOutcome.SkippedAdminDown, port.Outcome);
			Assert.Equal(0, port.BounceAttempts);
			Assert.Equal(2, port.Diagnostics!.Count);
			Assert.All(port.Diagnostics, static diagnostic => Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}"));
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal("X", flags);
		}
		finally
		{
			NoteLogins("PortDown (disabled bridge)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	/// <summary>
	/// Verifies the built-in deny list on a REAL operationally down interface. The loopback <c>lo</c> runs, so it never reaches the policy; this test creates an EoIP tunnel named <c>tunnel7</c>, which is enabled and never runs, and whose
	/// name is a tunnel interface of the deny list. The orchestration classifies it as operationally down, reads the diagnostics, reports <c>SkippedByPolicy</c> and pushes nothing, with no deny pattern in the request.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADownTunnelNamedLikeATunnelInterface_IsSkippedByTheBuiltInDenyList()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.PROTECTED_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.PROTECTED_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, blocked.InitialState);
			Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
			Assert.Equal(0, blocked.BounceAttempts);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (protected tunnel)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies diagnose-only against a tunnel that is enabled and never runs: the status line has neither the <c>R</c> nor the <c>X</c> flag, the classifier calls it operationally down, the two diagnostic commands run and print the
	/// interface, and nothing on the router changes (the tunnel is still enabled and not running).
	/// </summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesATunnelThatDoesNotRunAndRunsTheRealDiagnostics()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.DIAGNOSE_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.DIAGNOSE_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.Diagnose), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Diagnosed, port.Outcome);
			Assert.Equal(2, port.Diagnostics!.Count);
			Assert.All(port.Diagnostics, diagnostic =>
			{
				Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}");
				Assert.Contains(tunnel, diagnostic.Output, StringComparison.Ordinal);
			});
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (diagnose only)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>Verifies the dry run against a tunnel that does not run: the orchestration plans the real bounce (<c>/interface disable</c>, then <c>/interface enable</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.PLANNED_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.PLANNED_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, planned.InitialState);
			Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
			Assert.Equal([$"/interface disable {tunnel}", $"/interface enable {tunnel}"], planned.PlannedCommands);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (dry run)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the tunnel never runs, so after the real <c>/interface disable</c> and <c>/interface enable</c> pushes it is still not running and the orchestration reports
	/// <c>StillDown</c> after the one attempt it was given. The tunnel is left enabled (no <c>X</c> flag), not disabled.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenTheTunnelNeverRuns_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.STILL_DOWN_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.STILL_DOWN_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate) with { RecoveryInterval = TimeSpan.FromSeconds(10), RecoveryTimeout = TimeSpan.FromSeconds(30) }, token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);
			Note($"PortDown remediation (StillDown) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.True(port.Outcome == PortDownOutcome.StillDown, $"{port.Outcome} {port.ErrorCode}: {port.Error}");
			Assert.Equal(1, port.BounceAttempts);
			Assert.Equal(PortState.OperDown, port.FinalState);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Equal(2, history.ChildInstanceIds.Count);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (still down)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies a REAL recovery: a VLAN on a disabled bridge does not run, the orchestration disables it (the shutdown push) and, while it waits out the bounce delay, a second client enables the bridge; the
	/// <c>/interface enable</c> that follows brings the VLAN up, now that its bridge runs, and the orchestration reports <c>Restored</c>. The bridge is enabled on a session opened before the orchestration started, as soon as the shutdown push has
	/// finished in the orchestration's history (the VLAN shows <c>X</c> by then), not after a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenTheBridgeOfTheVlanIsEnabledDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.RESTORED_BRIDGE;
		const string vlan = MikroTikLab.RESTORED_VLAN;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [vlan], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(10), RecoveryTimeout = TimeSpan.FromSeconds(120) };

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			(OrchestrationState state, PortDownResultV2? result, string? before, string? during, string? vlanAfter, string? bridgeAfter) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge} disabled=yes", $"/interface vlan add name={vlan} vlan-id=10 interface={bridge}"], token);
					string? flagsBefore = await MikroTikNode.WaitForFlagsAsync(session, vlan, string.Empty, _settles, token);
					OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

					// The shutdown push has finished and verified the VLAN as disabled: the bridge comes up on the session that was open all along.
					_ = await host.WaitForHistoryAsync(
						instance.InstanceId,
						static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
						TimeSpan.FromMinutes(3),
						"the shutdown push to finish",
						token);
					string? flagsDuring = await MikroTikNode.FlagsAsync(session, vlan, token);
					await MikroTikNode.SendAsync(session, [$"/interface enable {bridge}"], token);
					Note($"The bridge was enabled {stopwatch.Elapsed.TotalSeconds:F1} s after the start.");

					(OrchestrationState finished, PortDownResultV2? run) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: token);
					return (finished, run, flagsBefore, flagsDuring, await MikroTikNode.FlagsAsync(session, vlan, token), await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);
			Note($"PortDown remediation (Restored) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.ErrorCode}: {result.Error}");
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(string.Empty, before);
			Assert.Equal("X", during);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.True(port.Outcome == PortDownOutcome.Restored, $"{port.Outcome} {port.ErrorCode}: {port.Error}");
			Assert.Equal(1, port.BounceAttempts);
			Assert.Equal(PortState.Up, port.FinalState);
			Assert.Equal("R", vlanAfter);
			Assert.Equal("R", bridgeAfter);
		}
		finally
		{
			NoteLogins("PortDown (restored)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveVlan(vlan), MikroTikNode.RemoveBridge(bridge));
		}
	}

	#endregion
}
