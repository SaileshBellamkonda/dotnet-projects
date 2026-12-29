// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// One table of configurations, rule packs and fleets with the results that both engines have to give. The expected
/// values are those of the step and workflow tests of the pack: a Durable Task test may not reference them, so a change
/// there has to be made here too.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceParityTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	private const string DEVICE = "edge-1";

	private static readonly DeviceRetryPolicyV2 _once = new() { MaxAttempts = 1 };

	/// <summary>Gets a change to the sample configuration, with the rules that pass and the ids of those that fail.</summary>
	public static TheoryData<string, string, int, string[]> Configurations => new()
	{
		{ SampleConfiguration.TELNET_LINE, SampleConfiguration.TELNET_LINE, 1, [SampleConfiguration.NO_TELNET] },
		{ SampleConfiguration.TELNET_LINE, " transport input ssh", 2, [] },
		{ "service password-encryption\r\n", "", 0, [SampleConfiguration.ENCRYPTION, SampleConfiguration.NO_TELNET] },
	};

	/// <summary>Gets the filters of a listing, with the names it gives.</summary>
	public static TheoryData<string[], string[], string[], string[]> Filters => new()
	{
		{ [], [], [], ["match", "no-attributes", "other-role", "other-site", "other-tag"] },
		{ ["AMS", "lon"], ["Edge"], ["wan", "dmz"], ["match"] },
		{ ["fra"], [], [], ["other-site"] },
		{ [], ["core"], ["wan"], ["other-role"] },
	};

	[Theory]
	[MemberData(nameof(Configurations))]
	public async Task Scan_OfAConfiguration_GivesTheResultOfTheSteps(string line, string replacement, int passed, string[] failed)
	{
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(failed);

		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry(DEVICE))]);
		host.DefaultFleet.DefaultConfiguration = SampleConfiguration.TEXT.Replace(line, replacement, StringComparison.Ordinal);

		ComplianceScanV1 scan = (await host.Activities().ScanAsync(
			new(ComplianceActivityHost.SOURCE, DEVICE, "key") { RulePackId = SampleConfiguration.RULE_PACK })).Scan;

		Assert.Equal(ComplianceCaptureStatus.Added, scan.Capture);
		Assert.Equal(ComplianceDriftStatus.NoBaseline, scan.Drift);
		Assert.Equal(new ComplianceRuleCountsV1(passed, failed.Length, NotApplicable: 0, Error: 0), scan.Rules);
		Assert.Equal(failed, scan.FailedRuleIds);
	}

	[Theory]
	[MemberData(nameof(Filters))]
	public async Task ListDevices_OfAFleet_GivesTheDevicesOfTheSteps(string[] sites, string[] roles, string[] tags, string[] names)
	{
		ListInventorySource source = new(
			ComplianceActivityHost.SOURCE,
			ComplianceActivityHost.Entry("match", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab, WAN")]),
			ComplianceActivityHost.Entry("other-site", attributes: [("site", "fra"), ("role", "edge"), ("tags", "wan")]),
			ComplianceActivityHost.Entry("other-role", attributes: [("site", "ams"), ("role", "core"), ("tags", "wan")]),
			ComplianceActivityHost.Entry("other-tag", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab")]),
			ComplianceActivityHost.Entry("no-attributes"));
		await using ComplianceActivityHost host = new([source]);

		ComplianceListDevicesActivityResultV1 result = await host.Activities().ListDevicesAsync(
			new(ComplianceActivityHost.SOURCE) { Sites = sites, Roles = roles, Tags = tags });

		Assert.Equal(names, result.Devices.Select(static device => device.Name).Order(StringComparer.Ordinal));
	}

	// The device, the fleet and the scheduled orchestration have to report a device that refuses in the same way.
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Orchestrations_WithADeviceThatRefuses_ReportTheSameOutcome()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ListInventorySource source = new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry(DEVICE));
		await using ComplianceOrchestrationHost host = await ComplianceOrchestrationHost.StartAsync([source], ct);
		host.Host.DefaultFleet.Refuse(ComplianceActivityHost.HostOf(DEVICE));

		ComplianceDeviceScanResultV1 device = await host.ResultOfAsync<ComplianceDeviceScanResultV1>(
			ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, DEVICE) { Retry = _once },
			ct);
		ComplianceFleetScanResultV1 fleet = await host.ResultOfAsync<ComplianceFleetScanResultV1>(
			ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME,
			new ComplianceFleetScanInputV1(ComplianceActivityHost.SOURCE) { Retry = _once },
			ct);
		ComplianceFleetScanResultV1 scheduled = await host.ResultOfAsync<ComplianceFleetScanResultV1>(
			ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_NAME,
			new ComplianceFleetScheduledScanInputV1(ComplianceActivityHost.SOURCE) { Retry = _once, MaxIterations = 1 },
			ct);

		ComplianceDeviceOutcomeV1 expected = new(DEVICE, DeviceOutcome.Failed) { ErrorCode = DeviceErrorCodes.CONNECT_FAILED };
		Assert.Equal(expected, device.Device);
		Assert.Equal(expected, Assert.Single(fleet.Summary.Devices));
		Assert.Equal(expected, Assert.Single(scheduled.Summary.Devices));
		Assert.Equal((1, 0, 1, false), (fleet.Summary.Total, fleet.Summary.Succeeded, fleet.Summary.Failed, fleet.Summary.Aborted));
		Assert.Equal((1, 0, 1, false), (scheduled.Summary.Total, scheduled.Summary.Succeeded, scheduled.Summary.Failed, scheduled.Summary.Aborted));
	}

	/// <summary>
	/// The one known difference. A workflow fails a step that no worker registered, and reports the device as failed with
	/// <c>Unknown</c>. The Durable Task engine keeps the activity queued until a worker takes it, so the orchestration
	/// waits. Nothing reaches the device in either case.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceScan_OfADomainThatNoWorkerRegistered_WaitsAndOpensNoSession()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ListInventorySource source = new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry(DEVICE, "nowhere"));
		await using ComplianceOrchestrationHost host = await ComplianceOrchestrationHost.StartAsync([source], ct);

		(OrchestrationState state, IReadOnlyList<HistoryEvent> history) = await host.RunForAsync(
			ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME,
			new ComplianceDeviceScanInputV1(ComplianceActivityHost.SOURCE, DEVICE) { CredentialDomain = "nowhere" },
			TimeSpan.FromSeconds(5),
			ct);

		Assert.Equal(OrchestrationStatus.Running, state.OrchestrationStatus);
		Assert.Equal("nowhere/ManagementCompliance/ReadBaseline", Assert.Single(history.OfType<TaskScheduledEvent>()).Name);
		Assert.Empty(history.OfType<TaskFailedEvent>());
		Assert.Empty(host.Host.DefaultFleet.Sessions);
		Assert.Empty(host.Host.BranchFleet.Sessions);
	}
}
