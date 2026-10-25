// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration on the real in-process engine for the <c>frr</c> platform, with the device answering the status command with the text a
/// real <c>vtysh</c> printed (see <see cref="FrrVtyshCaptures"/>): the whole path from the catalog profile through the classifier, the policy and the
/// bounce commands.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownFrrOrchestrationTests
{
	private static DeviceTargetV2 FrrTarget() => new("r1", "r1", DeviceType: "frr");

	private static PortDownInputV2 InputOf(string interfaceName, PortDownActions actions = PortDownActions.DiagnoseAndRemediate) => new(FrrTarget(), [interfaceName])
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(200),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies a bounce of a port whose peer is gone: the captured "is up, line protocol is down" text is operationally down (so remediation runs, not the
	/// admin-down skip), the two child pushes send <c>interface eth1</c> with <c>shutdown</c> and then <c>no shutdown</c>, and the captured admin-down and up texts
	/// that follow end as Restored.
	/// </summary>
	[Fact]
	public async Task PortDown_FrrPeerDown_BounceSendsShutdownThenNoShutdownAndRestores()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		string status = FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN;
		List<string> pushed = [];
		device.OnCommand = (_, _) => status;
		device.OnSendConfig = (_, lines) =>
		{
			pushed.Add(string.Join(" / ", lines));
			if (lines.Contains("shutdown"))
			{
				status = FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN;
			}
			else if (lines.Contains("no shutdown"))
			{
				status = FrrVtyshCaptures.SHOW_INTERFACE_UP_AFTER_NO_SHUTDOWN;
			}

			return new DeviceConfigResultV2(Applied: true);
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Restored, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.Equal(PortState.Up, entry.FinalState);
		Assert.Equal(["interface eth1 / shutdown", "interface eth1 / no shutdown"], pushed);
	}

	/// <summary>Verifies that diagnosis alone on a port without carrier reports the evidence (the status text) and changes nothing.</summary>
	[Fact]
	public async Task PortDown_FrrPeerDownDiagnoseOnly_CollectsTheStatusTextAndChangesNothing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1", PortDownActions.Diagnose));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Diagnosed, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.NotNull(entry.Diagnostics);
		Assert.NotEmpty(entry.Diagnostics!);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a port an operator shut down ("Interface eth1 is down") is never bounced.</summary>
	[Fact]
	public async Task PortDown_FrrAdminDown_SkipsRemediation()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a healthy port ends as AlreadyUp and a missing one as NotFound, from the captured texts.</summary>
	[Theory]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_UP, PortDownOutcome.AlreadyUp)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_MISSING, PortDownOutcome.NotFound)]
	public async Task PortDown_FrrUpOrMissing_EndsAlreadyUpOrNotFound(string status, PortDownOutcome expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => status;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth9"));

		// Assert
		Assert.Equal(expected, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that eth0, the management interface that carries the SSH session of a containerlab node, is not bounced even when it looks down.</summary>
	[Fact]
	public async Task PortDown_FrrManagementInterface_IsSkippedByPolicyAndNothingIsSent()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN.Replace("eth1", "eth0", StringComparison.Ordinal);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth0"));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}
}
