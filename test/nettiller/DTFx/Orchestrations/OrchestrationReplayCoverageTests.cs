// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using Newtonsoft.Json.Linq;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Proves, for each of the nine orchestrations, that a history which carries the V2 data of the activities (the failure category and the retry flag of a result, the three-state rollback, an unclassified port
/// state, the port-state profile of the platform) replays to the same decisions and the same result: one run per orchestration, with the fake devices answering the way the worker does, replayed offline by the harness together with every child it started.
/// </summary>
/// <remarks>
/// <para>
/// The set of scenarios is compared with the <c>ORCH_*</c> constants, so an orchestration added without a replay scenario fails here. Each scenario also names the V2 values that must be found in the results
/// recorded by the whole tree (the root and every child, the completed activities and children and the final output; never the requests, which carry old-contract names too), so a scenario that quietly stopped
/// producing V2 data (and would then prove nothing) fails as well. A marker is a path and the value found there, not a property name: a name alone is present in an old-contract result too.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationReplayCoverageTests
{
	private static readonly TimeSpan _millis20 = TimeSpan.FromMilliseconds(20);

	private delegate Task<(OrchestrationInstance Instance, OrchestrationState State)> Execution(NetTillerOrchestrationHarness harness, string name, string version, object input);

	private sealed record Marker(string Path, object Expected);

	private sealed record Scenario(string Name, string Version, Func<NetTillerOrchestrationHarness, object> Prepare, Marker[] Markers, string[] Children, Execution Execute);

	private static async Task<(OrchestrationInstance Instance, OrchestrationState State)> ExecuteAs<TResult>(NetTillerOrchestrationHarness harness, string name, string version, object input)
		where TResult : class
	{
		HarnessRun<TResult> run = await harness.RunAsync<TResult>(name, version, input, TestContext.Current.CancellationToken);
		return (run.Instance, run.State);
	}

	// The results an execution recorded (completed activities, completed children, the final output) and, recursively, those of every execution of every child it started. Requests are left out: they carry
	// the old-contract names of the fields too, so a name found in one proves nothing about the answers.
	private static async Task CollectResultsAsync(NetTillerOrchestrationHarness harness, OrchestrationInstance instance, List<JToken> results, HashSet<string> seen)
	{
		if (!seen.Add(instance.InstanceId + "/" + instance.ExecutionId))
		{
			return;
		}

		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(instance);
		foreach (string? result in history.Select(static @event => @event switch
		{
			TaskCompletedEvent completed => completed.Result,
			SubOrchestrationInstanceCompletedEvent completed => completed.Result,
			ExecutionCompletedEvent completed => completed.Result,
			_ => null,
		}))
		{
			if (!string.IsNullOrWhiteSpace(result))
			{
				results.Add(JToken.Parse(result));
			}
		}

		foreach (SubOrchestrationInstanceCreatedEvent child in history.OfType<SubOrchestrationInstanceCreatedEvent>())
		{
			foreach (OrchestrationState execution in await harness.GetExecutionsAsync(child.InstanceId))
			{
				await CollectResultsAsync(harness, execution.OrchestrationInstance, results, seen);
			}
		}
	}

	private static readonly Scenario[] _scenarios =
	[
		new(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").OnProbe = index => index < 1
				? new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED) { FailureKind = DeviceFailureKind.ConnectFailed, IsRetriable = true }
				: new DeviceProbeResultV2(true, "r1", 22);
			return new DeviceWaitInputV2(OrchestrationTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20, BackoffCoefficient = 1.0, MaxInterval = _millis20 };
		}, [new("$..failureKind", "ConnectFailed"), new("$..isRetriable", true)], [], ExecuteAs<DeviceProbeResultV2>),
		new(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").CommandError = static _ => DeviceErrorCodes.COMMAND_REJECTED;
			return new DeviceRunInputV2(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };
		}, [new("$..results[?(@.errorCode=='CommandRejected')].isRetriable", false)], [], ExecuteAs<DeviceRunResultV2>),
		new(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, static harness =>
		{
			harness.Fleet.Device("r2").CommandError = static _ => DeviceErrorCodes.COMMAND_REJECTED;
			return new FleetRunInputV2(OrchestrationTestData.Targets(2), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };
		}, [new("$..results[?(@.errorCode=='CommandRejected')].isRetriable", false)], [$"{ORCH_DEVICE_RUN_NAME}@{ORCH_DEVICE_RUN_VERSION}"], ExecuteAs<FleetResultV2>),
		new(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			return new ConfigBackupInputV2(OrchestrationTestData.Target("r1")) { Retry = OrchestrationTestData.FastRetry };
		}, [new("$..redacted", true)], [], ExecuteAs<ConfigBackupResultV2>),
		new(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			harness.Fleet.Device("r2").OnGetConfig = static (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication failed.");
			return new FleetBackupInputV2(OrchestrationTestData.Targets(2)) { Retry = OrchestrationTestData.FastRetry };
		}, [new("$..[?(@.errorCode=='AuthFailed')].error", "[NT:AuthFailed] Authentication failed."), new("$..redacted", true)], [$"{ORCH_CONFIG_BACKUP_NAME}@{ORCH_CONFIG_BACKUP_VERSION}"], ExecuteAs<FleetResultV2>),
		new(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").Running.Add("hostname r1");
			return new FleetScheduledBackupInputV2(OrchestrationTestData.Targets(2)) { Interval = TimeSpan.FromMilliseconds(60), MaxIterations = 2, Retry = OrchestrationTestData.FastRetry };
		}, [new("$..devices[?(@.name=='r1')].changed", true), new("$..redacted", true)], [$"{ORCH_FLEET_BACKUP_NAME}@{ORCH_FLEET_BACKUP_VERSION}"], ExecuteAs<FleetResultV2>),
		new(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, static harness =>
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
			return new ConfigPushInputV2(OrchestrationTestData.Target("r1"), OrchestrationTestData.NtpChange) { Retry = OrchestrationTestData.FastRetry };
		}, [new("$..rollback", "RolledBack"), new("$..retainedLineCount", 0), new("$..failureKind", "ConfigRejected"), new("$..isRetriable", false)], [], ExecuteAs<ConfigPushResultV2>),
		new(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, static harness =>
		{
			harness.Fleet.Device("r2").OnSendConfig = static (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad")
			{
				RollbackAttempted = true,
				Rollback = NetTillerRollbackOutcome.Unknown,
				FailureKind = DeviceFailureKind.ConfigRejected,
				IsRetriable = false,
				LinesSent = 3,
			};
			return new FleetPushInputV2(OrchestrationTestData.Targets(2), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 2, Retry = OrchestrationTestData.FastRetry };
		}, [new("$..rollback", "Unknown"), new("$..failureKind", "ConfigRejected"), new("$..partiallyApplied", true)], [$"{ORCH_CONFIG_PUSH_NAME}@{ORCH_CONFIG_PUSH_VERSION}"], ExecuteAs<FleetPushResultV2>),
		new(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, static harness =>
		{
			harness.Fleet.Device("r1").OnCommand = static (_, _) => "Welcome to the router. Nothing here says anything about the link.";
			return new PortDownInputV2(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"]) { Actions = PortDownActions.Diagnose, Retry = OrchestrationTestData.FastRetry };
		}, [new("$..interfaces[0].initialState", "Unknown"), new("$..interfaces[0].outcome", "Diagnosed"), new("$..statusCommand", "show interfaces {interface}")], [], ExecuteAs<PortDownResultV2>),
	];

	/// <summary>Gets the names of the scenarios, one theory row each.</summary>
	/// <returns>The orchestration names.</returns>
	public static TheoryData<string> Names() => [.. _scenarios.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that the scenarios are the nine orchestrations, no more and no fewer: every <c>ORCH_*_NAME</c> constant has a scenario and every scenario names one, each at a version the attribute registers.
	/// </summary>
	[Fact]
	public void Scenarios_CoverEveryOrchestration()
	{
		// Arrange
		string[] constants = [.. typeof(NetTillerDTFxConstants).GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.Name.StartsWith("ORCH_", StringComparison.Ordinal) && field.Name.EndsWith("_NAME", StringComparison.Ordinal))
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
	/// Verifies that one run of an orchestration against devices that answer with the V2 data of the worker replays: the harness replays the run and every child it started (each is recorded), and the
	/// recorded history carries the scenario's V2 marker, so the replay was fed a V2 history.
	/// </summary>
	/// <param name="name">The orchestration name.</param>
	[Theory]
	[MemberData(nameof(Names))]
	public async Task Run_WithV2Data_ReplaysTheWholeTreeFromAV2History(string name)
	{
		// Arrange
		Scenario scenario = _scenarios.Single(candidate => candidate.Name == name);
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		object input = scenario.Prepare(harness);

		// Act
		(OrchestrationInstance instance, OrchestrationState state) = await scenario.Execute(harness, scenario.Name, scenario.Version, input);

		// Assert
		List<JToken> results = [];
		HashSet<string> seen = [];
		foreach (OrchestrationState execution in await harness.GetExecutionsAsync(instance.InstanceId))
		{
			await CollectResultsAsync(harness, execution.OrchestrationInstance, results, seen);
		}

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.All(scenario.Markers, marker => Assert.True(
			results.SelectMany(result => result.SelectTokens(marker.Path)).Any(found => JToken.DeepEquals(found, JToken.FromObject(marker.Expected))),
			$"No recorded result holds {JToken.FromObject(marker.Expected)} at {marker.Path}."));
		Assert.Contains($"{scenario.Name}@{scenario.Version}", harness.ReplayedOrchestrations);
		Assert.All(scenario.Children, child => Assert.Contains(child, harness.ReplayedOrchestrations));
	}
}
