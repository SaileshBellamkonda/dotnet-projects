// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.DTFx.Activities.Internal;
using GoldBull.NetTiller.DTFx.Harness;
using GoldBull.NetTiller.DTFx.Planning;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration on the real in-process engine for a platform that no built-in descriptor knows (a plug-in's), whose profile the fake port profile activity serves as plain data: the orchestration
/// takes every decision from what the activity returned, and an offline replay of the history reaches the same decisions.
/// </summary>
/// <remarks>
/// <para>
/// The profile is not written by hand: it is the port-state profile that the descriptor of the plug-in's driver carries as an extension, read from a driver registry that holds the plug-in through the reader of the
/// profiles project and converted by the mapper of the port profile activity, which is what the worker does when it answers the activity.
/// </para>
/// <para>
/// The harness replays the finished history of every run offline, together with every child orchestration, and fails the run when a replayed body decides differently from the live one. The tests that compare two
/// runs, and the one whose activity answers differently the second time it is asked, show it from the outside: the profile is asked for once, and a replay never asks again.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownPluginPlatformTests
{
	private const string ACME = "acme_os";
	private const string PROFILE_ACTIVITY = "NetTiller/Port/Profile";

	private static readonly TypelessJsonDataConverter _converter = new();

	// A platform that no built-in descriptor describes: other commands, other words, a name on the first line, and a management port of its own. Its descriptor is the one of IOS-XR (which makes
	// the reader derive that a change needs a commit and that the candidate is not shared) under another name, with the profile attached as an extension.
	private static readonly PortStateProfile _acmeProfile = new()
	{
		StatusCommand = "acme show port {interface}",
		DiagnosticCommands = ["acme show port {interface}", "acme show port {interface} counters"],
		ShutdownCommands = ["acme port {interface} down"],
		NoShutdownCommands = ["acme port {interface} up"],
		AdminDownPatterns = [@"^Port \S+ is disabled\b"],
		OperUpPatterns = [@"^Port \S+ link up\b"],
		OperDownPatterns = [@"^Port \S+ link down\b"],
		NotFoundPatterns = [@"^No such port\b"],
		ManagementInterfacePatterns = [@"^sys\d+$"],
		NamePattern = @"^Port (?<name>\S+) ",
	};

	private static readonly PlatformDescriptor _acme = Candidate().WithExtension(_acmeProfile);

	private static PlatformDescriptor Candidate()
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform("cisco_xr", out PlatformDescriptor? candidate));
		return candidate with { Name = ACME, Aliases = [], Detection = [] };
	}

	private sealed class AcmeDriver() : DeviceDriver(_acme);

	// What the worker answers for the plug-in's platform: the profile of its descriptor, read from a registry that holds the plug-in, through the mapper of the activity.
	private static PortProfileV2 AcmeProfile()
	{
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddDriver(_acme, static () => new AcmeDriver()));
		return PortProfileMapper.ToDto(registry.GetPortStateProfile(ACME)!);
	}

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
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	// An oper-down port that the platform's own commands shut down and bring back up (a commit is confirmed for each change, as the profile says the platform needs one); every command and line the device
	// receives is recorded.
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

			return new DeviceConfigResultV2(Applied: true, Committed: true);
		};
		return received;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness is owned by the returned run, which the calling test disposes.")]
	private static async Task<BounceRun> BounceAsync()
	{
		NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.PortProfiles[ACME] = AcmeProfile();
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "eth1");
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));
		return new BounceRun(harness, run, received);
	}

	// A finished run of the bounce scenario with the harness it ran on, which the test disposes.
	private sealed record BounceRun(NetTillerOrchestrationHarness Harness, HarnessRun<PortDownResultV2> Run, List<string> Received) : IAsyncDisposable
	{
		public PortDownResultV2 Result => Run.Result;

		public ValueTask DisposeAsync() => Harness.DisposeAsync();
	}

	private static async Task<string?[]> RecordedProfilesAsync(NetTillerOrchestrationHarness harness, HarnessRun<PortDownResultV2> run)
	{
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		HashSet<int> profileCalls = [.. history.OfType<TaskScheduledEvent>().Where(static scheduled => scheduled.Name == PROFILE_ACTIVITY).Select(static scheduled => scheduled.EventId)];
		return [.. history.OfType<TaskCompletedEvent>().Where(completed => profileCalls.Contains(completed.TaskScheduledId)).Select(static completed => completed.Result)];
	}

	/// <summary>
	/// Verifies that a platform no built-in descriptor knows takes part in the flow with the profile the activity served: the status is read and classified with its commands and words, the diagnostics are its own,
	/// the bounce sends its shutdown and no-shutdown lines through child pushes that commit them, and the run ends restored. The history of the run, the pushes included, is replayed by the harness.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatformServedByTheActivity_IsDiagnosedAndBouncedWithItsOwnProfile()
	{
		// Act
		await using BounceRun bounce = await BounceAsync();
		PortDownResultV2 result = bounce.Result;
		List<string> received = bounce.Received;
		NetTillerOrchestrationHarness harness = bounce.Harness;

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
		Assert.All(harness.Fleet.Device("r1").ConfigRequests, static request => Assert.True(request.Options.HasFlag(DeviceConfigOptions.CommitAfter)));
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		Assert.Contains($"{ORCH_PORT_DOWN_NAME}@{ORCH_PORT_DOWN_VERSION}", harness.ReplayedOrchestrations);
		Assert.Equal(2, harness.ReplayedOrchestrations.Count(static replayed => replayed == $"{ORCH_CONFIG_PUSH_NAME}@{ORCH_CONFIG_PUSH_VERSION}"));
	}

	/// <summary>
	/// Verifies that the profile is part of the recorded history: the activity is scheduled once with the device type of the target, and the completed activity holds the commands and patterns of the plug-in's platform,
	/// with the commit flag the reader derived from the commit model of its descriptor.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatform_RecordsItsProfileInTheHistory()
	{
		// Act
		await using BounceRun bounce = await BounceAsync();

		// Assert
		IReadOnlyList<HistoryEvent> history = await bounce.Harness.GetHistoryAsync(bounce.Run.Instance);
		TaskScheduledEvent scheduled = Assert.Single(history.OfType<TaskScheduledEvent>(), static activity => activity.Name == PROFILE_ACTIVITY);
		TaskCompletedEvent completed = Assert.Single(history.OfType<TaskCompletedEvent>(), activity => activity.TaskScheduledId == scheduled.EventId);
		PortProfileResultV2 recorded = _converter.Deserialize<PortProfileResultV2>(completed.Result!);
		Assert.NotNull(recorded.Profile);
		Assert.Equal(_converter.Serialize(AcmeProfile()), _converter.Serialize(recorded.Profile));
		Assert.True(recorded.Profile.CommitAfter);
		Assert.False(recorded.Profile.SharedCandidate);
		Assert.Contains(ACME, scheduled.Input!, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the decisions are the same on every run and on every replay: two independent runs of the same scenario end with the same result, the same commands reach the device in the same order, and the
	/// history of each holds the same recorded profile (the harness replays each history offline and fails a body that decides differently).
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatform_ReachesTheSameDecisionsOnEveryRun()
	{
		// Act
		await using BounceRun first = await BounceAsync();
		await using BounceRun second = await BounceAsync();
		string?[] firstProfiles = await RecordedProfilesAsync(first.Harness, first.Run);
		string?[] secondProfiles = await RecordedProfilesAsync(second.Harness, second.Run);

		// Assert
		Assert.Equal(_converter.Serialize(first.Result), _converter.Serialize(second.Result));
		Assert.Equal(first.Received, second.Received);
		Assert.Single(firstProfiles);
		Assert.Contains("acme show port", firstProfiles[0], StringComparison.Ordinal);
		Assert.Equal(firstProfiles, secondProfiles);
		Assert.Equal(first.Harness.ReplayedOrchestrations, second.Harness.ReplayedOrchestrations);
	}

	/// <summary>
	/// Verifies that the orchestration asks for the profile once and takes every later decision from what was recorded: an activity that would answer another profile the second time it is asked changes nothing, because a
	/// replay is served from the history. A body that asked again on a replay would reach another decision and fail the replay of the harness as non-deterministic.
	/// </summary>
	[Fact]
	public async Task PortDown_AnActivityThatWouldAnswerDifferentlyNextTime_IsAskedOnceAndReplayedFromTheHistory()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "eth1");
		PortProfileV2 other = AcmeProfile() with { StatusCommand = "other show port {interface}", DiagnosticCommands = ["other show port {interface}"] };
		harness.Fleet.OnPortProfile = (index, _) => new PortProfileResultV2(index == 0 ? AcmeProfile() : other);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("eth1"));

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		Assert.DoesNotContain(received, static command => command.StartsWith("other ", StringComparison.Ordinal));
		Assert.Contains($"{ORCH_PORT_DOWN_NAME}@{ORCH_PORT_DOWN_VERSION}", harness.ReplayedOrchestrations);
	}

	/// <summary>
	/// Verifies that the management interface of the plug-in's platform is protected from a bounce by the platform's own pattern, and that nothing is sent to it.
	/// </summary>
	[Fact]
	public async Task PortDown_APluginPlatformsManagementInterface_IsNeverBounced()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.PortProfiles[ACME] = AcmeProfile();
		List<string> received = ScriptBounce(harness.Fleet.Device("r1"), "sys0");

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf("sys0"));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, entry.Outcome);
		Assert.DoesNotContain("acme port sys0 down", received);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that what the activity serves decides, not the built-in table of the profiles package: a built-in type served with no profile is unsupported, and a type the built-ins do not support is supported once a profile is served.
	/// </summary>
	[Fact]
	public async Task PortDown_TheServedProfile_DecidesWhetherAPlatformIsSupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness withoutProfile = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		withoutProfile.Fleet.PortProfiles["cisco_ios"] = null;
		await using NetTillerOrchestrationHarness withProfile = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
