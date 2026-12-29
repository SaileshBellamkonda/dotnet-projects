// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using GoldBull.NetTiller.Management.Archive;

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// Pins what an orchestration history holds: the names and versions of the activities and orchestrations, and the JSON
/// of every request, input and result. The two engines may not reference each other's contracts, so the expected JSON
/// here is a copy of what the workflow contract tests pin, and a change to one side has to be made on both.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceActivityContractTests
{
	private const string PACK = "ManagementCompliance";

	private const string SCAN_JSON = """
		{
			"capture": "Added",
			"archiveVersionId": "v2",
			"drift": "Changed",
			"addedCount": 3,
			"removedCount": 1,
			"rules": { "passed": 4, "failed": 2, "notApplicable": 1, "error": 5 },
			"failedRuleIds": ["ssh-v2", "no-telnet"],
			"evidence": [{ "ruleId": "no-telnet", "lineNumber": 7, "line": "transport input telnet" }]
		}
		""";

	private const string OUTCOME_JSON = $$"""{ "device": "edge-1", "outcome": "Succeeded", "credentialDomain": "lab", "errorCode": "Code", "scan": {{SCAN_JSON}} }""";

	private const string RETRY_JSON = """{ "maxAttempts": 2, "firstInterval": "00:00:01", "backoffCoefficient": 1.5, "maxInterval": "00:00:09" }""";

	private const string OPTIONS_JSON = $$"""
		"sites": ["ams"], "roles": ["edge"], "tags": ["core", "pci"], "configSource": "Startup", "rulePackId": "baseline",
		"driftMode": "AgainstIntended", "includeEvidence": true, "retry": {{RETRY_JSON}}, "maxParallel": 4,
		"continueOnDeviceFailure": false, "maxFailurePercent": 25, "continueAsNewEvery": 50
		""";

	// The options of the workflow wire format, so that the JSON below compares directly with the workflow contract.
	private static readonly JsonSerializerOptions _wire = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Converters = { new JsonStringEnumConverter() },
	};

	// The converter the Durable Task engine writes inputs and results with.
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly ComplianceScanV1 _scan = new(ComplianceCaptureStatus.Added, "v2")
	{
		Drift = ComplianceDriftStatus.Changed,
		AddedCount = 3,
		RemovedCount = 1,
		Rules = new ComplianceRuleCountsV1(4, 2, 1, 5),
		FailedRuleIds = ["ssh-v2", "no-telnet"],
		Evidence = [new ComplianceEvidenceV1("no-telnet", 7, "transport input telnet")],
	};

	private static readonly ComplianceDeviceOutcomeV1 _outcome = new("edge-1", DeviceOutcome.Succeeded)
	{
		CredentialDomain = "lab",
		ErrorCode = "Code",
		Scan = _scan,
	};

	private static readonly DeviceRetryPolicyV2 _retry = new()
	{
		MaxAttempts = 2,
		FirstInterval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.5,
		MaxInterval = TimeSpan.FromSeconds(9),
	};

	// Every contract with every member set to something that is not its default, and the JSON it is written as.
	private static readonly Dictionary<Type, (object Sample, string Json)> _contracts = new()
	{
		[typeof(ComplianceListDevicesActivityRequestV1)] = (
			new ComplianceListDevicesActivityRequestV1("cmdb") { Sites = ["ams"], Roles = ["edge"], Tags = ["core", "pci"] },
			"""{ "source": "cmdb", "sites": ["ams"], "roles": ["edge"], "tags": ["core", "pci"], "additionalData": {} }"""),
		[typeof(ComplianceListDevicesActivityResultV1)] = (
			new ComplianceListDevicesActivityResultV1([new ComplianceDeviceV1("edge-1", "lab")]),
			"""{ "devices": [{ "name": "edge-1", "credentialDomain": "lab" }], "additionalData": {} }"""),
		[typeof(ComplianceDeviceV1)] = (new ComplianceDeviceV1("edge-1", "lab"), """{ "name": "edge-1", "credentialDomain": "lab" }"""),
		[typeof(ComplianceScanActivityRequestV1)] = (
			new ComplianceScanActivityRequestV1("cmdb", "edge-1", "key-1")
			{
				CredentialDomain = "lab",
				ConfigSource = DeviceConfigSource.Startup,
				RulePackId = "baseline",
				DriftMode = ComplianceDriftMode.AgainstIntended,
				IncludeEvidence = true,
				Baseline = new ComplianceReadBaselineActivityResultV1("v1"),
			},
			"""
			{
				"source": "cmdb", "device": "edge-1", "idempotencyKey": "key-1", "credentialDomain": "lab", "configSource": "Startup",
				"rulePackId": "baseline", "driftMode": "AgainstIntended", "includeEvidence": true,
				"baseline": { "versionId": "v1", "additionalData": {} }, "additionalData": {}
			}
			"""),
		[typeof(ComplianceReadBaselineActivityRequestV1)] = (
			new ComplianceReadBaselineActivityRequestV1("cmdb", "edge-1") { CredentialDomain = "lab", ConfigSource = DeviceConfigSource.Startup },
			"""{ "source": "cmdb", "device": "edge-1", "credentialDomain": "lab", "configSource": "Startup", "additionalData": {} }"""),
		[typeof(ComplianceReadBaselineActivityResultV1)] = (
			new ComplianceReadBaselineActivityResultV1("v1"),
			"""{ "versionId": "v1", "additionalData": {} }"""),
		[typeof(ComplianceScanActivityResultV1)] = (new ComplianceScanActivityResultV1(_scan), $$"""{ "scan": {{SCAN_JSON}}, "additionalData": {} }"""),
		[typeof(ComplianceScanV1)] = (_scan, SCAN_JSON),
		[typeof(ComplianceRuleCountsV1)] = (new ComplianceRuleCountsV1(4, 2, 1, 5), """{ "passed": 4, "failed": 2, "notApplicable": 1, "error": 5 }"""),
		[typeof(ComplianceEvidenceV1)] = (
			new ComplianceEvidenceV1("no-telnet", 7, "transport input telnet"),
			"""{ "ruleId": "no-telnet", "lineNumber": 7, "line": "transport input telnet" }"""),
		[typeof(ComplianceDeviceOutcomeV1)] = (_outcome, OUTCOME_JSON),
		[typeof(ComplianceDeviceScanInputV1)] = (
			new ComplianceDeviceScanInputV1("cmdb", "edge-1")
			{
				CredentialDomain = "lab",
				ConfigSource = DeviceConfigSource.Startup,
				RulePackId = "baseline",
				DriftMode = ComplianceDriftMode.None,
				IncludeEvidence = true,
				Retry = _retry,
			},
			$$"""
			{
				"source": "cmdb", "device": "edge-1", "credentialDomain": "lab", "configSource": "Startup", "rulePackId": "baseline",
				"driftMode": "None", "includeEvidence": true, "retry": {{RETRY_JSON}}, "additionalData": {}
			}
			"""),
		[typeof(ComplianceDeviceScanResultV1)] = (new ComplianceDeviceScanResultV1(_outcome), $$"""{ "device": {{OUTCOME_JSON}}, "additionalData": {} }"""),
		[typeof(ComplianceFleetScanInputV1)] = (
			new ComplianceFleetScanInputV1("cmdb")
			{
				ListingDomain = "ops",
				Sites = ["ams"],
				Roles = ["edge"],
				Tags = ["core", "pci"],
				ConfigSource = DeviceConfigSource.Startup,
				RulePackId = "baseline",
				DriftMode = ComplianceDriftMode.AgainstIntended,
				IncludeEvidence = true,
				Retry = _retry,
				MaxParallel = 4,
				ContinueOnDeviceFailure = false,
				MaxFailurePercent = 25,
				ContinueAsNewEvery = 50,
				Devices = [new ComplianceDeviceV1("edge-1", "lab")],
				Progress = new ComplianceFleetScanSummaryV1(1, []),
			},
			$$"""
			{
				"source": "cmdb", "listingDomain": "ops", {{OPTIONS_JSON}},
				"devices": [{ "name": "edge-1", "credentialDomain": "lab" }],
				"progress": { "total": 1, "devices": [], "succeeded": 0, "failed": 0, "notAttempted": 0, "aborted": false },
				"additionalData": {}
			}
			"""),
		[typeof(ComplianceFleetScanSummaryV1)] = (
			new ComplianceFleetScanSummaryV1(4, [_outcome]) { Succeeded = 1, Failed = 2, NotAttempted = 1, Aborted = true, AbortReason = "Reason" },
			$$"""{ "total": 4, "devices": [{{OUTCOME_JSON}}], "succeeded": 1, "failed": 2, "notAttempted": 1, "aborted": true, "abortReason": "Reason" }"""),
		[typeof(ComplianceFleetScanResultV1)] = (
			new ComplianceFleetScanResultV1(new ComplianceFleetScanSummaryV1(0, [])),
			"""{ "summary": { "total": 0, "devices": [], "succeeded": 0, "failed": 0, "notAttempted": 0, "aborted": false }, "additionalData": {} }"""),
		[typeof(ComplianceFleetScheduledScanInputV1)] = (
			new ComplianceFleetScheduledScanInputV1("cmdb")
			{
				ListingDomain = "ops",
				Sites = ["ams"],
				Roles = ["edge"],
				Tags = ["core", "pci"],
				ConfigSource = DeviceConfigSource.Startup,
				RulePackId = "baseline",
				DriftMode = ComplianceDriftMode.AgainstIntended,
				IncludeEvidence = true,
				Retry = _retry,
				MaxParallel = 4,
				ContinueOnDeviceFailure = false,
				MaxFailurePercent = 25,
				ContinueAsNewEvery = 50,
				Interval = TimeSpan.FromHours(6),
				MaxIterations = 3,
				Iteration = 1,
			},
			$$"""{ "source": "cmdb", "listingDomain": "ops", {{OPTIONS_JSON}}, "interval": "06:00:00", "maxIterations": 3, "iteration": 1, "additionalData": {} }"""),
	};

	/// <summary>Gets the names of the pinned contracts, one theory row each.</summary>
	public static TheoryData<string> Contracts => [.. _contracts.Keys.Select(static type => type.Name)];

	// Names are what a history and a client refer to, so they never change once released.
	[Theory]
	[InlineData("ManagementCompliance/ListDevices", ComplianceActivityConstants.ACT_LIST_DEVICES_NAME, ComplianceActivityConstants.ACT_LIST_DEVICES_VERSION)]
	[InlineData("ManagementCompliance/ReadBaseline", ComplianceActivityConstants.ACT_READ_BASELINE_NAME, ComplianceActivityConstants.ACT_READ_BASELINE_VERSION)]
	[InlineData("ManagementCompliance/Scan", ComplianceActivityConstants.ACT_SCAN_NAME, ComplianceActivityConstants.ACT_SCAN_VERSION)]
	[InlineData("ManagementCompliance/DeviceScan", ComplianceActivityConstants.ORCH_DEVICE_SCAN_NAME, ComplianceActivityConstants.ORCH_DEVICE_SCAN_VERSION)]
	[InlineData("ManagementCompliance/FleetScan", ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME, ComplianceActivityConstants.ORCH_FLEET_SCAN_VERSION)]
	[InlineData("ManagementCompliance/FleetScheduledScan", ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_NAME, ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_VERSION)]
	public void Constants_HoldTheFixedNamesAndVersions_UnderThePackName(string name, string constant, string version)
	{
		Assert.Equal(name, constant);
		Assert.Equal("V1", version);
		Assert.StartsWith($"{PACK}/", constant, StringComparison.Ordinal);
	}

	// The limits are part of what a client may rely on: they bound what one result adds to a history.
	[Fact]
	public void Limits_AreFixed()
	{
		Assert.Equal(500, ComplianceActivityConstants.MAX_FLEET_DEVICES);
		Assert.Equal(100, ComplianceActivityConstants.MAX_FAILED_RULE_IDS);
		Assert.Equal(20, ComplianceActivityConstants.MAX_EVIDENCE_LINES);
	}

	// An activity takes its request only: the engine passes no cancellation token.
	[Fact]
	public void Interface_DeclaresTheThreeActivities_WithTheirNamesVersionsAndTypes()
	{
		string[] activities =
		[
			.. typeof(IComplianceActivities).GetMethods()
				.Select(static method =>
				{
					ActivityAttribute activity = method.GetCustomAttribute<ActivityAttribute>()!;
					return $"{activity.Name} {activity.Version} {method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => parameter.ParameterType.Name))}) {method.ReturnType.GetGenericArguments()[0].Name}";
				})
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal(
			[
				"ManagementCompliance/ListDevices V1 ListDevicesAsync(ComplianceListDevicesActivityRequestV1) ComplianceListDevicesActivityResultV1",
				"ManagementCompliance/ReadBaseline V1 ReadBaselineAsync(ComplianceReadBaselineActivityRequestV1) ComplianceReadBaselineActivityResultV1",
				"ManagementCompliance/Scan V1 ScanAsync(ComplianceScanActivityRequestV1) ComplianceScanActivityResultV1",
			],
			activities);
	}

	// A type added to the contracts has to be pinned here too.
	[Fact]
	public void Contracts_PinEveryRecordOfTheContractPackage()
	{
		IEnumerable<string> records = typeof(IComplianceActivities).Assembly.GetExportedTypes()
			.Where(static type => type.IsClass && !(type.IsAbstract && type.IsSealed))
			.Select(static type => type.Name);

		Assert.Equal(records.Order(StringComparer.Ordinal), _contracts.Keys.Select(static type => type.Name).Order(StringComparer.Ordinal));
	}

	// Read from the pinned JSON and written again, so that both directions of the wire form are covered.
	[Theory]
	[MemberData(nameof(Contracts))]
	public void Contract_IsWrittenAndReadAsPinned(string name)
	{
		(Type type, (object sample, string json)) = _contracts.Single(contract => contract.Key.Name == name);

		AssertSameJson(json, Write(sample));
		AssertSameJson(json, Write(JsonSerializer.Deserialize(json, type, _wire)!));
	}

	// The engine writes with its own converter; a member it dropped or could not read back would change here.
	[Theory]
	[MemberData(nameof(Contracts))]
	public void Contract_SurvivesTheEngineConverter(string name)
	{
		(Type type, (object sample, string json)) = _contracts.Single(contract => contract.Key.Name == name);

		object read = _converter.Deserialize(_converter.Serialize(sample), type);

		AssertSameJson(json, Write(read));
	}

	// What a caller leaves out: the running configuration, compared with the version before it, and no evidence.
	[Fact]
	public void Requests_WithOnlyWhatIsRequired_HaveTheStatedDefaults()
	{
		ComplianceScanActivityRequestV1 scan = Read<ComplianceScanActivityRequestV1>("""{ "source": "cmdb", "device": "edge-1", "idempotencyKey": "key-1" }""");
		ComplianceDeviceScanInputV1 device = Read<ComplianceDeviceScanInputV1>("""{ "source": "cmdb", "device": "edge-1" }""");
		ComplianceFleetScanInputV1 fleet = Read<ComplianceFleetScanInputV1>("""{ "source": "cmdb" }""");
		ComplianceFleetScheduledScanInputV1 scheduled = Read<ComplianceFleetScheduledScanInputV1>("""{ "source": "cmdb" }""");

		Assert.Equal((DeviceConfigSource.Running, ComplianceDriftMode.AgainstPrevious, false), (scan.ConfigSource, scan.DriftMode, scan.IncludeEvidence));
		Assert.Equal((DeviceConfigSource.Running, ComplianceDriftMode.AgainstPrevious, false), (device.ConfigSource, device.DriftMode, device.IncludeEvidence));
		Assert.Equal((DeviceConfigSource.Running, ComplianceDriftMode.AgainstPrevious, false), (fleet.ConfigSource, fleet.DriftMode, fleet.IncludeEvidence));
		Assert.Equal((DeviceConfigSource.Running, ComplianceDriftMode.AgainstPrevious, false), (scheduled.ConfigSource, scheduled.DriftMode, scheduled.IncludeEvidence));
		Assert.Equal(
			(NetTillerDTFxConstants.DEFAULT_MAX_PARALLEL, true, 100, NetTillerDTFxConstants.DEFAULT_CONTINUE_AS_NEW_EVERY),
			(fleet.MaxParallel, fleet.ContinueOnDeviceFailure, fleet.MaxFailurePercent, fleet.ContinueAsNewEvery));
		Assert.Equal((TimeSpan.FromDays(1), 0), (scheduled.Interval, scheduled.Iteration));
		Assert.Empty(fleet.Sites);
		Assert.Null(fleet.Devices);
		Assert.Null(fleet.ListingDomain);
		Assert.Null(scheduled.ListingDomain);
	}

	// The layers map the statuses of the archive package by name, so the names have to stay those.
	[Fact]
	public void Statuses_CarryTheNamesOfTheArchivePackage()
	{
		Assert.Equal(Enum.GetNames<ConfigArchiveAddStatus>(), Enum.GetNames<ComplianceCaptureStatus>());
		Assert.Equal(Enum.GetNames<ConfigDriftStatus>(), Enum.GetNames<ComplianceDriftStatus>());
		Assert.Equal(["None", "AgainstPrevious", "AgainstIntended"], Enum.GetNames<ComplianceDriftMode>());
	}

	// Evidence is configuration text, which a log that prints a result must not pick up.
	[Fact]
	public void Evidence_AsText_LeavesOutTheLine()
	{
		string written = new ComplianceEvidenceV1("no-telnet", 7, "transport input telnet").ToString();

		Assert.DoesNotContain("telnet input", written, StringComparison.Ordinal);
		Assert.DoesNotContain("transport", written, StringComparison.Ordinal);
		Assert.Contains("no-telnet", written, StringComparison.Ordinal);
	}

	private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, _wire)!;

	private static string Write(object value) => JsonSerializer.Serialize(value, value.GetType(), _wire);

	private static void AssertSameJson(string expected, string actual)
		=> Assert.True(
			JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)),
			$"Expected:{Environment.NewLine}{expected}{Environment.NewLine}Actual:{Environment.NewLine}{actual}");
}
