// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.NetTiller.Workflow.Harness;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Proves, for each of the nine workflows, that a history which carries the current contract's data from the steps (the failure category and the retry flag of a result, the three-state rollback, an
/// unclassified port state, the port-state profile of the platform) replays to the same decisions and the same result: one run per workflow, with the fake devices answering the way the worker does, together with every child it started.
/// </summary>
/// <remarks>
/// <para>
/// The harness replays the instance's whole history from scratch on every turn, so a run that completes has been replayed against each of its recorded results; a body that decided differently
/// would fail with a non-determinism error instead of completing.
/// </para>
/// <para>
/// The set of scenarios is compared with the <c>WORKFLOW_*</c> constants, so a workflow added without a replay scenario fails here. Each scenario also names the values that must be found in the results
/// recorded by the whole tree (the root and every child: the completed steps and children and the final output; never the requests, which carry the names of the fields too), so a scenario that quietly stopped
/// producing the current data (and would then prove nothing) fails as well. A marker is a property and the value found in it, optionally in an object whose other property has a given value: a property name alone
/// is present in a result of an earlier contract too.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowReplayCoverageTests
{
	private static readonly TimeSpan _millis20 = TimeSpan.FromMilliseconds(20);

	private sealed record Marker(string Property, object Expected, string? WhereProperty = null, string? WhereValue = null);

	private sealed record Scenario(string Name, string Version, Func<NetTillerWorkflowHarness, object> Prepare, Marker[] Markers, string[] Children);

	// The results an execution recorded (completed steps, completed children) and, recursively, those of every execution of every child it started. Requests are left out: they carry
	// the names of the fields too, so a name found in one proves nothing about the answers.
	private static void CollectResults(NetTillerWorkflowHarness harness, WorkflowInstanceId instance, List<JsonNode> results, List<string> children, HashSet<string> seen)
	{
		if (!seen.Add(instance.InstanceId + "/" + instance.ExecutionId))
		{
			return;
		}

		IReadOnlyList<WorkflowEvent> history = harness.GetHistory(instance);
		foreach (string? result in history.Select(static @event => @event switch
		{
			StepCompletedRecord completed => completed.Result,
			SubWorkflowCompletedRecord completed => completed.Result,
			_ => null,
		}))
		{
			if (!string.IsNullOrWhiteSpace(result) && JsonNode.Parse(result) is { } node)
			{
				results.Add(node);
			}
		}

		foreach (SubWorkflowCreatedRecord child in history.OfType<SubWorkflowCreatedRecord>())
		{
			children.Add($"{child.Name}@{child.Version}");
			foreach (HarnessExecutionInfo execution in harness.GetExecutions(child.InstanceId!))
			{
				CollectResults(harness, execution.Instance, results, children, seen);
			}
		}
	}

	// Whether any object below the node holds the marker: the property with the expected value, in an object whose other property (when named) has the given text.
	private static bool Holds(JsonNode? node, Marker marker, JsonNode expected)
	{
		switch (node)
		{
			case JsonObject @object:
				bool where = marker.WhereProperty is null || (@object[marker.WhereProperty] is JsonValue found && found.TryGetValue(out string? text) && text == marker.WhereValue);
				if (where && @object[marker.Property] is { } value && JsonNode.DeepEquals(value, expected))
				{
					return true;
				}

				return @object.Any(member => Holds(member.Value, marker, expected));
			case JsonArray array:
				return array.Any(item => Holds(item, marker, expected));
			default:
				return false;
		}
	}

	private static readonly Scenario[] _scenarios =
	[
		new(WORKFLOW_DEVICE_WAIT_NAME, WORKFLOW_DEVICE_WAIT_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").OnProbe = index => index < 1
				? new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED) { FailureKind = DeviceFailureKind.ConnectFailed, IsRetriable = true }
				: new DeviceProbeResultV2(true, "r1", 22);
			return new DeviceWaitInputV2(NetTillerWorkflowTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20, BackoffCoefficient = 1.0, MaxInterval = _millis20 };
		}, [new("failureKind", "ConnectFailed"), new("isRetriable", true)], []),
		new(WORKFLOW_DEVICE_RUN_NAME, WORKFLOW_DEVICE_RUN_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").CommandError = static _ => DeviceErrorCodes.COMMAND_REJECTED;
			return new DeviceRunInputV2(NetTillerWorkflowTestData.Target("r1"), NetTillerWorkflowTestData.ShowSpec) { Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("isRetriable", false, "errorCode", "CommandRejected")], []),
		new(WORKFLOW_FLEET_RUN_NAME, WORKFLOW_FLEET_RUN_VERSION, static harness =>
		{
			harness.Fleet.Device("r2").CommandError = static _ => DeviceErrorCodes.COMMAND_REJECTED;
			return new FleetRunInputV2(NetTillerWorkflowTestData.Targets(2), NetTillerWorkflowTestData.ShowSpec) { Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("isRetriable", false, "errorCode", "CommandRejected")], [$"{WORKFLOW_DEVICE_RUN_NAME}@{WORKFLOW_DEVICE_RUN_VERSION}"]),
		new(WORKFLOW_CONFIG_BACKUP_NAME, WORKFLOW_CONFIG_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			return new ConfigBackupInputV2(NetTillerWorkflowTestData.Target("r1")) { Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("redacted", true)], []),
		new(WORKFLOW_FLEET_BACKUP_NAME, WORKFLOW_FLEET_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			harness.Fleet.Device("r2").OnGetConfig = static (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication failed.");
			return new FleetBackupInputV2(NetTillerWorkflowTestData.Targets(2)) { Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("error", "[NT:AuthFailed] Authentication failed.", "errorCode", "AuthFailed"), new("redacted", true)], [$"{WORKFLOW_CONFIG_BACKUP_NAME}@{WORKFLOW_CONFIG_BACKUP_VERSION}"]),
		new(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			return new FleetScheduledBackupInputV2(NetTillerWorkflowTestData.Targets(2)) { Interval = TimeSpan.FromMilliseconds(60), MaxIterations = 2, Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("changed", true, "name", "r1"), new("redacted", true)], [$"{WORKFLOW_FLEET_BACKUP_NAME}@{WORKFLOW_FLEET_BACKUP_VERSION}"]),
		new(WORKFLOW_CONFIG_PUSH_NAME, WORKFLOW_CONFIG_PUSH_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").OnSendConfig = static (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad", RolledBack: true)
			{
				RollbackAttempted = true,
				Rollback = NetTillerRollbackOutcome.RolledBack,
				FailureKind = DeviceFailureKind.ConfigRejected,
				IsRetriable = false,
				LinesSent = 2,
				RetainedLineCount = 0,
			};
			return new ConfigPushInputV2(NetTillerWorkflowTestData.Target("r1"), NetTillerWorkflowTestData.NtpChange) { Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("rollback", "RolledBack"), new("retainedLineCount", 0), new("failureKind", "ConfigRejected"), new("isRetriable", false)], []),
		new(WORKFLOW_FLEET_PUSH_NAME, WORKFLOW_FLEET_PUSH_VERSION, static harness =>
		{
			harness.Fleet.Device("r2").OnSendConfig = static (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad")
			{
				RollbackAttempted = true,
				Rollback = NetTillerRollbackOutcome.Unknown,
				FailureKind = DeviceFailureKind.ConfigRejected,
				IsRetriable = false,
				LinesSent = 3,
			};
			return new FleetPushInputV2(NetTillerWorkflowTestData.Targets(2), NetTillerWorkflowTestData.NtpChange) { CanaryCount = 0, WaveSize = 2, Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("rollback", "Unknown"), new("failureKind", "ConfigRejected"), new("partiallyApplied", true)], [$"{WORKFLOW_CONFIG_PUSH_NAME}@{WORKFLOW_CONFIG_PUSH_VERSION}"]),
		new(WORKFLOW_PORT_DOWN_NAME, WORKFLOW_PORT_DOWN_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").OnCommand = static (_, _) => "Welcome to the router. Nothing here says anything about the link.";
			return new PortDownInputV2(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"]) { Actions = PortDownActions.Diagnose, Retry = NetTillerWorkflowTestData.FastRetry };
		}, [new("initialState", "Unknown"), new("outcome", "Diagnosed"), new("statusCommand", "show interfaces {interface}")], []),
	];

	/// <summary>Gets the names of the scenarios, one theory row each.</summary>
	/// <returns>The workflow names.</returns>
	public static TheoryData<string> Names() => [.. _scenarios.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that the scenarios are the nine workflows, no more and no fewer: every <c>WORKFLOW_*_NAME</c> constant has a scenario and every scenario names one, each at the current version.
	/// </summary>
	[Fact]
	public void Scenarios_CoverEveryWorkflow()
	{
		// Arrange
		string[] constants = [.. typeof(NetTillerWorkflowConstants).GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.Name.StartsWith("WORKFLOW_", StringComparison.Ordinal) && field.Name.EndsWith("_NAME", StringComparison.Ordinal))
			.Select(static field => (string)field.GetRawConstantValue()!)
			.Order(StringComparer.Ordinal)];

		// Act
		string[] names = [.. _scenarios.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(9, constants.Length);
		Assert.Equal(constants, names);
		Assert.All(_scenarios, static scenario => Assert.Equal("V2", scenario.Version));
	}

	/// <summary>
	/// Verifies that one run of a workflow against devices that answer with the current data of the worker completes (the harness replays the history on every turn, so the run and every child
	/// it started were replayed against their recorded results), and that the recorded results carry the scenario's markers, so the replay was fed the current data.
	/// </summary>
	/// <param name="name">The workflow name.</param>
	[Theory]
	[MemberData(nameof(Names))]
	public async Task Run_WithCurrentData_ReplaysTheWholeTreeFromTheRecordedHistory(string name)
	{
		// Arrange
		Scenario scenario = _scenarios.Single(candidate => candidate.Name == name);
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		object input = scenario.Prepare(harness);

		// Act
		HarnessRun<object> run = await harness.RunAsync<object>(scenario.Name, scenario.Version, input, TestContext.Current.CancellationToken);

		// Assert
		List<JsonNode> results = [];
		List<string> children = [];
		HashSet<string> seen = [];
		foreach (HarnessExecutionInfo execution in harness.GetExecutions(run.Instance.InstanceId))
		{
			CollectResults(harness, execution.Instance, results, children, seen);
		}

		if (run.RawOutput is not null && JsonNode.Parse(run.RawOutput) is { } output)
		{
			results.Add(output);
		}

		Assert.Equal(WorkflowStatus.Completed, run.Status);
		Assert.All(scenario.Markers, marker => Assert.True(
			results.Any(result => Holds(result, marker, JsonValue.Create(marker.Expected is bool or int or string ? marker.Expected : throw new InvalidOperationException("Unsupported marker value."))!)),
			$"No recorded result holds {marker.Expected} at {marker.Property}."));
		Assert.All(scenario.Children, child => Assert.Contains(child, children));
	}
}
