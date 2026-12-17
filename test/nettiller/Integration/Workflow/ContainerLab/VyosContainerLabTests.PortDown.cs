// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class VyosContainerLabTests
{
	/// <summary>The peer is down: the real <c>show interfaces ethernet</c> of a veth without carrier is read as operationally down, diagnosed with the catalog's four commands, and nothing on the device changes.</summary>
	[Fact]
	public async Task PortDown_RealVyos_Diagnosed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.DIAGNOSE_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);
			ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName]) { Actions = PortDownActions.Diagnose };

			(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Diagnosed, port.Outcome);
			Assert.NotNull(port.Diagnostics);
			foreach (DeviceCommandResultV2 diagnostic in port.Diagnostics!)
			{
				Note($"Diagnostic `{diagnostic.Command}` (error={diagnostic.ErrorCode ?? "none"}): {(diagnostic.Output ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");
			}

			Assert.Equal(4, port.Diagnostics.Count);

			// Diagnosis changes nothing.
			ConfigSnapshot after = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
			Assert.Equal(before.Sha256, after.Sha256);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
		}
	}

	/// <summary>
	/// The type is not given and the domain has none: the workflow autodetects it on the real device (the <c>vyos</c> signature), uses the VyOS port profile, and the result says the type was detected.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_AutodetectsTheDriver()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.DIAGNOSE_INTERFACE;

		NetTillerOptions options = VyosNode.LabOptions(lab);
		options.DeviceType = null;
		NetTillerDomain domain = new(null, options) { ScannedSecrets = [] };
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
		PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, deviceType: null, ClabLabs.VYOS_SSH_PORT), [interfaceName]) { Actions = PortDownActions.Diagnose };

		(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		Assert.Equal(ClabLabs.VYOS_DEVICE_TYPE, result.DeviceType);
		Assert.True(result.DeviceTypeDetected);
		PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
		Assert.Equal(PortDownOutcome.AlreadyUp, port.Outcome);
		Assert.Equal(PortState.Up, port.InitialState);
	}

	/// <summary>
	/// An interface the router does not have: VyOS answers <c>show interfaces ethernet eth9</c> with NOTHING (no <c>does not exist</c>), so the state is unknown, not "not found" as the catalog expects. With remediation the
	/// workflow cannot verify anything and reports <see cref="PortDownOutcome.Unverifiable"/>; it changes nothing.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_MissingInterface_IsUnverifiable()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.MISSING_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
		NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
		PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
		{
			Actions = PortDownActions.DiagnoseAndRemediate,
			AllowPatterns = [$"^{interfaceName}$"],
		};

		(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
		Note($"Missing interface: initial={port.InitialState} outcome={port.Outcome}");
		Assert.Equal(PortState.Unknown, port.InitialState);
		Assert.Equal(PortDownOutcome.Unverifiable, port.Outcome);
		Assert.Equal(0, port.BounceAttempts);
		Assert.Equal(before.Sha256, (await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken)).Sha256);
	}

	/// <summary>
	/// Remediation against a peer that stays down: the real shutdown and no-shutdown commits (<c>set/delete interfaces ethernet ethN disable</c>, committed and saved) run on the veth, the interface is administratively up
	/// again afterwards, and the workflow correctly reports <see cref="PortDownOutcome.StillDown"/>.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_StillDown_WhenThePeerStaysDown()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.STILL_DOWN_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
			{
				Actions = PortDownActions.DiagnoseAndRemediate,
				AllowPatterns = [$"^{interfaceName}$"],
				HoldDown = TimeSpan.Zero,
				BounceDelay = TimeSpan.FromSeconds(1),
				MaxBounceAttempts = 1,
				RecoveryInterval = TimeSpan.FromSeconds(3),
				RecoveryTimeout = TimeSpan.FromSeconds(10),
				StabilizationPeriod = TimeSpan.Zero,
			};

			Stopwatch stopwatch = Stopwatch.StartNew();
			(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);
			Note($"PortDown remediation (StillDown) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.StillDown, port.Outcome);
			Assert.Equal(1, port.BounceAttempts);

			// The bounce ended with the interface enabled again (no "disable" left), still without carrier because the peer is down.
			string running = await node.ReadRunningCommandsAsync(cancellationToken);
			Assert.DoesNotContain($"interfaces ethernet {interfaceName} disable", running, StringComparison.Ordinal);
			string show = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);
			Assert.Matches(ClabLabs.INTERFACE_ADMIN_UP, show);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
			await node.RestoreAsync(save: true, $"delete interfaces ethernet {interfaceName}");
		}
	}

	/// <summary>
	/// Remediation while the peer comes back during recovery: the workflow bounces the port with real commits, the peer is brought up after the bounce, and the next status read finds the carrier:
	/// <see cref="PortDownOutcome.Restored"/>.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_Restored_WhenThePeerComesBackDuringRecovery()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.RESTORED_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
			{
				Actions = PortDownActions.DiagnoseAndRemediate,
				AllowPatterns = [$"^{interfaceName}$"],
				HoldDown = TimeSpan.Zero,
				BounceDelay = TimeSpan.FromSeconds(1),
				MaxBounceAttempts = 1,
				RecoveryInterval = TimeSpan.FromSeconds(3),
				RecoveryTimeout = TimeSpan.FromSeconds(120),
				StabilizationPeriod = TimeSpan.Zero,
			};

			Stopwatch stopwatch = Stopwatch.StartNew();
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input);

			// Both child pushes (shutdown, then no-shutdown) have finished: the workflow is now polling the port. The peer comes back.
			_ = await host.WaitForHistoryAsync(
				instance.InstanceId,
				static history => history.ChildrenFinished(NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME) >= 2,
				_patient,
				"the shutdown and no-shutdown pushes to finish",
				cancellationToken);
			Note($"Both pushes finished after {stopwatch.Elapsed.TotalSeconds:F1} s; bringing the peer up.");
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, cancellationToken);

			(WorkflowSnapshot state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, _patient, cancellationToken);
			Note($"PortDown remediation (Restored) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Restored, port.Outcome);
			Assert.Equal(PortState.Up, port.FinalState);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_LOWER_UP, cancellationToken: cancellationToken);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
			await node.RestoreAsync(save: true, $"delete interfaces ethernet {interfaceName}");
		}
	}
}
