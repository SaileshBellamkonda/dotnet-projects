// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// End-to-end tests of the real fleet orchestrations in a credential domain that verifies EVERY host key with <see cref="SshHostKeyVerificationMode.Strict"/> and pins each endpoint on its own (<see cref="FleetPinsLab"/>:
/// four real OpenSSH servers, one host name, four Docker-assigned ports), plus the fleet behaviours that need real, changing files: configuration drift, a scheduled backup that sees a change between its iterations, and
/// a host key that is replaced on one node.
/// </summary>
/// <remarks>
/// <para>
/// A pin is keyed <c>host:port</c>, because all the endpoints of the lab share one host name. A fleet therefore proves per-endpoint pin authority when it connects to every node with its own fingerprint, rejects a node
/// whose pin is wrong or missing with the NON-RETRIABLE <see cref="DeviceErrorCodes.HOST_KEY_REJECTED"/> code (no retry timer, one attempt) while the other nodes succeed, and starts accepting a node again once it is
/// re-pinned with the fingerprint read from the node.
/// </para>
/// <para>
/// Nothing waits on the clock for its own sake: the scheduled backup is changed when the history shows the first iteration finished, and the rotation waits until the node's <c>sshd</c> serves the new key. The secrecy
/// scan of <see cref="NetTillerWorkerHost"/> runs on every finished orchestration and its children; the scheduled backup also scans the executions it left behind by continuing as new.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "FleetPins")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetPinsContainerLabTests(FleetPinsLab labFixture) : IClassFixture<FleetPinsLab>
{
	private static readonly DeviceRetryPolicyV2 _singleAttempt = new() { MaxAttempts = 1 };

	/// <summary>Three attempts a second apart: if a rejected host key were retried, the history would show the extra attempts and their timers.</summary>
	private static readonly DeviceRetryPolicyV2 _threeQuickAttempts = new() { MaxAttempts = 3, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(1) };

	private static readonly TimeSpan _historyTimeout = TimeSpan.FromSeconds(120);

	/// <summary>
	/// With a pin for every endpoint (each under its own <c>host:port</c> key, each a different fingerprint) a strict fleet connects to every node and each node answers with its own name.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_StrictPinForEveryEndpoint_ConnectsToEveryNode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		NetTillerOptions options = labFixture.StrictOptions(lab, pins);
		SshOptions ssh = LabSshSettings.For(options);

		Assert.Equal(SshHostKeyVerificationMode.Strict, ssh.HostKeyVerification);
		Assert.Equal(3, ssh.HostKeyFingerprints.Count);
		Assert.Equal(3, ssh.HostKeyFingerprints.Values.Distinct(StringComparer.Ordinal).Count());
		Assert.All(ssh.HostKeyFingerprints.Keys, static key => Assert.Contains(':', key));

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(options, cancellationToken);
		(OrchestrationState state, FleetSummaryV2 summary) = await RunHostNamesAsync(host, FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes), _singleAttempt, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.False(summary.Aborted);
		Assert.All(summary.Devices, entry =>
		{
			Assert.Equal(nameof(DeviceOutcome.Succeeded), entry.Outcome);
			Assert.Null(entry.ErrorCode);
			Assert.Equal(entry.Name, Assert.Single(entry.Commands!.Results).Output?.Trim());
		});
	}

	/// <summary>
	/// One node's pin is wrong (it is the real, well-formed fingerprint of ANOTHER node): only that node fails, with <c>HostKeyRejected</c>; the others succeed, the fleet is not aborted, and the rejection is not
	/// retried (one attempt on the rejected node, no retry timer anywhere), although the retry policy allows three attempts.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_WrongPinOnOneNode_FailsOnlyThatNodeWithTheNonRetriableHostKeyCode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		Assert.NotEqual(pins["n1"], pins["n2"]);
		pins["n2"] = pins["n1"];

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.StrictOptions(lab, pins), cancellationToken);
		(OrchestrationState state, FleetSummaryV2 summary) = await RunHostNamesAsync(host, FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes), _threeQuickAttempts, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.False(summary.Aborted);
		Assert.Equal(["n1", "n2", "n3"], summary.Devices.Select(static entry => entry.Name));
		FleetDeviceEntryV2 rejected = Assert.Single(summary.Devices, static entry => entry.Failed);
		Assert.Equal("n2", rejected.Name);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, rejected.ErrorCode);
		Assert.True(NetTillerFailure.IsNonRetriableCode(rejected.ErrorCode));
		Assert.Null(rejected.Commands);
		Assert.All(summary.Devices.Where(static entry => !entry.Failed), entry => Assert.Equal(entry.Name, Assert.Single(entry.Commands!.Results).Output?.Trim()));

		// Not retried: one SendBatch attempt per node (three in all) and no retry timer in the whole tree.
		(int attempts, int timers) = await FleetLabs.CountAttemptsAndTimersAsync(host, state.OrchestrationInstance.InstanceId);
		Assert.Equal(3, attempts);
		Assert.Equal(0, timers);
	}

	/// <summary>
	/// Under <c>Strict</c> an endpoint without a pin is refused before a connection is made, with the same non-retriable code, while the pinned endpoints work: a pin of another endpoint (or no bare-host pin) never
	/// stands in for it.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_NoPinForOneEndpoint_FailsOnlyThatNodeWithTheHostKeyCode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		_ = pins.Remove("n3");

		NetTillerOptions options = labFixture.StrictOptions(lab, pins);
		SshOptions ssh = LabSshSettings.For(options);
		Assert.Equal(2, ssh.HostKeyFingerprints.Count);
		Assert.All(ssh.HostKeyFingerprints.Keys, static key => Assert.Contains(':', key));

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(options, cancellationToken);
		(OrchestrationState state, FleetSummaryV2 summary) = await RunHostNamesAsync(host, FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes), _threeQuickAttempts, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.Equal(2, summary.Succeeded);
		FleetDeviceEntryV2 unpinned = Assert.Single(summary.Devices, static entry => entry.Failed);
		Assert.Equal("n3", unpinned.Name);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, unpinned.ErrorCode);
		(int attempts, int timers) = await FleetLabs.CountAttemptsAndTimersAsync(host, state.OrchestrationInstance.InstanceId);
		Assert.Equal(3, attempts);
		Assert.Equal(0, timers);
	}

	/// <summary>
	/// Drift over real files: the configuration of two of the three nodes is edited with <c>exec</c> between two backups, and the second backup (given the first one's hashes) marks exactly those two nodes changed.
	/// </summary>
	[Fact]
	public async Task FleetBackupAsync_ConfigurationsEditedOnTwoOfThreeNodes_MarksExactlyThoseChanged()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		foreach (string node in FleetPinsLab.FleetNodes)
		{
			await FleetLabs.SeedConfigAsync(lab, node, FleetPinsLab.DRIFT_FILE, revision: 1, cancellationToken);
		}

		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		await using NetTillerWorkerHost host = await FleetLabs.StartHostAsync(labFixture.StrictOptions(lab, pins), $"cat {FleetPinsLab.DRIFT_FILE}", cancellationToken);
		List<DeviceTargetV2> targets = FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes);

		FleetSummaryV2 baseline = await BackupAsync(host, targets, [], cancellationToken);
		Assert.Equal(3, baseline.Succeeded);
		Dictionary<string, string> hashes = baseline.Devices.ToDictionary(static entry => entry.Name, static entry => entry.AfterSha256!, StringComparer.Ordinal);

		// Edit n1 and n3 (k = 2 of N = 3).
		_ = await FleetLabs.ShellOrFailAsync(lab, "n1", $"echo revision 2 >> {FleetPinsLab.DRIFT_FILE}", cancellationToken);
		_ = await FleetLabs.ShellOrFailAsync(lab, "n3", $"echo revision 2 >> {FleetPinsLab.DRIFT_FILE}", cancellationToken);
		FleetSummaryV2 drifted = await BackupAsync(host, targets, hashes, cancellationToken);

		Assert.Equal(["n1", "n3"], drifted.Devices.Where(static entry => entry.Changed == true).Select(static entry => entry.Name));
		FleetDeviceEntryV2 untouched = Assert.Single(drifted.Devices, static entry => entry.Name == "n2");
		Assert.False(untouched.Changed);
		Assert.Equal(hashes["n2"], untouched.AfterSha256);
		foreach (string node in (string[])["n1", "n3"])
		{
			FleetDeviceEntryV2 entry = Assert.Single(drifted.Devices, device => device.Name == node);
			Assert.Equal(hashes[node], entry.BeforeSha256);
			Assert.NotEqual(hashes[node], entry.AfterSha256);
		}
	}

	/// <summary>
	/// The scheduled backup (the first integration test of it): it backs the fleet up, waits on a durable timer, continues as new with the hashes, and backs up again. The test changes one node's file when the history
	/// shows the first iteration finished (and the timer running), so the second iteration, which is the final result, reports exactly that node as changed and the others as unchanged against the first iteration.
	/// </summary>
	[Fact]
	public async Task FleetScheduledBackupAsync_NodeChangedBetweenTheIterations_SecondIterationReportsOnlyThatChange()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		foreach (string node in FleetPinsLab.FleetNodes)
		{
			await FleetLabs.SeedConfigAsync(lab, node, FleetPinsLab.SCHEDULE_FILE, revision: 1, cancellationToken);
		}

		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		await using NetTillerWorkerHost host = await FleetLabs.StartHostAsync(labFixture.StrictOptions(lab, pins), $"cat {FleetPinsLab.SCHEDULE_FILE}", cancellationToken);
		FleetScheduledBackupInputV2 input = new(FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes))
		{
			Interval = TimeSpan.FromSeconds(10),
			MaxIterations = 2,
			Retry = _singleAttempt,
		};

		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_FLEET_SCHEDULED_BACKUP_NAME, NetTillerDTFxConstants.ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input);

		// The first iteration's backup child has finished (it has read every node) and the timer to the second one is running: only now change a node.
		ClabHistory firstIteration = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_FLEET_BACKUP_NAME) >= 1 && history.Count(ClabHistory.TIMER_CREATED) >= 1,
			_historyTimeout,
			"the first backup iteration to finish and its timer to start",
			cancellationToken);
		DateTimeOffset fireAt = TimerFireTime(firstIteration);
		_ = await FleetLabs.ShellOrFailAsync(lab, "n2", $"echo revision 2 >> {FleetPinsLab.SCHEDULE_FILE}", cancellationToken);
		Assert.True(DateTimeOffset.UtcNow < fireAt, $"The change to n2 finished at {DateTimeOffset.UtcNow:O}, after the timer to the second iteration fired at {fireAt:O}: the test lost its race, so the second iteration's result would prove nothing.");

		(OrchestrationState state, FleetResultV2? result) = await host.WaitAsync<FleetResultV2>(instance, cancellationToken: cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		FleetSummaryV2 summary = result!.Summary;
		Assert.Equal(3, summary.Succeeded);
		Assert.False(summary.Aborted);

		// The second iteration compared with the first one's hashes (carried through the continue-as-new): n2 changed, the others did not.
		Assert.Equal(["n2"], summary.Devices.Where(static entry => entry.Changed == true).Select(static entry => entry.Name));
		FleetDeviceEntryV2 n2 = Assert.Single(summary.Devices, static entry => entry.Name == "n2");
		Assert.NotNull(n2.BeforeSha256);
		Assert.NotEqual(n2.BeforeSha256, n2.AfterSha256);
		Assert.All(summary.Devices.Where(static entry => entry.Name != "n2"), entry =>
		{
			Assert.False(entry.Changed);
			Assert.NotNull(entry.BeforeSha256);
			Assert.Equal(entry.BeforeSha256, entry.AfterSha256);
		});

		// Two executions of the same instance: the first continued as new, the second completed.
		IList<OrchestrationState> executions = await host.Client.GetOrchestrationStateAsync(instance.InstanceId, allExecutions: true);
		Assert.Equal(2, executions.Count);
		_ = Assert.Single(executions, static execution => execution.OrchestrationStatus == OrchestrationStatus.ContinuedAsNew);
		_ = Assert.Single(executions, static execution => execution.OrchestrationStatus == OrchestrationStatus.Completed);

		await AssertEarlierExecutionsAreCleanAsync(host, instance.InstanceId, executions);
	}

	/// <summary>
	/// A strict-pinned fleet whose canary cannot make the change: n1 holds a directory where the change writes a file, so the rollout halts at the canary (<c>CanaryHalted</c>, <c>ConfigRejected</c>) and n2 and n3 are
	/// never contacted.
	/// </summary>
	[Fact]
	public async Task FleetPushAsync_CanaryThatRejectsTheChangeInAStrictPinnedDomain_HaltsAndLeavesTheOtherNodesUntouched()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		_ = await FleetLabs.ShellOrFailAsync(lab, "n1", $"mkdir -p {FleetPinsLab.CANARY_FILE}", cancellationToken);
		Assert.True(await FleetLabs.IsDirectoryAsync(lab, "n1", FleetPinsLab.CANARY_FILE, cancellationToken));
		foreach (string node in (string[])["n2", "n3"])
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, FleetPinsLab.CANARY_FILE, cancellationToken), $"{FleetPinsLab.CANARY_FILE} must not exist on {node} before the push.");
		}

		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, FleetPinsLab.FleetNodes, cancellationToken);
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.StrictOptions(lab, pins), cancellationToken);
		ConfigChangeV2 change = new([$"echo v1 > {FleetPinsLab.CANARY_FILE}"])
		{
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.SaveIfSupported,
			ErrorPattern = "Is a directory",
		};
		FleetPushInputV2 input = new(FleetPinsLab.Targets(lab, FleetPinsLab.FleetNodes), change) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = _singleAttempt };

		(OrchestrationState state, FleetPushResultV2? result) = await host.RunAsync<FleetPushInputV2, FleetPushResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.CanaryHalted);
		Assert.True(result.Summary.Aborted);
		Assert.Equal("Canary device 'n1' failed with ConfigRejected.", result.Summary.AbortReason);
		Assert.Equal(2, result.Summary.NotAttempted);
		FleetDeviceEntryV2 canary = Assert.Single(result.Summary.Devices);
		Assert.Equal("n1", canary.Name);
		Assert.Equal(nameof(ConfigPushOutcome.Failed), canary.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, canary.ErrorCode);

		ClabHistory? history = await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId);
		Assert.NotNull(history);
		Assert.Single(history!.ChildInstanceIds);
		foreach (string node in (string[])["n2", "n3"])
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, FleetPinsLab.CANARY_FILE, cancellationToken), $"{FleetPinsLab.CANARY_FILE} must not exist on {node} after the halted rollout.");
		}
	}

	/// <summary>
	/// Host key rotation on ONE node of a strict-pinned fleet: the pinned fleet works; then n4's SSH host keys are replaced (new keys, <c>sshd</c> re-executed, the new key served); the fleet with the OLD pins fails
	/// only on n4, with the non-retriable <c>HostKeyRejected</c>, while the other nodes succeed; after the fingerprint is read again from n4 and pinned, the whole fleet succeeds.
	/// </summary>
	[Fact]
	public async Task FleetRunAsync_HostKeysReplacedOnOneNode_RejectsOnlyThatNodeUntilItIsPinnedAgain()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		List<string> nodes = [.. FleetPinsLab.FleetNodes, FleetPinsLab.ROTATED_NODE];
		List<DeviceTargetV2> targets = FleetPinsLab.Targets(lab, nodes);
		Dictionary<string, string> pins = await FleetPinsLab.ReadPinsAsync(lab, nodes, cancellationToken);
		string oldFingerprint = pins[FleetPinsLab.ROTATED_NODE];

		// Before the rotation the whole fleet is accepted with these pins.
		await using (NetTillerWorkerHost before = await NetTillerWorkerHost.StartAsync(labFixture.StrictOptions(lab, pins), cancellationToken))
		{
			(_, FleetSummaryV2 baseline) = await RunHostNamesAsync(before, targets, _threeQuickAttempts, cancellationToken);
			Assert.Equal(4, baseline.Succeeded);
		}

		// Replace n4's host keys and wait until its sshd really serves the new one.
		await FleetLabs.RotateHostKeysAsync(lab, FleetPinsLab.ROTATED_NODE, cancellationToken);
		string newFingerprint = await ClabLabs.ReadFingerprintAsync(lab, FleetPinsLab.ROTATED_NODE, cancellationToken: cancellationToken);
		Assert.NotEqual(oldFingerprint, newFingerprint);
		_ = await FleetLabs.WaitForServedFingerprintAsync(lab, FleetPinsLab.ROTATED_NODE, newFingerprint, cancellationToken);

		// The old pins now fail n4 and only n4.
		await using (NetTillerWorkerHost stale = await NetTillerWorkerHost.StartAsync(labFixture.StrictOptions(lab, pins), cancellationToken))
		{
			(OrchestrationState state, FleetSummaryV2 rejected) = await RunHostNamesAsync(stale, targets, _threeQuickAttempts, cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.Equal(3, rejected.Succeeded);
			Assert.Equal(1, rejected.Failed);
			Assert.False(rejected.Aborted);
			FleetDeviceEntryV2 failed = Assert.Single(rejected.Devices, static entry => entry.Failed);
			Assert.Equal(FleetPinsLab.ROTATED_NODE, failed.Name);
			Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, failed.ErrorCode);
			Assert.True(NetTillerFailure.IsNonRetriableCode(failed.ErrorCode));
			Assert.All(rejected.Devices.Where(static entry => !entry.Failed), entry => Assert.Equal(entry.Name, Assert.Single(entry.Commands!.Results).Output?.Trim()));
			(int attempts, int timers) = await FleetLabs.CountAttemptsAndTimersAsync(stale, state.OrchestrationInstance.InstanceId);
			Assert.Equal(4, attempts);
			Assert.Equal(0, timers);
		}

		// Pinned again with the fingerprint read from the node, the fleet is whole.
		pins[FleetPinsLab.ROTATED_NODE] = newFingerprint;
		await using NetTillerWorkerHost repinned = await NetTillerWorkerHost.StartAsync(labFixture.StrictOptions(lab, pins), cancellationToken);
		(OrchestrationState repinnedState, FleetSummaryV2 healed) = await RunHostNamesAsync(repinned, targets, _threeQuickAttempts, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, repinnedState.OrchestrationStatus);
		Assert.Equal(4, healed.Succeeded);
		Assert.Equal(0, healed.Failed);
		Assert.Equal(FleetPinsLab.ROTATED_NODE, healed.Devices[^1].Name);
		Assert.Equal(FleetPinsLab.ROTATED_NODE, Assert.Single(healed.Devices[^1].Commands!.Results).Output?.Trim());
	}

	private static async Task<(OrchestrationState State, FleetSummaryV2 Summary)> RunHostNamesAsync(NetTillerWorkerHost host, IReadOnlyList<DeviceTargetV2> targets, DeviceRetryPolicyV2 retry, CancellationToken cancellationToken)
	{
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["hostname"])) { IncludeOutputs = true, Retry = retry };
		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetRunInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.Equal(targets.Select(static target => target.Name), result!.Summary.Devices.Select(static entry => entry.Name));
		return (state, result.Summary);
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

	/// <summary>Reads the moment a <c>TimerCreated</c> event of a history fires.</summary>
	private static DateTimeOffset TimerFireTime(ClabHistory history)
	{
		ClabHistory.Entry timer = history.Events.First(static entry => entry.Type == ClabHistory.TIMER_CREATED);
		using JsonDocument document = JsonDocument.Parse(timer.Json);
		foreach (JsonProperty property in document.RootElement.EnumerateObject())
		{
			if (string.Equals(property.Name, "fireAt", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
			{
				return property.Value.GetDateTimeOffset();
			}
		}

		Assert.Fail($"The TimerCreated event has no fireAt: {timer.Json}");
		return default;
	}

	/// <summary>
	/// The host's own scan covers the latest execution of an instance and its children; an instance that continues as new leaves earlier executions, and children of those, behind. Scans them too.
	/// </summary>
	private static async Task AssertEarlierExecutionsAreCleanAsync(NetTillerWorkerHost host, string instanceId, IEnumerable<OrchestrationState> executions)
	{
		IReadOnlyList<string> secrets = host.Secrets;
		foreach (OrchestrationState execution in executions.Where(static execution => execution.OrchestrationStatus == OrchestrationStatus.ContinuedAsNew))
		{
			ClabHistory history = ClabHistory.Parse(await host.Client.GetOrchestrationHistoryAsync(execution.OrchestrationInstance));
			string what = $"execution {execution.OrchestrationInstance.ExecutionId} of {instanceId}";
			ClabSecretScan.AssertClean($"the history of {what}", history.Json, secrets);
			ClabSecretScan.AssertClean($"the input of {what}", execution.Input, secrets);
			ClabSecretScan.AssertClean($"the output of {what}", execution.Output, secrets);
			ClabSecretScan.AssertClean($"the status of {what}", execution.Status, secrets);

			foreach (string child in history.ChildInstanceIds)
			{
				foreach ((OrchestrationState node, ClabHistory childHistory) in await host.GetTreeAsync(child))
				{
					string id = node.OrchestrationInstance.InstanceId;
					ClabSecretScan.AssertClean($"the history of {id}, a descendant of {what}", childHistory.Json, secrets);
					ClabSecretScan.AssertClean($"the input of {id}, a descendant of {what}", node.Input, secrets);
					ClabSecretScan.AssertClean($"the output of {id}, a descendant of {what}", node.Output, secrets);
					ClabSecretScan.AssertClean($"the status of {id}, a descendant of {what}", node.Status, secrets);
				}
			}
		}
	}
}
