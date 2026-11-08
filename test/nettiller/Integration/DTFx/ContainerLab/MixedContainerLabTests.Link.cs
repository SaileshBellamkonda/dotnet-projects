// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content>Cross-vendor link cause and effect, driven by the test-only parent <see cref="LinkFaultOrchestration"/>.</content>
public sealed partial class MixedContainerLabTests
{
	private const string PUSH_ORCHESTRATION = "NetTiller/Config/Push";

	private static readonly TimeSpan _linkDeadline = TimeSpan.FromSeconds(420);

	private static readonly TimeSpan _fixPushTimeout = TimeSpan.FromSeconds(240);

	#region The carrier effect of one vendor's port on another's

	/// <summary>
	/// FRR to Linux. FRR's <c>interface eth2 / shutdown</c>, pushed by NetTiller, takes the carrier away from the Linux host <c>h2</c> on the other end of <c>LINK3</c> (<c>NO-CARRIER</c>); <c>Port/Down</c> on <c>h2</c>
	/// sees an operationally down port and bounces it (<c>ip link set dev eth1 down</c>, a 20 s delay, <c>up</c>); FRR comes back during that delay, once the test has seen the shutdown push of <c>h2</c> finish, and
	/// the run ends <c>Restored</c> after one bounce.
	/// </summary>
	[Fact]
	public async Task LinkFault_FrrShutsAPort_LinuxHostLosesCarrierAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK3", causeNode: MixedLab.FRR, effectNode: MixedLab.H2, TestContext.Current.CancellationToken);
	}

	/// <summary>Linux to FRR. <c>ip link set dev eth1 down</c> on the Linux host <c>h2</c>, pushed by NetTiller, takes the line protocol away from FRR's <c>eth2</c>; <c>Port/Down</c> on FRR bounces it and ends <c>Restored</c>.</summary>
	[Fact]
	public async Task LinkFault_LinuxHostDownsItsInterface_FrrLosesLineProtocolAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK3", causeNode: MixedLab.H2, effectNode: MixedLab.FRR, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// SR Linux to FRR. An administrative disable of <c>ethernet-1/2</c> on SR Linux (a committed private-candidate <c>set</c>) takes the line protocol away from FRR's <c>eth1</c>, which <c>Port/Down</c> bounces
	/// (<c>shutdown</c>, a 20 s delay, <c>no shutdown</c>) until SR Linux is enabled again: <c>Restored</c>.
	/// </summary>
	[Fact]
	public async Task LinkFault_SrlDisablesAPort_FrrLosesLineProtocolAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK2", causeNode: MixedLab.SRL, effectNode: MixedLab.FRR, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// FRR to SR Linux. FRR's <c>shutdown</c> of <c>eth1</c> leaves SR Linux's <c>ethernet-1/2</c> enabled but down with the reason <c>lower-layer-down</c>; <c>Port/Down</c> on SR Linux classifies it as
	/// operationally down and bounces it (<c>set / interface ethernet-1/2 admin-state disable</c>, a 20 s delay, <c>enable</c>, each committed): <c>Restored</c>.
	/// </summary>
	[Fact]
	public async Task LinkFault_FrrShutsAPort_SrlLosesCarrierAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK2", causeNode: MixedLab.FRR, effectNode: MixedLab.SRL, TestContext.Current.CancellationToken);
	}

	/// <summary>SR Linux to Linux. An administrative disable of <c>ethernet-1/1</c> on SR Linux takes the carrier away from the Linux host <c>h1</c> on the other end of <c>LINK1</c>; <c>Port/Down</c> on <c>h1</c> bounces it and ends <c>Restored</c>.</summary>
	[Fact]
	public async Task LinkFault_SrlDisablesAPort_LinuxHostLosesCarrierAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK1", causeNode: MixedLab.SRL, effectNode: MixedLab.H1, TestContext.Current.CancellationToken);
	}

	/// <summary>Linux to SR Linux. <c>ip link set dev eth1 down</c> on the Linux host <c>h1</c> leaves SR Linux's <c>ethernet-1/1</c> down with <c>lower-layer-down</c>; <c>Port/Down</c> on SR Linux bounces it and ends <c>Restored</c>.</summary>
	[Fact]
	public async Task LinkFault_LinuxHostDownsItsInterface_SrlLosesCarrierAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultRestoredAsync(lab, "LINK1", causeNode: MixedLab.H1, effectNode: MixedLab.SRL, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// VyOS to FRR (needs the VyOS image). <c>set interfaces ethernet eth1 disable</c> on VyOS, committed by NetTiller, takes the line protocol away from FRR's <c>eth3</c>; <c>Port/Down</c> on FRR bounces it and ends
	/// <c>Restored</c> once VyOS is enabled again (<c>delete interfaces ethernet eth1 disable</c>). VyOS is the cause, not the bouncing device: a NetTiller session on VyOS costs 6 to 10 s, so the bounce is left to FRR.
	/// </summary>
	[Fact]
	public async Task LinkFault_VyosDisablesAPort_FrrLosesLineProtocolAndPortDownRestoresIt()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		labFixture.RequireVyos();
		await AssertLinkFaultRestoredAsync(lab, "LINK4", causeNode: MixedLab.VYOS, effectNode: MixedLab.FRR, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// The <c>StillDown</c> case, FRR to Linux. FRR's port stays shut down, so the bounce of <c>h2</c>'s own interface cannot bring the link back: after one real bounce (<c>down</c>, <c>up</c>) the run ends
	/// <c>StillDown</c> with <c>h2</c>'s interface administratively UP but without carrier (the bounce leaves it enabled) and nothing else touched. The test then enables FRR's port itself and the carrier comes back.
	/// </summary>
	[Fact]
	public async Task LinkFault_WhenFrrStaysShut_LinuxHostBounceEndsStillDown()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultStillDownAsync(lab, "LINK3", causeNode: MixedLab.FRR, effectNode: MixedLab.H2, TestContext.Current.CancellationToken);
	}

	/// <summary>The <c>StillDown</c> case, SR Linux to FRR. SR Linux's <c>ethernet-1/2</c> stays disabled, so FRR's bounce of <c>eth1</c> cannot help: <c>StillDown</c> after one bounce, FRR's port left enabled.</summary>
	[Fact]
	public async Task LinkFault_WhenSrlStaysDisabled_FrrBounceEndsStillDown()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await AssertLinkFaultStillDownAsync(lab, "LINK2", causeNode: MixedLab.SRL, effectNode: MixedLab.FRR, TestContext.Current.CancellationToken);
	}

	#endregion

	/// <summary>One finished <see cref="LinkFaultOrchestration"/> run: its instance id, its result and final state, the histories of the parent and of the diagnose-and-remediate child, and how long the run took.</summary>
	private sealed record LinkFaultRun(string InstanceId, LinkFaultResult Result, OrchestrationState State, ClabHistory Parent, ClabHistory Fix, TimeSpan Elapsed);

	/// <summary>
	/// Runs the parent against one link and checks that the lab is exactly as it was before: both ports administratively enabled with carrier, and the configuration of both nodes byte-identical to the snapshot
	/// taken before the run. The cause is enabled again by the test (with the vendor's own tool) when the run leaves it disabled or a failed run left it so.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="link">The link the fault is on.</param>
	/// <param name="causeNode">The node whose port is disabled.</param>
	/// <param name="effectNode">The node on the other end.</param>
	/// <param name="restoreCause"><see langword="true"/> to let the cause come back during the bounce; <see langword="false"/> to leave it disabled for the whole run.</param>
	/// <param name="host">A worker host that has <see cref="LinkFaultOrchestration"/> registered, or <see langword="null"/> to start (and dispose) one for the run.</param>
	/// <param name="whileDown">An action to run, with the host, when the link is provably down on both ends (the effect has shut its port, the cause is disabled), before the cause is allowed to come back; <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A token that abandons the run.</param>
	/// <returns>The finished run.</returns>
	private async Task<LinkFaultRun> ExerciseLinkAsync(
		DeployedContainerLab lab,
		string link,
		string causeNode,
		string effectNode,
		bool restoreCause,
		NetTillerWorkerHost? host,
		Func<NetTillerWorkerHost, CancellationToken, Task>? whileDown,
		CancellationToken cancellationToken)
	{
		MixedPort cause = MixedLinks.End(labFixture, link, causeNode);
		MixedPort effect = MixedLinks.End(labFixture, link, effectNode);
		await MixedAddressing.WaitPortUpAsync(lab, cause, cancellationToken);
		await MixedAddressing.WaitPortUpAsync(lab, effect, cancellationToken);
		Assert.True(await MixedLinks.IsAdminEnabledAsync(lab, cause, cancellationToken), $"{cause.Endpoint} is administratively disabled before the test started.");
		Assert.True(await MixedLinks.IsAdminEnabledAsync(lab, effect, cancellationToken), $"{effect.Endpoint} is administratively disabled before the test started.");
		string causeBefore = await MixedLinks.SnapshotAsync(lab, cause.Node, cancellationToken);
		string effectBefore = await MixedLinks.SnapshotAsync(lab, effect.Node, cancellationToken);

		await using NetTillerWorkerHost? owned = host is null ? await labFixture.StartHostAsync(lab, extraOrchestrations: [typeof(LinkFaultOrchestration)], cancellationToken: cancellationToken) : null;
		NetTillerWorkerHost active = host ?? owned!;
		LinkFaultInput input = new(MixedLab.Target(lab, cause.Node), MixedLinks.Disable(cause), MixedLinks.Enable(cause), MixedLab.Target(lab, effect.Node), effect.CliInterface)
		{
			RestoreCause = restoreCause,
			AllowPatterns = MixedLab.Node(effect.Node).IsHost ? [$"^{effect.CliInterface}$"] : null,
		};
		if (!restoreCause)
		{
			// Nothing will bring the link back, so a short bounce is enough to prove it: the pushes are real, the waits are not what is tested.
			input = input with { BounceDelay = TimeSpan.FromSeconds(3), RecoveryTimeout = TimeSpan.FromSeconds(10), RecoveryInterval = TimeSpan.FromSeconds(2), StabilizationPeriod = TimeSpan.Zero };
		}

		LinkFaultRun run;
		bool completed = false;
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			OrchestrationInstance instance = await active.StartOrchestrationAsync(LinkFaultOrchestration.NAME, LinkFaultOrchestration.VERSION, input);
			string fixId = $"{instance.InstanceId}_{LinkFaultOrchestration.EFFECT_FIX_SUFFIX}";
			if (restoreCause)
			{
				// Wait for the event this run is built on: the effect device's SHUTDOWN push has finished (or the parent has ended early, which the assertions will report).
				(OrchestrationState? parentState, ClabHistory? fix) = await NetTillerWorkerHost.PollAsync(
					async () => (await active.GetStateAsync(instance.InstanceId), await active.GetHistoryAsync(fixId)),
					static pair => IsFinished(pair.Item1) || pair.Item2 is { } history && history.ChildrenFinished(PUSH_ORCHESTRATION) >= 1,
					_fixPushTimeout,
					$"the shutdown push of {effect.Endpoint} to finish",
					cancellationToken);
				if (!IsFinished(parentState))
				{
					Assert.NotNull(fix);
					Assert.False(await MixedLinks.IsAdminEnabledAsync(lab, cause, cancellationToken), $"{cause.Endpoint} is administratively enabled although the run is waiting to enable it.");
					Assert.False(await MixedLinks.IsAdminEnabledAsync(lab, effect, cancellationToken), $"{effect.Endpoint} is administratively enabled although its shutdown push has finished.");
					Assert.False(await MixedLinks.HasCarrierAsync(lab, cause, cancellationToken), $"{cause.Endpoint} has carrier although both ends are administratively down.");
					if (whileDown is not null)
					{
						await whileDown(active, cancellationToken);
					}

					await active.RaiseEventAsync(instance.InstanceId, LinkFaultOrchestration.RESTORE_EVENT, "go");
				}
			}

			(OrchestrationState state, LinkFaultResult? result) = await active.WaitAsync<LinkFaultResult>(instance, _linkDeadline, cancellationToken);
			Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"The parent ended as {state.OrchestrationStatus}: {state.Output}");
			Assert.NotNull(result);
			if (!restoreCause)
			{
				// The run is over and nothing brought the link back: the cause is still disabled, the effect's port is enabled (the bounce ends with an enable) and has no carrier.
				Assert.False(await MixedLinks.IsAdminEnabledAsync(lab, cause, cancellationToken), $"{cause.Endpoint} was enabled by a run that was told to leave it disabled.");
				Assert.True(await MixedLinks.IsAdminEnabledAsync(lab, effect, cancellationToken), $"{effect.Endpoint} is left shut down by the bounce.");
				Assert.False(await MixedLinks.HasCarrierAsync(lab, effect, cancellationToken), $"{effect.Endpoint} has carrier although the cause is still disabled.");

				// The test's own clean-up: it puts the cause back with the vendor's own tool, not with the code under test.
				await MixedLinks.ForceEnableAsync(lab, labFixture, cause, cancellationToken);
			}

			ClabHistory parent = (await active.GetHistoryAsync(instance.InstanceId))!;
			ClabHistory fixHistory = (await active.GetHistoryAsync(fixId))!;
			run = new LinkFaultRun(instance.InstanceId, result!, state, parent, fixHistory, stopwatch.Elapsed);

			// The lab is as it was: both ports enabled with carrier, both configurations byte-identical. Nothing repairs it before these checks (the repair in the finally block runs only after a failure).
			await MixedAddressing.WaitPortUpAsync(lab, cause, cancellationToken);
			await MixedAddressing.WaitPortUpAsync(lab, effect, cancellationToken);
			Assert.True(await MixedLinks.IsAdminEnabledAsync(lab, cause, cancellationToken), $"{cause.Endpoint} is left administratively disabled.");
			Assert.True(await MixedLinks.IsAdminEnabledAsync(lab, effect, cancellationToken), $"{effect.Endpoint} is left administratively disabled.");
			AssertSameConfiguration(causeBefore, await MixedLinks.SnapshotAsync(lab, cause.Node, cancellationToken), cause.Node);
			AssertSameConfiguration(effectBefore, await MixedLinks.SnapshotAsync(lab, effect.Node, cancellationToken), effect.Node);
			completed = true;
		}
		finally
		{
			if (!completed)
			{
				await ForceLinkUpAsync(lab, cause, effect);
			}
		}

		Note($"{cause.Endpoint} -> {effect.Endpoint}: {run.Elapsed.TotalSeconds:F1} s, diagnosed after {run.Result.DiagnoseAttempts} attempt(s), restore event {(run.Result.EventReceived ? "received" : "NOT received")}, outcome {(run.Result.Remediated?.Interfaces is [{ } first] ? first.Outcome : null)}.");
		return run;
	}

	/// <summary>Runs the restored variant and asserts everything it implies (see the tests of this part for the narrative).</summary>
	private async Task AssertLinkFaultRestoredAsync(DeployedContainerLab lab, string link, string causeNode, string effectNode, CancellationToken cancellationToken)
	{
		MixedPort cause = MixedLinks.End(labFixture, link, causeNode);
		MixedPort effect = MixedLinks.End(labFixture, link, effectNode);

		LinkFaultRun run = await ExerciseLinkAsync(lab, link, causeNode, effectNode, restoreCause: true, host: null, whileDown: null, cancellationToken);

		LinkFaultResult result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Disabled.Outcome);
		Assert.NotNull(result.Diagnosed);
		Assert.Equal(DeviceOutcome.Succeeded, result.Diagnosed!.Outcome);
		PortDownInterfaceResultV2 diagnosed = Assert.Single(result.Diagnosed.Interfaces);
		Assert.Equal(effect.CliInterface, diagnosed.Interface);
		Assert.Equal(PortState.OperDown, diagnosed.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, diagnosed.Outcome);
		Assert.Equal(0, diagnosed.BounceAttempts);

		Assert.NotNull(result.Remediated);
		Assert.True(result.Remediated!.Outcome == DeviceOutcome.Succeeded, $"{result.Remediated.ErrorCode}: {result.Remediated.Error}");
		PortDownInterfaceResultV2 fixResult = Assert.Single(result.Remediated.Interfaces);
		Assert.Equal(effect.CliInterface, fixResult.Interface);
		Assert.Equal(PortState.OperDown, fixResult.InitialState);
		Assert.True(fixResult.Outcome == PortDownOutcome.Restored, $"{fixResult.Outcome} {fixResult.ErrorCode}: {fixResult.Error}");
		Assert.Equal(1, fixResult.BounceAttempts);
		Assert.Equal(PortState.Up, fixResult.FinalState);
		Assert.False(fixResult.RequiresOperator);

		Assert.NotNull(result.Enabled);
		Assert.True(result.Enabled!.Outcome == ConfigPushOutcome.Applied, Describe(result.Enabled));
		Assert.True(result.EventReceived, "The restore event did not reach the parent.");
		Assert.False(result.EventTimedOut);

		// The history tells the story in order: disable, diagnose(s), the bounce run, and the enable push only AFTER the external event.
		Assert.Equal(1 + result.DiagnoseAttempts + 1 + 1, run.Parent.ChildInstanceIds.Count);
		Assert.Equal(1, run.Parent.Count(ClabHistory.EVENT_RAISED));
		int raised = IndexOf(run.Parent, static entry => entry.Type == ClabHistory.EVENT_RAISED);
		int enableCreated = IndexOf(run.Parent, static entry => entry.Type == ClabHistory.SUB_ORCHESTRATION_CREATED && entry.InstanceId!.EndsWith("_" + LinkFaultOrchestration.CAUSE_UP_SUFFIX, StringComparison.Ordinal));
		Assert.True(raised >= 0 && enableCreated > raised, $"The enable push must follow the external event (event at {raised}, enable push at {enableCreated}).");
		Assert.Equal(2, run.Fix.ChildInstanceIds.Count);
		Assert.Equal(2, run.Fix.ChildrenFinished(PUSH_ORCHESTRATION));

		// The carrier is back on both ends, read with each device's own tool.
		Assert.True(await MixedLinks.HasCarrierAsync(lab, cause, cancellationToken), $"{cause.Endpoint} has no carrier after the run.");
		Assert.True(await MixedLinks.HasCarrierAsync(lab, effect, cancellationToken), $"{effect.Endpoint} has no carrier after the run.");
	}

	/// <summary>Runs the still-down variant and asserts it: one real bounce, no way back, the cause left disabled by the run and enabled again by the test.</summary>
	private async Task AssertLinkFaultStillDownAsync(DeployedContainerLab lab, string link, string causeNode, string effectNode, CancellationToken cancellationToken)
	{
		MixedPort cause = MixedLinks.End(labFixture, link, causeNode);
		MixedPort effect = MixedLinks.End(labFixture, link, effectNode);

		// ExerciseLinkAsync itself checks, right after the parent ended, that the cause is still disabled and the effect's port is enabled without carrier; it then enables the cause in its finally block.
		LinkFaultRun run = await ExerciseLinkAsync(lab, link, causeNode, effectNode, restoreCause: false, host: null, whileDown: null, cancellationToken);

		LinkFaultResult result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Disabled.Outcome);
		PortDownInterfaceResultV2 diagnosed = Assert.Single(result.Diagnosed!.Interfaces);
		Assert.Equal(PortState.OperDown, diagnosed.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, diagnosed.Outcome);
		Assert.NotNull(result.Remediated);
		PortDownInterfaceResultV2 fixResult = Assert.Single(result.Remediated!.Interfaces);
		Assert.Equal(PortState.OperDown, fixResult.InitialState);
		Assert.True(fixResult.Outcome == PortDownOutcome.StillDown, $"{fixResult.Outcome} {fixResult.ErrorCode}: {fixResult.Error}");
		Assert.Equal(1, fixResult.BounceAttempts);
		Assert.Equal(PortState.OperDown, fixResult.FinalState);
		Assert.Null(result.Enabled);
		Assert.False(result.EventReceived);
		Assert.False(result.EventTimedOut);
		Assert.Equal(0, run.Parent.Count(ClabHistory.EVENT_RAISED));
		Assert.Equal(1 + result.DiagnoseAttempts + 1, run.Parent.ChildInstanceIds.Count);
		Assert.Equal(2, run.Fix.ChildInstanceIds.Count);
		Assert.Equal(2, run.Fix.ChildrenFinished(PUSH_ORCHESTRATION));

		// After the test enabled the cause itself, the effect's port (left enabled by the bounce) has carrier again without anything else being done: the bounce left it in a sane state.
		Assert.True(await MixedLinks.HasCarrierAsync(lab, effect, cancellationToken), $"{effect.Endpoint} has no carrier although the cause was enabled again.");
		Assert.True(await MixedLinks.HasCarrierAsync(lab, cause, cancellationToken), $"{cause.Endpoint} has no carrier although it was enabled again.");
	}

	/// <summary>Enables both ports with the vendors' own tools when one is still disabled; a failure is noted, not thrown (it runs after a failed test, which must keep its own failure).</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private async Task ForceLinkUpAsync(DeployedContainerLab lab, MixedPort cause, MixedPort effect)
	{
		foreach (MixedPort port in (MixedPort[])[cause, effect])
		{
			try
			{
				if (!await MixedLinks.IsAdminEnabledAsync(lab, port, CancellationToken.None))
				{
					Note($"Enabling {port.Endpoint} with the vendor's own tool (a test left it disabled).");
					await MixedLinks.ForceEnableAsync(lab, labFixture, port, CancellationToken.None);
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				Note($"Restoring {port.Endpoint} after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
			}
		}
	}

	private static bool IsFinished(OrchestrationState? state) =>
		state is { OrchestrationStatus: OrchestrationStatus.Completed or OrchestrationStatus.Failed or OrchestrationStatus.Terminated or OrchestrationStatus.Canceled };

	private static int IndexOf(ClabHistory history, Func<ClabHistory.Entry, bool> predicate)
	{
		for (int index = 0; index < history.Events.Count; index++)
		{
			if (predicate(history.Events[index]))
			{
				return index;
			}
		}

		return -1;
	}

	/// <summary>Asserts that two snapshots of one node are identical, and on a difference names the first lines that differ.</summary>
	private static void AssertSameConfiguration(string before, string after, string node)
	{
		if (string.Equals(before, after, StringComparison.Ordinal))
		{
			return;
		}

		string[] a = before.Split('\n');
		string[] b = after.Split('\n');
		List<string> differences = [];
		for (int index = 0; index < Math.Max(a.Length, b.Length) && differences.Count < 12; index++)
		{
			string left = index < a.Length ? a[index] : "(missing)";
			string right = index < b.Length ? b[index] : "(missing)";
			if (!string.Equals(left, right, StringComparison.Ordinal))
			{
				differences.Add($"  line {index + 1}: before [{left.TrimEnd()}] after [{right.TrimEnd()}]");
			}
		}

		Assert.Fail($"The configuration of {node} is not what it was before the test ({a.Length} lines before, {b.Length} after). First differences:\n{string.Join('\n', differences)}");
	}
}
