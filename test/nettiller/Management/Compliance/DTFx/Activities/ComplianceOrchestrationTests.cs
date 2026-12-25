// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// The three orchestrations run by a worker, with the cases that the workflow tests have: what each reports, and that
/// the stored history holds no configuration and replays to the same end (the host checks both for every run).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceOrchestrationTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	// A device that refuses is asked once, so that a test does not wait for the pauses between attempts.
	private static readonly DeviceRetryPolicyV2 _once = new() { MaxAttempts = 1 };

	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceScan_OfADeviceThatAnswersAndOfOneThatRefuses_ReportsEach()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		ComplianceDeviceScanResultV1 scanned = await host.ResultOfAsync<ComplianceDeviceScanResultV1>(
			ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, "edge-1") { RulePackId = SampleConfiguration.RULE_PACK, IncludeEvidence = true, Retry = _once }, ct);
		ComplianceDeviceScanResultV1 refused = await host.ResultOfAsync<ComplianceDeviceScanResultV1>(
			ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, "edge-3") { Retry = _once }, ct);

		Assert.Equal(DeviceOutcome.Succeeded, scanned.Device.Outcome);
		Assert.Equal([SampleConfiguration.NO_TELNET], scanned.Device.Scan?.FailedRuleIds);
		Assert.Empty(scanned.Device.Scan!.Evidence);
		Assert.Equal(DeviceOutcome.Failed, refused.Device.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, refused.Device.ErrorCode);
		Assert.Null(refused.Device.Scan);
	}

	// The first attempt archives the new configuration and then fails in the sink, so the archive tells the second attempt
	// that nothing is new. The scan still has to say that it added a version.
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceScan_WhoseFirstAttemptFailsAfterTheCapture_StillReportsTheNewVersion()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);
		host.Host.Sink().FailNext = true;

		ComplianceDeviceScanResultV1 result = await host.ResultOfAsync<ComplianceDeviceScanResultV1>(
			ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, "edge-1") { Retry = new() { MaxAttempts = 2, FirstInterval = TimeSpan.FromSeconds(1) } }, ct);

		Assert.False(host.Host.Sink().FailNext);
		Assert.Equal(2, host.Host.DefaultFleet.Sessions.Count);
		Assert.Equal(ComplianceCaptureStatus.Added, result.Device.Scan?.Capture);
	}

	/// <summary>A device that refuses fails alone, and each device is scanned by the activities of its own domain. The run continues as new after two devices and carries what it has done.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScan_WithADeviceThatFails_ReportsItAndScansTheRest()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		ComplianceFleetScanResultV1 result = await host.ResultOfAsync<ComplianceFleetScanResultV1>(
			ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { RulePackId = SampleConfiguration.RULE_PACK, Retry = _once, MaxParallel = 2, ContinueAsNewEvery = 2 }, ct);

		ComplianceFleetScanSummaryV1 summary = result.Summary;
		Assert.Equal((3, 2, 1, 0, false), (summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted));
		Assert.Equal(["edge-1", "edge-3", "edge-2"], summary.Devices.Select(static device => device.Device));
		Assert.Equal([DeviceOutcome.Succeeded, DeviceOutcome.Failed, DeviceOutcome.Succeeded], summary.Devices.Select(static device => device.Outcome));
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, summary.Devices[1].ErrorCode);
		Assert.Equal([SampleConfiguration.NO_TELNET], summary.Devices[2].Scan?.FailedRuleIds);
		Assert.All(host.Host.BranchFleet.Sessions, static session => Assert.Equal(ComplianceActivityHost.BRANCH_USER, session.Username));

		string[] keys = [Assert.Single(host.Host.Sink().Published).Key, Assert.Single(host.Host.Sink(ComplianceActivityHost.BRANCH).Published).Key];
		Assert.All(keys, static key => Assert.Matches("^[0-9a-f]{64}$", key));
		Assert.NotEqual(keys[0], keys[1]);
	}

	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScan_ThatDoesNotContinueAfterAFailure_StopsAndCountsTheRest()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		ComplianceFleetScanResultV1 result = await host.ResultOfAsync<ComplianceFleetScanResultV1>(
			ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { Roles = ["last"], Retry = _once, MaxParallel = 1, ContinueOnDeviceFailure = false }, ct);

		ComplianceFleetScanSummaryV1 summary = result.Summary;
		Assert.Equal((2, 0, 1, 1, true), (summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted));
	}

	/// <summary>Each round lists again and scans under keys of its own; an unchanged device adds no version in the second.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetScheduledScan_OverTwoRounds_ContinuesAsNewAndScansEachRound()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		ComplianceFleetScanResultV1 result = await host.ResultOfAsync<ComplianceFleetScanResultV1>(
			ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_NAME,
			new ComplianceFleetScheduledScanInputV1(ComplianceActivityHost.SOURCE) { Retry = _once, Interval = TimeSpan.FromSeconds(1), MaxIterations = 2 }, ct);

		Assert.Equal((3, 2, 1), (result.Summary.Total, result.Summary.Succeeded, result.Summary.Failed));
		Assert.Equal(ComplianceCaptureStatus.Unchanged, result.Summary.Devices[0].Scan?.Capture);
		string[] keys = [.. host.Host.Sink().Published.Select(static published => published.Key)];
		Assert.Equal(2, keys.Length);
		Assert.NotEqual(keys[0], keys[1]);
	}

	/// <summary>The listing goes to the activities of the domain that the input names.</summary>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData(null, "ManagementCompliance/ListDevices")]
	[InlineData(ComplianceActivityHost.BRANCH, "branch/ManagementCompliance/ListDevices")]
	public async Task FleetScan_ListsTheInventoryWithTheActivitiesOfTheDomainItIsGiven(string? domain, string activity)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		(_, IReadOnlyList<HistoryEvent> history, _) = await host.RunAsync(
			ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME,
			ComplianceActivityConstants.ORCH_FLEET_SCAN_VERSION,
			new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { ListingDomain = domain, Retry = _once },
			ct);

		Assert.Equal(activity, history.OfType<TaskScheduledEvent>().First().Name);
	}

	/// <summary>An input that cannot be run fails the orchestration before it schedules anything.</summary>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(InvalidInputs))]
	public async Task Orchestration_WithAnInvalidInput_FailsAndSchedulesNothing(string name, object input)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await using ComplianceOrchestrationHost host = await StartAsync(ct);

		(OrchestrationState state, IReadOnlyList<HistoryEvent> history, _) = await host.RunAsync(name, "V1", input, ct);

		Assert.Equal(OrchestrationStatus.Failed, state.OrchestrationStatus);
		Assert.Empty(history.OfType<TaskScheduledEvent>());
		Assert.Empty(history.OfType<SubOrchestrationInstanceCreatedEvent>());
	}

	/// <summary>Gets an orchestration and an input it has to refuse.</summary>
	public static TheoryData<string, object> InvalidInputs => new()
	{
		{ ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME, new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, " ") },
		{ ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME, new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { MaxParallel = 0 } },
		{ ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME, new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { Devices = [] } },
		{ ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME, new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { Progress = new(1, []) } },
		{ ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_NAME, new ComplianceFleetScheduledScanInputV1(ComplianceActivityHost.SOURCE) { Interval = TimeSpan.Zero } },
	};

	// Three devices: edge-2 belongs to the second domain and edge-3 refuses its connection.
	private static async Task<ComplianceOrchestrationHost> StartAsync(CancellationToken cancellationToken)
	{
		ListInventorySource source = new(
			ComplianceActivityHost.SOURCE,
			ComplianceActivityHost.Entry("edge-1"),
			ComplianceActivityHost.Entry("edge-3", attributes: [("role", "last")]),
			ComplianceActivityHost.Entry("edge-2", ComplianceActivityHost.BRANCH, attributes: [("role", "last")]));
		ComplianceOrchestrationHost host = await ComplianceOrchestrationHost.StartAsync([source], cancellationToken).ConfigureAwait(false);
		host.Host.DefaultFleet.Refuse(ComplianceActivityHost.HostOf("edge-3"));
		return host;
	}
}
