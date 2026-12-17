// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// End-to-end tests of the real fleet orchestrations (<c>NetTiller/Fleet/RunCommands</c>, <c>NetTiller/Fleet/Push</c>, <c>NetTiller/Fleet/Backup</c>) against a fleet of real containerlab nodes: three OpenSSH Linux servers that
/// publish their SSH ports (<see cref="FleetLab"/>), reached by one credential domain whose targets carry their own host and port.
/// </summary>
/// <remarks>
/// <para>
/// Every device of a fleet is a child orchestration that opens a real SSH session to a real <c>sshd</c>, so the tests assert what only a real fleet can show: the output of a command is the OWN host name of the node it
/// ran on (a request routed to the wrong endpoint would answer with another node's name), a push really changes the file on each node (checked afterwards with <c>exec</c>, not through NetTiller), a canary that
/// cannot make the change keeps the rest of the fleet untouched, and the hash of a real file changes exactly when the file does.
/// </para>
/// <para>
/// The Linux push settings are those of the documentation's table of commit and save modes per platform: <c>BackupBeforeChange</c> and <c>CaptureAfterChange</c> are off (no running-configuration command is registered
/// for a push), <c>SaveMode</c> is <see cref="ConfigPushSaveMode.SaveIfSupported"/>, and the wave pause is zero. The <c>linux</c> driver has no default error pattern, so the push that must be rejected names its own.
/// The secrecy scan of <see cref="NetTillerWorkerHost"/> runs on every finished orchestration and its children.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Fleet")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetContainerLabTests(FleetLab labFixture) : IClassFixture<FleetLab>
{
	private static readonly DeviceRetryPolicyV2 _singleAttempt = new() { MaxAttempts = 1 };

	private static readonly DeviceRetryPolicyV2 _threeQuickAttempts = new() { MaxAttempts = 3, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(1) };

	private static readonly Regex _epochSeconds = new(@"^\s*(\d{10})\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));

	private static readonly Regex _sha256 = new("^[0-9A-F]{64}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>
	/// Three nodes and a closed port: each node answers <c>hostname</c> with its OWN name, the closed port fails with a connect error code, and the failure of one device neither stops the others nor faults the fleet.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_ThreeNodesAndAClosedPort_EachNodeAnswersWithItsOwnHostNameAndOnlyTheClosedPortFails()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
		List<DeviceTargetV2> targets = [.. FleetLab.Targets(lab), FleetLabs.ClosedPortTarget(lab, "closed")];
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["hostname"])) { IncludeOutputs = true, Retry = _singleAttempt };

		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetRunInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		FleetSummaryV2 summary = result!.Summary;
		Assert.Equal(4, summary.Total);
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.False(summary.Aborted);
		Assert.Equal(["n1", "n2", "n3", "closed"], summary.Devices.Select(static entry => entry.Name));

		foreach (string node in FleetLab.Nodes)
		{
			FleetDeviceEntryV2 entry = Assert.Single(summary.Devices, device => device.Name == node);
			Assert.Equal(nameof(DeviceOutcome.Succeeded), entry.Outcome);
			Assert.False(entry.Failed);
			Assert.Null(entry.ErrorCode);
			Assert.NotNull(entry.Commands);
			Assert.True(entry.Commands!.AllSucceeded());
			DeviceCommandResultV2 command = Assert.Single(entry.Commands.Results);
			Assert.Equal("hostname", command.Command);
			Assert.Equal(node, command.Output?.Trim());
		}

		FleetDeviceEntryV2 closed = Assert.Single(summary.Devices, device => device.Name == "closed");
		Assert.Equal(nameof(DeviceOutcome.Failed), closed.Outcome);
		Assert.True(closed.Failed);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, closed.ErrorCode);
		Assert.False(NetTillerFailure.IsNonRetriableCode(closed.ErrorCode));
		Assert.Null(closed.Commands);

		// One child per device: the closed port ended its child with a Failed result, it did not fault it.
		ClabHistory? history = await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId);
		Assert.NotNull(history);
		Assert.Equal(4, history!.ChildInstanceIds.Count);
		Assert.Equal(4, history.Count(ClabHistory.SUB_ORCHESTRATION_COMPLETED));
		Assert.Equal(0, history.Count(ClabHistory.SUB_ORCHESTRATION_FAILED));
	}

	/// <summary>
	/// The positive control of the retry counts the pin tests rely on: a connect failure IS retriable, so with a policy of three attempts a second apart the closed port is attempted three times, each failure followed
	/// by a retry timer (the retry interceptor waits after the last failure too, as the history shows), while the healthy node is attempted once and waits on no timer. The attempts end with the same connect error
	/// code. If a retry did not show up as an extra scheduled batch and a timer in the history, the pin tests' "one attempt, no timer" for a rejected host key would prove nothing.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_ClosedPortWithThreeAttempts_AttemptsThreeTimesWithARetryTimerAfterEachFailure()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
		List<DeviceTargetV2> targets = [ClabLabs.Target(lab, "n1"), FleetLabs.ClosedPortTarget(lab, "closed")];
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["hostname"])) { IncludeOutputs = true, Retry = _threeQuickAttempts };

		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetRunInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.Equal(1, result!.Summary.Succeeded);
		FleetDeviceEntryV2 closed = Assert.Single(result.Summary.Devices, static device => device.Failed);
		Assert.Equal("closed", closed.Name);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, closed.ErrorCode);

		// n1: one attempt, no timer. closed: three attempts, a timer after each of the three failures.
		(int attempts, int timers) = await FleetLabs.CountAttemptsAndTimersAsync(host, state.OrchestrationInstance.InstanceId);
		Assert.Equal(4, attempts);
		Assert.Equal(3, timers);
	}

	/// <summary>
	/// The devices of one wave run at the same time even though every endpoint has the same host name: three sessions to three published ports overlap in time (each node reports when its command started and ended, from
	/// the node's own clock), because the session gate is keyed by host AND port.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_ThreeNodesInOneWave_RunTheirCommandsAtTheSameTime()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		IReadOnlyList<(string Node, long Start, long End)> runs = await RunTimedAsync(lab, maxParallel: 3, sleepSeconds: 5, cancellationToken);

		// Every interval is at least five seconds long, so they overlap when the latest start precedes the earliest end; sequential runs could not satisfy that.
		Assert.All(runs, run => Assert.True(run.End - run.Start >= 5, $"{run.Node} ran for {run.End - run.Start} s."));
		long latestStart = runs.Max(static run => run.Start);
		long earliestEnd = runs.Min(static run => run.End);
		Assert.True(latestStart < earliestEnd, $"The three runs did not overlap: {string.Join(", ", runs.Select(static run => $"{run.Node} {run.Start}-{run.End}"))}.");
	}

	/// <summary>
	/// With a wave size of one the same fleet runs strictly one device after the other: every node starts only after the previous one has ended. Together with the parallel test it shows that the wave size, not the
	/// transport, decides the concurrency.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_WaveSizeOne_RunsTheNodesOneAfterTheOther()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		IReadOnlyList<(string Node, long Start, long End)> runs = await RunTimedAsync(lab, maxParallel: 1, sleepSeconds: 2, cancellationToken);

		Assert.Equal(FleetLab.Nodes, runs.Select(static run => run.Node));
		for (int index = 1; index < runs.Count; index++)
		{
			Assert.True(runs[index].Start >= runs[index - 1].End, $"{runs[index].Node} started at {runs[index].Start}, before {runs[index - 1].Node} ended at {runs[index - 1].End}.");
		}
	}

	/// <summary>
	/// A healthy rollout: the canary is changed alone, then the other two nodes in one wave, and every node really holds the new file afterwards (read back with <c>exec</c>, not through NetTiller).
	/// </summary>
	[Fact]
	public async Task FleetPushAsync_ChangeThatEveryNodeAccepts_ChangesTheCanaryFirstAndThenTheWaveAndLeavesTheFileOnEveryNode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		foreach (string node in FleetLab.Nodes)
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, FleetLab.PUSH_OK_FILE, cancellationToken), $"{FleetLab.PUSH_OK_FILE} must not exist on {node} before the push.");
		}

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
		ConfigChangeV2 change = new([$"echo v1 > {FleetLab.PUSH_OK_FILE}"])
		{
			// The push is expected to succeed and the verification reads the file back; Linux has no default error pattern, so the push opts out on purpose.
			NoDefaultErrorPattern = true,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.SaveIfSupported,
			Verify = new ConfigVerifyV2([$"cat {FleetLab.PUSH_OK_FILE}"], [@"^v1\r?$"])
			{
				Timeout = TimeSpan.FromSeconds(20),
				Interval = TimeSpan.FromSeconds(1),
				BackoffCoefficient = 1.0,
				MaxInterval = TimeSpan.FromSeconds(1),
			},
		};
		FleetPushInputV2 input = new(FleetLab.Targets(lab), change) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = _singleAttempt };

		(OrchestrationState state, FleetPushResultV2? result) = await host.RunAsync<FleetPushInputV2, FleetPushResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.False(result!.CanaryHalted);
		FleetSummaryV2 summary = result.Summary;
		Assert.False(summary.Aborted);
		Assert.Null(summary.AbortReason);
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.Equal(1, summary.WavesCompleted);
		Assert.Equal(FleetLab.Nodes, summary.Devices.Select(static entry => entry.Name));
		Assert.All(summary.Devices, entry =>
		{
			Assert.Equal(nameof(ConfigPushOutcome.Applied), entry.Outcome);
			Assert.False(entry.Failed);
			Assert.Null(entry.ErrorCode);
		});

		// What the devices hold, seen from outside NetTiller.
		foreach (string node in FleetLab.Nodes)
		{
			Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, node, FleetLab.PUSH_OK_FILE, cancellationToken));
		}

		// The canary was pushed ALONE (its child finished before the next child was created); the two nodes of the wave were started together (both children created before either finished).
		ClabHistory? history = await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId);
		Assert.NotNull(history);
		int[] created = IndexesOf(history!, ClabHistory.SUB_ORCHESTRATION_CREATED);
		int[] completed = IndexesOf(history, ClabHistory.SUB_ORCHESTRATION_COMPLETED);
		Assert.Equal(3, created.Length);
		Assert.Equal(3, completed.Length);
		Assert.True(completed[0] < created[1], "The canary's push must finish before the first device of the wave is started.");
		Assert.True(created[2] < completed[1], "The two devices of the wave must both be started before either of them finishes.");
	}

	/// <summary>
	/// A canary that cannot make the change halts the rollout: n1 (the canary) holds a DIRECTORY where the change writes a file, so the write is rejected, the push ends <c>Failed</c> with <c>ConfigRejected</c>, and n2
	/// and n3 are never contacted (one child only; the path does not exist on them).
	/// </summary>
	[Fact]
	public async Task FleetPushAsync_CanaryThatRejectsTheChange_HaltsTheRolloutAndLeavesTheOtherNodesUntouched()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		_ = await FleetLabs.ShellOrFailAsync(lab, "n1", $"mkdir -p {FleetLab.PUSH_HALT_FILE}", cancellationToken);
		Assert.True(await FleetLabs.IsDirectoryAsync(lab, "n1", FleetLab.PUSH_HALT_FILE, cancellationToken));
		foreach (string node in (string[])["n2", "n3"])
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, FleetLab.PUSH_HALT_FILE, cancellationToken), $"{FleetLab.PUSH_HALT_FILE} must not exist on {node} before the push.");
		}

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
		ConfigChangeV2 change = new([$"echo v1 > {FleetLab.PUSH_HALT_FILE}"])
		{
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.SaveIfSupported,
			ErrorPattern = "Is a directory",
		};
		FleetPushInputV2 input = new(FleetLab.Targets(lab), change) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = _singleAttempt };

		(OrchestrationState state, FleetPushResultV2? result) = await host.RunAsync<FleetPushInputV2, FleetPushResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.CanaryHalted);
		FleetSummaryV2 summary = result.Summary;
		Assert.True(summary.Aborted);
		Assert.Equal("Canary device 'n1' failed with ConfigRejected.", summary.AbortReason);
		Assert.Equal(3, summary.Total);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(0, summary.Succeeded);
		Assert.Equal(2, summary.NotAttempted);
		Assert.Equal(0, summary.WavesCompleted);
		FleetDeviceEntryV2 canary = Assert.Single(summary.Devices);
		Assert.Equal("n1", canary.Name);
		Assert.Equal(nameof(ConfigPushOutcome.Failed), canary.Outcome);
		Assert.True(canary.Failed);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, canary.ErrorCode);

		// n2 and n3 were never contacted: only one child was created, and the path does not exist on them. The canary still holds its directory.
		ClabHistory? history = await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId);
		Assert.NotNull(history);
		Assert.Single(history!.ChildInstanceIds);
		foreach (string node in (string[])["n2", "n3"])
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, FleetLab.PUSH_HALT_FILE, cancellationToken), $"{FleetLab.PUSH_HALT_FILE} must not exist on {node} after the halted rollout.");
		}

		Assert.True(await FleetLabs.IsDirectoryAsync(lab, "n1", FleetLab.PUSH_HALT_FILE, cancellationToken));
	}

	/// <summary>
	/// Backup hashes follow real files: with the <c>linux</c> running-configuration command set to <c>cat</c> of a file each node holds, the first run reports every node changed (no previous hash), a re-run with the
	/// hashes reports none, a change to ONE node's file marks only that node, and restoring the file brings its hash back to the first one.
	/// </summary>
	[Fact]
	public async Task FleetBackupAsync_ChangingOneNodesFile_MarksOnlyThatNodeChangedAndRestoringItClearsTheMark()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		await using NetTillerWorkerHost host = await FleetLabs.StartHostAsync(labFixture.Options(lab), $"cat {FleetLab.BACKUP_FILE}", cancellationToken);
		List<DeviceTargetV2> targets = FleetLab.Targets(lab);

		// First run: nothing to compare with, so every node counts as changed, and every node's hash is its own (the files differ in their host name line).
		FleetSummaryV2 first = await BackupAsync(host, targets, previousHashes: [], cancellationToken);
		Assert.Equal(3, first.Succeeded);
		Assert.All(first.Devices, entry =>
		{
			Assert.Equal(nameof(DeviceOutcome.Succeeded), entry.Outcome);
			Assert.True(entry.Changed);
			Assert.Null(entry.BeforeSha256);
			Assert.Matches(_sha256, entry.AfterSha256 ?? string.Empty);
		});
		Assert.Equal(3, first.Devices.Select(static entry => entry.AfterSha256).Distinct(StringComparer.Ordinal).Count());
		Dictionary<string, string> hashes = first.Devices.ToDictionary(static entry => entry.Name, static entry => entry.AfterSha256!, StringComparer.Ordinal);

		// Second run with the first run's hashes and nothing changed: no node is changed, and the hash is stable.
		FleetSummaryV2 unchanged = await BackupAsync(host, targets, hashes, cancellationToken);
		Assert.All(unchanged.Devices, entry =>
		{
			Assert.False(entry.Changed);
			Assert.Equal(hashes[entry.Name], entry.BeforeSha256);
			Assert.Equal(hashes[entry.Name], entry.AfterSha256);
		});

		// Change n2's file only.
		_ = await FleetLabs.ShellOrFailAsync(lab, "n2", $"echo revision 2 >> {FleetLab.BACKUP_FILE}", cancellationToken);
		FleetSummaryV2 drifted = await BackupAsync(host, targets, hashes, cancellationToken);
		Assert.Equal(["n2"], drifted.Devices.Where(static entry => entry.Changed == true).Select(static entry => entry.Name));
		FleetDeviceEntryV2 n2 = Assert.Single(drifted.Devices, entry => entry.Name == "n2");
		Assert.Equal(hashes["n2"], n2.BeforeSha256);
		Assert.NotEqual(hashes["n2"], n2.AfterSha256);
		Assert.All(drifted.Devices.Where(static entry => entry.Name != "n2"), entry =>
		{
			Assert.False(entry.Changed);
			Assert.Equal(hashes[entry.Name], entry.AfterSha256);
		});

		// Put n2's file back: its hash is the first one again, so against the first run's hashes nothing is changed.
		await FleetLabs.SeedConfigAsync(lab, "n2", FleetLab.BACKUP_FILE, revision: 1, cancellationToken);
		FleetSummaryV2 restored = await BackupAsync(host, targets, hashes, cancellationToken);
		Assert.All(restored.Devices, entry =>
		{
			Assert.False(entry.Changed);
			Assert.Equal(hashes[entry.Name], entry.AfterSha256);
		});
	}

	private static async Task<FleetSummaryV2> BackupAsync(NetTillerWorkerHost host, IReadOnlyList<DeviceTargetV2> targets, Dictionary<string, string> previousHashes, CancellationToken cancellationToken)
	{
		FleetBackupInputV2 input = new(targets) { PreviousHashes = previousHashes, Retry = _singleAttempt };
		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetBackupInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_BACKUP_NAME, NetTillerDTFxConstants.ORCH_FLEET_BACKUP_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.False(result!.Summary.Aborted);
		Assert.Equal(targets.Select(static target => target.Name), result.Summary.Devices.Select(static entry => entry.Name));
		return result.Summary;
	}

	/// <summary>Runs a fleet of the three nodes whose command reports when it started and ended (seconds since the epoch, from the node's clock, which is the host's) and returns the intervals in node order.</summary>
	private async Task<IReadOnlyList<(string Node, long Start, long End)>> RunTimedAsync(DeployedContainerLab lab, int maxParallel, int sleepSeconds, CancellationToken cancellationToken)
	{
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
		string command = string.Create(CultureInfo.InvariantCulture, $"sh -c \"date +%s; sleep {sleepSeconds}; date +%s\"");
		FleetRunInputV2 input = new(FleetLab.Targets(lab), new CommandRunSpecV2([command])) { IncludeOutputs = true, MaxParallel = maxParallel, Retry = _singleAttempt };

		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetRunInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.Equal(3, result!.Summary.Succeeded);

		List<(string Node, long Start, long End)> runs = [];
		foreach (FleetDeviceEntryV2 entry in result.Summary.Devices)
		{
			string output = Assert.Single(entry.Commands!.Results).Output ?? string.Empty;
			List<long> stamps = [.. _epochSeconds.Matches(output).Select(static match => long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];
			Assert.True(stamps.Count == 2, $"{entry.Name} printed {stamps.Count} timestamps instead of 2: {output}");
			runs.Add((entry.Name, stamps[0], stamps[1]));
		}

		return runs;
	}

	private static int[] IndexesOf(ClabHistory history, string type)
	{
		List<int> indexes = [];
		for (int index = 0; index < history.Events.Count; index++)
		{
			if (history.Events[index].Type == type)
			{
				indexes.Add(index);
			}
		}

		return [.. indexes];
	}
}
