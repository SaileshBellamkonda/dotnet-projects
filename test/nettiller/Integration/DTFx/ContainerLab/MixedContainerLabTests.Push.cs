// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content><c>Fleet/Push</c> as per-vendor fleets side by side.</content>
public sealed partial class MixedContainerLabTests
{
	/// <summary>
	/// <c>Fleet/Push</c> carries ONE <see cref="ConfigChangeV2"/> to every target of a fleet, and no single change is valid on SR Linux (<c>set / ...</c>) and VyOS (<c>set ...</c>) alike, so a mixed network is pushed as
	/// one fleet PER VENDOR, all running at the same time (they are different devices, so no device sees two sessions): the commit family (a SR Linux fleet and a VyOS fleet, <c>CommitAfter</c>) next to the no-commit
	/// family (an FRR fleet and a fleet of the two Linux hosts, canary first). Each fleet applies its own change and every device, read with its vendor's own means, shows it; then the same four fleets take the change
	/// out again and every device shows it gone. (VyOS only when its image is available.)
	/// </summary>
	[Fact]
	public async Task FleetPush_OneFleetPerVendorRunningSideBySide_EachAppliesItsOwnChangeAndRemovesItAfterwards()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<VendorChange> changes = [SrlChange("nt-m6-srl"), FrrChange("nt-m6-frr", "eth1"), LinuxMarkerChange("nt-m6-linux")];
		if (labFixture.HasVyos)
		{
			changes.Add(VyosChange("nt-m6-vyos"));
		}

		try
		{
			foreach (VendorChange change in changes)
			{
				foreach (string node in change.Nodes)
				{
					Assert.False(await change.IsApplied(lab, node, cancellationToken), $"{change.Vendor}: the change is on {node} before the test applied it.");
				}
			}

			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			IReadOnlyList<FleetRun> applied = await PushFleetsAsync(host, lab, changes, static change => change.Apply, cancellationToken);
			TimeSpan applyDuration = stopwatch.Elapsed;
			Dictionary<string, bool[]> shown = [];
			foreach (VendorChange change in changes)
			{
				shown[change.Vendor] = [.. await Task.WhenAll(change.Nodes.Select(node => change.IsApplied(lab, node, cancellationToken)))];
			}

			stopwatch.Restart();
			IReadOnlyList<FleetRun> reverted = await PushFleetsAsync(host, lab, changes, static change => change.Revert, cancellationToken);
			TimeSpan revertDuration = stopwatch.Elapsed;
			Dictionary<string, bool[]> gone = [];
			foreach (VendorChange change in changes)
			{
				gone[change.Vendor] = [.. await Task.WhenAll(change.Nodes.Select(node => change.IsApplied(lab, node, cancellationToken)))];
			}

			// Assert
			Note($"{changes.Count} per-vendor fleets side by side: apply {applyDuration.TotalSeconds:F1} s, removal {revertDuration.TotalSeconds:F1} s.");
			foreach (FleetRun run in applied.Concat(reverted))
			{
				Assert.False(run.Result.CanaryHalted, $"{run.Change.Vendor}: the canary halted the fleet: {run.Result.Summary.AbortReason}");
				FleetSummaryV2 summary = run.Result.Summary;
				Assert.False(summary.Aborted);
				Assert.Equal(run.Change.Nodes.Count, summary.Total);
				Assert.Equal(run.Change.Nodes.Count, summary.Succeeded);
				Assert.Equal(run.Change.Nodes, summary.Devices.Select(static entry => entry.Name));
				Assert.All(summary.Devices, entry =>
				{
					Assert.True(entry.Outcome == nameof(ConfigPushOutcome.Applied), $"{run.Change.Vendor}/{entry.Name}: {entry.Outcome} {entry.ErrorCode}");
					Assert.False(entry.Failed);
					Assert.Null(entry.ErrorCode);
				});
			}

			Assert.All(shown, pair => Assert.True(pair.Value.All(static on => on), $"{pair.Key}: a device does not show the change after its fleet reported it applied."));
			Assert.All(gone, pair => Assert.True(pair.Value.All(static on => !on), $"{pair.Key}: a device still shows the change after the removal fleet reported it applied."));

			// The two Linux hosts were pushed canary first: the canary's push finished before the second host was started.
			FleetRun linux = applied.Single(static run => run.Change.Vendor == MixedLab.LINUX_DEVICE_TYPE);
			Assert.Equal(2, linux.History.ChildInstanceIds.Count);
			int firstDone = linux.History.Events.ToList().FindIndex(static entry => entry.Type == ClabHistory.SUB_ORCHESTRATION_COMPLETED);
			int secondCreated = linux.History.Events.Select(static (entry, index) => (entry, index)).Where(static pair => pair.entry.Type == ClabHistory.SUB_ORCHESTRATION_CREATED).Skip(1).First().index;
			Assert.True(firstDone < secondCreated, "The canary host's push must finish before the second host is started.");
		}
		finally
		{
			foreach (VendorChange change in changes)
			{
				await ForceRevertAsync(lab, change);
			}
		}
	}

	/// <summary>Starts one <c>Fleet/Push</c> per vendor change at the same time, waits for all of them and returns each run with the history of its root orchestration.</summary>
	private static async Task<IReadOnlyList<FleetRun>> PushFleetsAsync(
		NetTillerWorkerHost host,
		DeployedContainerLab lab,
		IReadOnlyList<VendorChange> changes,
		Func<VendorChange, ConfigChangeV2> select,
		CancellationToken cancellationToken)
	{
		List<(VendorChange Change, OrchestrationInstance Instance)> started = [];
		foreach (VendorChange change in changes)
		{
			FleetPushInputV2 input = new([.. change.Nodes.Select(node => MixedLab.Target(lab, node))], select(change)) { CanaryCount = 1, WaveSize = 1, PauseBetweenWaves = TimeSpan.Zero, Retry = _singleAttempt };
			started.Add((change, await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input)));
		}

		List<FleetRun> runs = [];
		foreach ((VendorChange change, OrchestrationInstance instance) in started)
		{
			(OrchestrationState state, FleetPushResultV2? result) = await host.WaitAsync<FleetPushResultV2>(instance, cancellationToken: cancellationToken);
			Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"{change.Vendor}: the fleet push ended as {state.OrchestrationStatus}: {state.Output}");
			Assert.NotNull(result);
			runs.Add(new FleetRun(change, result!, (await host.GetHistoryAsync(instance.InstanceId))!));
		}

		return runs;
	}

	/// <summary>One finished per-vendor <c>Fleet/Push</c>: the change it carried, its result and the history of its root orchestration.</summary>
	private sealed record FleetRun(VendorChange Change, FleetPushResultV2 Result, ClabHistory History);
}
