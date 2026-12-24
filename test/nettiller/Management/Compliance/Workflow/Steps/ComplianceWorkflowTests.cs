// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// The three workflows run by a worker, with a device that refuses its connection, and their histories: what they hold,
/// and whether the bodies replay them.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceWorkflowTests(PostgreSqlContainerFixture postgres) : IClassFixture<PostgreSqlContainerFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	// A device that refuses is asked once, so that a test does not wait for the pauses between attempts.
	private static readonly DeviceRetryPolicyV2 _once = new() { MaxAttempts = 1 };

	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceScan_OfADeviceThatAnswersAndOfOneThatRefuses_ReportsEach()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);

		(_, ComplianceDeviceScanResultV1 scanned) = await host.RunAsync<ComplianceDeviceScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceStepHost.SOURCE, "edge-1") { RulePackId = SampleConfiguration.RULE_PACK, IncludeEvidence = true, Retry = _once },
			ct);
		(_, ComplianceDeviceScanResultV1 refused) = await host.RunAsync<ComplianceDeviceScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceStepHost.SOURCE, "edge-3") { Retry = _once },
			ct);

		Assert.Equal(DeviceOutcome.Succeeded, scanned.Device.Outcome);
		Assert.Equal([SampleConfiguration.NO_TELNET], scanned.Device.Scan?.FailedRuleIds);
		Assert.Empty(scanned.Device.Scan!.Evidence);
		Assert.Equal(DeviceOutcome.Failed, refused.Device.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, refused.Device.ErrorCode);
		Assert.Null(refused.Device.Scan);

		await AssertHistoriesAsync(host, ct);
	}

	// The first attempt archives the new configuration and then fails in the sink, so the archive tells the second attempt
	// that nothing is new. The scan still has to say that it added a version.
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceScan_WhoseFirstAttemptFailsAfterTheCapture_StillReportsTheNewVersion()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);
		host.Sink().FailNext = true;

		(_, ComplianceDeviceScanResultV1 result) = await host.RunAsync<ComplianceDeviceScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceStepHost.SOURCE, "edge-1")
			{
				Retry = new() { MaxAttempts = 2, FirstInterval = TimeSpan.FromSeconds(1) },
			},
			ct);

		Assert.False(host.Sink().FailNext);
		Assert.Equal(2, host.DefaultFleet.Sessions.Count);
		Assert.Equal(ComplianceCaptureStatus.Added, result.Device.Scan?.Capture);
		_ = await AssertHistoriesAsync(host, ct);
	}

	/// <summary>
	/// A device that refuses, and one whose domain no steps are registered for, fail alone. The run continues as new
	/// after two devices and carries what it has done.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScan_WithDevicesThatFail_ReportsThemAndScansTheRest()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);

		(_, ComplianceFleetScanResultV1 result) = await host.RunAsync<ComplianceFleetScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceStepHost.SOURCE)
			{
				RulePackId = SampleConfiguration.RULE_PACK,
				Retry = _once,
				MaxParallel = 2,
				ContinueAsNewEvery = 2,
			},
			ct);

		ComplianceFleetScanSummaryV1 summary = result.Summary;
		Assert.Equal((4, 2, 2, 0, false), (summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted));
		Assert.Equal(["edge-1", "edge-2", "edge-3", "edge-4"], summary.Devices.Select(static device => device.Device));
		Assert.Equal(
			[DeviceOutcome.Succeeded, DeviceOutcome.Succeeded, DeviceOutcome.Failed, DeviceOutcome.Failed],
			summary.Devices.Select(static device => device.Outcome));
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, summary.Devices[2].ErrorCode);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, summary.Devices[3].ErrorCode);
		Assert.Equal([SampleConfiguration.NO_TELNET], summary.Devices[1].Scan?.FailedRuleIds);

		// The device of the unregistered domain was never tried with the user of another domain.
		Assert.DoesNotContain(host.DefaultFleet.Sessions.Concat(host.BranchFleet.Sessions), static session => session.Host == ComplianceStepHost.HostOf("edge-4"));
		Assert.All(host.BranchFleet.Sessions, static session => Assert.Equal(ComplianceStepHost.BRANCH_USER, session.Username));

		string[] keys = [Assert.Single(host.Sink().Published).Key, Assert.Single(host.Sink(ComplianceStepHost.BRANCH).Published).Key];
		Assert.All(keys, static key => Assert.Matches("^[0-9a-f]{64}$", key));
		Assert.NotEqual(keys[0], keys[1]);

		IReadOnlyList<IReadOnlyList<WorkflowEvent>> histories = await AssertHistoriesAsync(host, ct);
		Assert.Contains(histories, static history => history.OfType<ExecutionStartedRecord>().Single().Input!.Contains("\"progress\"", StringComparison.Ordinal));
	}

	// Each execution after the first has to be accepted as a continuation, and pass that on to the next.
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScan_ThatContinuesMoreThanOnce_ReportsEveryDevice()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);

		(_, ComplianceFleetScanResultV1 result) = await host.RunAsync<ComplianceFleetScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceStepHost.SOURCE) { Retry = _once, MaxParallel = 1, ContinueAsNewEvery = 1 },
			ct);

		Assert.Equal(["edge-1", "edge-2", "edge-3", "edge-4"], result.Summary.Devices.Select(static device => device.Device));
		_ = await AssertHistoriesAsync(host, ct);
	}

	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScan_ThatDoesNotContinueAfterAFailure_StopsAndCountsTheRest()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);

		(_, ComplianceFleetScanResultV1 result) = await host.RunAsync<ComplianceFleetScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceStepHost.SOURCE) { Tags = ["refused"], Retry = _once, MaxParallel = 1, ContinueOnDeviceFailure = false },
			ct);

		ComplianceFleetScanSummaryV1 summary = result.Summary;
		Assert.Equal((2, 0, 1, 1, true), (summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted));
		_ = await AssertHistoriesAsync(host, ct);
	}

	/// <summary>
	/// Each round starts over with a new history, lists again and scans under keys of its own. A device that has not
	/// changed adds no version in the second round.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScheduledScan_OverTwoRounds_ContinuesAsNewAndScansEachRound()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceWorkflowHost host = await StartAsync(ct);

		(string instanceId, ComplianceFleetScanResultV1 result) = await host.RunAsync<ComplianceFleetScanResultV1>(
			ComplianceWorkflowConstants.WORKFLOW_FLEET_SCHEDULED_SCAN_NAME,
			new ComplianceFleetScheduledScanInputV1(ComplianceStepHost.SOURCE)
			{
				Retry = _once,
				Interval = TimeSpan.FromSeconds(1),
				MaxIterations = 2,
			},
			ct);

		Assert.Equal((4, 2, 2), (result.Summary.Total, result.Summary.Succeeded, result.Summary.Failed));
		Assert.Equal(ComplianceCaptureStatus.Unchanged, result.Summary.Devices[0].Scan?.Capture);
		string[] keys = [.. host.Sink().Published.Select(static published => published.Key)];
		Assert.Equal(2, keys.Length);
		Assert.NotEqual(keys[0], keys[1]);

		IReadOnlyList<IReadOnlyList<WorkflowEvent>> histories = await AssertHistoriesAsync(host, ct);
		Assert.Equal(2, histories.SelectMany(static history => history.OfType<StepScheduledRecord>())
			.Count(static step => step.Name == ComplianceWorkflowConstants.STEP_LIST_DEVICES_NAME));
		Assert.Contains(
			histories.Select(static history => history.OfType<ExecutionStartedRecord>().Single()),
			started => started.Instance?.InstanceId == instanceId && started.Input!.Contains("\"iteration\":1", StringComparison.Ordinal));
	}

	// Nothing that the run stored may hold a line of a configuration, a secret or the address of a device, and every
	// finished execution has to replay to the same end.
	private static async Task<IReadOnlyList<IReadOnlyList<WorkflowEvent>>> AssertHistoriesAsync(ComplianceWorkflowHost host, CancellationToken cancellationToken)
	{
		string[] forbidden =
		[
			"transport input", "snmp-server", "branch-token", "service password-encryption", "line vty", "hostname edge",
			SampleConfiguration.COMMUNITY, SampleConfiguration.BRANCH_TOKEN, ".example.com",
			ComplianceStepHost.DEFAULT_PASSWORD, ComplianceStepHost.BRANCH_PASSWORD,
		];
		List<string> rows = [];
		foreach (string table in (string[])["history", "instances", "executions"])
		{
			List<string> found = await host.RowsAsync(table, cancellationToken);
			Assert.NotEmpty(found);
			rows.AddRange(found);
		}

		// The rows do hold what the run is expected to keep, so finding none of the rest says something.
		Assert.Contains(rows, static row => row.Contains("edge-", StringComparison.Ordinal));
		Assert.All(forbidden, text => Assert.DoesNotContain(rows, row => row.Contains(text, StringComparison.OrdinalIgnoreCase)));

		RecordingWorkerBuilder builder = new();
		_ = builder.AddNetTillerManagementComplianceSteps();
		await using ServiceProvider provider = builder.Services.BuildServiceProvider();
		IReadOnlyList<IReadOnlyList<WorkflowEvent>> histories = await host.HistoriesAsync(cancellationToken);
		int replayed = 0;
		foreach (IReadOnlyList<WorkflowEvent> history in histories)
		{
			if (history.OfType<ExecutionCompletedRecord>().SingleOrDefault() is not { } recorded)
			{
				continue;
			}

			// Without its recorded end, the body has to replay every record and then ask for that same end.
			string name = history.OfType<ExecutionStartedRecord>().Single().Name!;
			WorkflowReplayState state = new(history.Where(static record => record is not ExecutionCompletedRecord));
			IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, builder.Definitions[name](provider)).Execute();

			CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
			Assert.Equal(recorded.Status, completion.Status);
			Assert.Equal(recorded.Result, completion.Result);
			replayed++;
		}

		Assert.True(replayed > 0, "No execution had a recorded end to replay.");
		return histories;
	}

	// A worker over four devices: edge-3 refuses its connection, and no steps are registered for the domain of edge-4.
	private async Task<ComplianceWorkflowHost> StartAsync(CancellationToken cancellationToken)
	{
		ListInventorySource source = new(
			ComplianceStepHost.SOURCE,
			ComplianceStepHost.Entry("edge-1"),
			ComplianceStepHost.Entry("edge-2", ComplianceStepHost.BRANCH),
			ComplianceStepHost.Entry("edge-3", attributes: [("tags", "refused")]),
			ComplianceStepHost.Entry("edge-4", "nowhere", attributes: [("tags", "refused")]));
		ComplianceWorkflowHost host = await ComplianceWorkflowHost.StartAsync(postgres.DataSource, [source], cancellationToken).ConfigureAwait(false);
		host.DefaultFleet.Refuse(ComplianceStepHost.HostOf("edge-3"));
		return host;
	}
}
