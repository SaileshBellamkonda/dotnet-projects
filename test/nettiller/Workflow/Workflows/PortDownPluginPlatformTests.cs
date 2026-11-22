// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.Profiles.Port;
using GoldBull.NetTiller.Workflow.Harness;
using GoldBull.NetTiller.Workflow.Planning;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Runs the port-down workflow on the harness for a platform that no built-in descriptor knows (a plug-in's), whose profile the fake port profile step serves as plain data: the workflow takes every decision from
/// what the step returned, and a replay of the history reaches the same decisions.
/// </summary>
/// <remarks>
/// The harness replays the whole history from scratch on every turn, so a run that completes was replayed against the profile it recorded. The tests that compare two runs, and the one whose step answers
/// differently the second time it is asked, show it from the outside: the profile is asked for once, and a replay never asks again.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownPluginPlatformTests
{
	private const string ACME = "acme_os";
	private const string PROFILE_STEP = "NetTiller/Port/Profile";

	private static readonly JsonPayloadSerializer _serializer = new();

	// A platform that no built-in descriptor describes: other commands, other words, a name on the first line, and a management port of its own.
	private static PortProfileV2 AcmeProfile() => new(
		StatusCommand: "acme show port {interface}",
		DiagnosticCommands: ["acme show port {interface}", "acme show port {interface} counters"],
		ShutdownCommands: ["acme port {interface} down"],
		NoShutdownCommands: ["acme port {interface} up"],
		AdminDownPatterns: [@"^Port \S+ is disabled\b"],
		OperUpPatterns: [@"^Port \S+ link up\b"],
		ErrDisabledPatterns: [],
		NotFoundPatterns: [@"^No such port\b"])
	{
		OperDownPatterns = [@"^Port \S+ link down\b"],
		ManagementInterfacePatterns = [@"^sys\d+$"],
		NamePattern = @"^Port (?<name>\S+) ",
	};

	private static string StatusText(string name, PortState state) => state switch
	{
		PortState.AdminDown => $"Port {name} is disabled",
		PortState.Up => $"Port {name} link up",
		PortState.OperDown => $"Port {name} link down",
		_ => $"No such port {name}",
	};

	private static PortDownInputV2 InputOf(params IReadOnlyList<string> interfaces) => new(new DeviceTargetV2("r1", "r1", DeviceType: ACME), interfaces)
	{
		Actions = PortDownActions.DiagnoseAndRemediate,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(200),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		Retry = NetTillerWorkflowTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerWorkflowHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(WORKFLOW_PORT_DOWN_NAME, WORKFLOW_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	// An oper-down port that the platform's own commands shut down and bring back up; every command the device receives is recorded.
	private static List<string> ScriptBounce(FakeDevice device, string name)
	{
		List<string> received = [];
		PortState state = PortState.OperDown;
		device.OnCommand = (_, command) =>
		{
			received.Add(command);
			return StatusText(name, state);
		};
		device.OnSendConfig = (_, lines) =>
		{
			received.AddRange(lines);
			if (lines.Contains($"acme port {name} down"))
			{
				state = PortState.AdminDown;
			}
			else if (lines.Contains($"acme port {name} up"))
			{
				state = PortState.Up;
			}

			return new DeviceConfigResultV2(Applied: true);
		};
		return received;
	}

	private static async Task<(PortDownResultV2 Result, List<string> Received, NetTillerWorkflowHarness Harness, HarnessRun<PortDownResultV2> Run)> BounceAsync()
	{
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.PortProfiles[ACME] = AcmeProfile();
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "eth1");
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));
		return (run.Result, received, harness, run);
	}

	/// <summary>
	/// Verifies that a platform no descriptor knows takes part in the flow with the profile the step served: the status is read and classified with its commands and words, the diagnostics are its own, the bounce sends its
	/// shutdown and no-shutdown lines, and the run ends restored.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatformServedByTheStep_IsDiagnosedAndBouncedWithItsOwnProfile()
	{
		// Act
		(PortDownResultV2 result, List<string> received, NetTillerWorkflowHarness harness, _) = await BounceAsync();

		// Assert
		Assert.Null(AllDrivers.Registry.GetPortStateProfile(ACME));
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Equal(ACME, result.DeviceType);
		Assert.False(result.Unsupported);
		PortDownInterfaceResultV2 entry = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.Equal("eth1", entry.DeviceInterface);
		Assert.Equal(PortDownOutcome.Restored, entry.Outcome);
		Assert.Equal(PortState.Up, entry.FinalState);
		Assert.Equal(["acme show port eth1", "acme show port eth1 counters"], entry.Diagnostics!.Select(static diagnostic => diagnostic.Command).Take(2));
		Assert.Contains("acme port eth1 down", received);
		Assert.Contains("acme port eth1 up", received);
		Assert.All(received, static command => Assert.StartsWith("acme ", command, StringComparison.Ordinal));
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
	}

	/// <summary>
	/// Verifies that the profile is part of the recorded history: the step is scheduled once with the device type of the target, and the completed step holds the commands and patterns of the plug-in's platform.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatform_RecordsItsProfileInTheHistory()
	{
		// Act
		(_, _, NetTillerWorkflowHarness harness, HarnessRun<PortDownResultV2> run) = await BounceAsync();

		// Assert
		IReadOnlyList<WorkflowEvent> history = harness.GetHistory(run.Instance);
		StepScheduledRecord scheduled = Assert.Single(history.OfType<StepScheduledRecord>(), static step => step.Name == PROFILE_STEP);
		StepCompletedRecord completed = Assert.Single(history.OfType<StepCompletedRecord>(), step => step.TaskScheduledId == scheduled.EventId);
		PortProfileResultV2 recorded = (PortProfileResultV2)_serializer.Deserialize(completed.Result!, typeof(PortProfileResultV2))!;
		Assert.NotNull(recorded.Profile);
		Assert.Equal(_serializer.Serialize(AcmeProfile()), _serializer.Serialize(recorded.Profile));
		Assert.Contains(ACME, scheduled.Input!, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the decisions are the same on every replay: two independent runs of the same scenario end with the same result, the same commands reach the device in the same order, and the history of each holds
	/// the same recorded profile.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatform_ReachesTheSameDecisionsOnEveryRun()
	{
		// Act
		(PortDownResultV2 firstResult, List<string> firstReceived, NetTillerWorkflowHarness firstHarness, HarnessRun<PortDownResultV2> firstRun) = await BounceAsync();
		(PortDownResultV2 secondResult, List<string> secondReceived, NetTillerWorkflowHarness secondHarness, HarnessRun<PortDownResultV2> secondRun) = await BounceAsync();

		// Assert
		Assert.Equal(_serializer.Serialize(firstResult), _serializer.Serialize(secondResult));
		Assert.Equal(firstReceived, secondReceived);
		string?[] FirstProfiles(NetTillerWorkflowHarness harness, HarnessRun<PortDownResultV2> run)
			=> [.. harness.GetHistory(run.Instance).OfType<StepCompletedRecord>().Select(static step => step.Result).Where(static result => result?.Contains("acme show port", StringComparison.Ordinal) == true && result.Contains("statusCommand", StringComparison.Ordinal))];
		Assert.Equal(FirstProfiles(firstHarness, firstRun), FirstProfiles(secondHarness, secondRun));
		Assert.NotEmpty(FirstProfiles(firstHarness, firstRun));
	}

	/// <summary>
	/// Verifies that the workflow asks for the profile once and takes every later decision from what was recorded: a step that would answer another profile the second time it is asked changes nothing, because a replay is
	/// served from the history. A body that asked again on a replay would reach another decision and fail as non-deterministic.
	/// </summary>
	[Fact]
	public async Task PortDown_AStepThatWouldAnswerDifferentlyNextTime_IsAskedOnceAndReplayedFromTheHistory()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "eth1");
		PortProfileV2 other = AcmeProfile() with { StatusCommand = "other show port {interface}", DiagnosticCommands = ["other show port {interface}"] };
		harness.Fleet.OnPortProfile = (index, _) => new PortProfileResultV2(index == 0 ? AcmeProfile() : other);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));

		// Assert
		Assert.Equal(WorkflowStatus.Completed, run.Status);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		Assert.DoesNotContain(received, static command => command.StartsWith("other ", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the management interface of the plug-in's platform is protected from a bounce by the platform's own pattern, and that nothing is sent to it.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatformsManagementInterface_IsNeverBounced()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.PortProfiles[ACME] = AcmeProfile();
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "sys0");

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("sys0"));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, entry.Outcome);
		Assert.DoesNotContain("acme port sys0 down", received);
	}

	/// <summary>
	/// Verifies that what the step serves decides, not the built-in table of the profiles package: a built-in type served with no profile is unsupported, and a type the built-ins do not support is supported once a profile is served.
	/// </summary>
	[Fact]
	public async Task PortDown_TheServedProfile_DecidesWhetherAPlatformIsSupported()
	{
		// Arrange
		NetTillerWorkflowHarness withoutProfile = NetTillerWorkflowHarness.Start();
		withoutProfile.Fleet.PortProfiles["cisco_ios"] = null;
		NetTillerWorkflowHarness withProfile = NetTillerWorkflowHarness.Start();
		withProfile.Fleet.PortProfiles["generic"] = AcmeProfile();
		_ = ScriptBounce(withProfile.Fleet.Device("r1"), "eth1");

		// Act
		HarnessRun<PortDownResultV2> unsupported = await RunAsync(withoutProfile, InputOf("eth1") with { Target = new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios") });
		HarnessRun<PortDownResultV2> supported = await RunAsync(withProfile, InputOf("eth1") with { Target = new DeviceTargetV2("r1", "r1", DeviceType: "generic") });

		// Assert
		Assert.True(unsupported.Result.Unsupported);
		Assert.Empty(unsupported.Result.Interfaces);
		Assert.False(supported.Result.Unsupported);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(supported.Result.Interfaces).Outcome);
	}
}
