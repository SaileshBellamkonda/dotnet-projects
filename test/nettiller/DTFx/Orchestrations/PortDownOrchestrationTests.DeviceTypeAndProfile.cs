// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;
using GoldBull.NetTiller.DTFx.Planning;

using Newtonsoft.Json.Linq;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PortDownOrchestrationTests
{
	/// <summary>Verifies that a detected device type, not the target's empty one, is carried by the status batch, the diagnostics batch and the single-status re-read.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_CarriesItOnEveryCommandCall()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.True(result.DeviceTypeDetected);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(result.Interfaces).Outcome);

		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		ScheduledActivity detect = Assert.Single(activities, static activity => activity.Name == DETECT_ACTIVITY);
		Assert.Null(detect.DeviceType);

		List<ScheduledActivity> afterDetection = [.. activities.Where(static activity => activity.Name != DETECT_ACTIVITY)];
		Assert.Equal(2, afterDetection.Count(static activity => activity.Name == SEND_BATCH_ACTIVITY));
		Assert.True(afterDetection.Count(static activity => activity.Name == SEND_ACTIVITY) >= 2);
		Assert.All(afterDetection, static activity => Assert.Equal(DETECTED, activity.DeviceType));
	}

	/// <summary>Verifies that both child config pushes of a bounce (shutdown and no shutdown) are started with the detected device type, and that it reaches their activities.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_StartsBothChildPushesWithIt()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Equal([DETECTED, DETECTED], await ChildPushDeviceTypesAsync(harness, run));
		Assert.Equal(2, device.ConfigRequests.Count);
		Assert.All(device.ConfigRequests, static request => Assert.Equal(DETECTED, request.Connection?.DeviceType));
	}

	/// <summary>Verifies that a device type the caller supplied is sent exactly as before: no detection runs, and every call and both pushes carry it.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeSupplied_SkipsDetectionAndCarriesItOnEveryCall()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "arista_eos", 95);
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.False(result.DeviceTypeDetected);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(result.Interfaces).Outcome);
		Assert.DoesNotContain("Detect", harness.Fleet.Operations("r1"));

		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal(2, activities.Count(static activity => activity.Name == SEND_BATCH_ACTIVITY));
		Assert.DoesNotContain(activities, static activity => activity.Name == DETECT_ACTIVITY);
		Assert.All(activities, static activity => Assert.Equal(DETECTED, activity.DeviceType));
		Assert.Equal([DETECTED, DETECTED], await ChildPushDeviceTypesAsync(harness, run));
		Assert.All(device.ConfigRequests, static request => Assert.Equal(DETECTED, request.Connection?.DeviceType));
	}

	/// <summary>Verifies that a detected device type with no port profile ends the device as Unsupported (still reporting the detected type), and that nothing is sent after the detection.</summary>
	[Fact]
	public async Task PortDown_DetectedTypeWithNoProfile_EndsUnsupportedAfterDetectionOnly()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "generic", 60);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.True(result.Unsupported);
		Assert.True(result.DeviceTypeDetected);
		Assert.Equal("generic", result.DeviceType);
		Assert.Empty(result.Interfaces);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a device that cannot be reached for detection ends as Failed with the connect error code (the detection's own, or ConnectFailed when it names none).</summary>
	[Theory]
	[InlineData(null, null, DeviceErrorCodes.CONNECT_FAILED, "could not be reached")]
	[InlineData(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.", DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.")]
	public async Task PortDown_DetectionCannotConnect_EndsFailedWithTheConnectErrorCode(string? errorCode, string? error, string expectedCode, string expectedErrorFragment)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnDetect = (_, _) => new DeviceDetectResultV2(false, "r1", 22, ErrorCode: errorCode, Error: error);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Contains(expectedErrorFragment, result.Error, StringComparison.Ordinal);
		Assert.True(result.DeviceTypeDetected);
		Assert.Null(result.DeviceType);
		Assert.False(result.Unsupported);
		Assert.Empty(result.Interfaces);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a detection activity that faults (a worker configuration failure) ends the device as Failed with that failure's code instead of faulting the orchestration.</summary>
	[Fact]
	public async Task PortDown_DetectionActivityFaults_EndsFailedWithTheFailureCode()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Per-request connection overrides are disabled.");
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.True(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
	}

	/// <summary>
	/// Verifies that a device type the caller supplied is followed by exactly one read of the platform's profile, before any read of the device, that the request names the type, and that the read reaches no device.
	/// </summary>
	[Fact]
	public async Task PortDown_DeviceTypeSupplied_ReadsTheProfileOnceBeforeAnyDeviceRead()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal(PROFILE_ACTIVITY, activities[0].Name);
		Assert.Equal(DETECTED, activities[0].DeviceType);
		Assert.Single(activities, static activity => activity.Name == PROFILE_ACTIVITY);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		Assert.Equal(DETECTED, Assert.Single(harness.Fleet.PortProfileRequests).Connection?.DeviceType);
		Assert.DoesNotContain("Profile", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a detected device type is followed by exactly one read of the profile, after the detection and with the detected type, and that nothing is sent to the device before it.
	/// </summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_ReadsTheProfileOnceAfterTheDetectionWithTheDetectedType()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal([DETECT_ACTIVITY, PROFILE_ACTIVITY], activities.Take(2).Select(static activity => activity.Name));
		Assert.Null(activities[0].DeviceType);
		Assert.Equal(DETECTED, activities[1].DeviceType);
		Assert.Single(activities, static activity => activity.Name == PROFILE_ACTIVITY);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
	}

	/// <summary>
	/// Verifies that no profile is read when no device type is known: a detection that finds nothing, and one that cannot reach the device, end the device exactly as they did before the profile was an activity.
	/// </summary>
	/// <param name="connected">Whether the detection reached the device.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PortDown_NoDeviceTypeKnown_ReadsNoProfile(bool connected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(connected, "r1", 22, ErrorCode: connected ? null : DeviceErrorCodes.CONNECT_FAILED);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(connected ? DeviceOutcome.Succeeded : DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(connected, run.Result.Unsupported);
		Assert.True(run.Result.DeviceTypeDetected);
		Assert.Null(run.Result.DeviceType);
		Assert.Equal(0, harness.Fleet.PortProfileCalls);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a platform for which the profile activity answers that it has none ends the device as Unsupported, without inspecting an interface or contacting the device, for a type the caller supplied and for a
	/// detected one (which is still reported), as the platforms without a profile always did.
	/// </summary>
	/// <param name="detect">Whether the device type is detected rather than supplied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PortDown_PlatformWithoutAProfile_EndsUnsupportedAfterTheProfileRead(bool detect)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "cisco_ioswlc", 80);
		DeviceTargetV2 target = detect ? new DeviceTargetV2("r1", "r1") : Target("generic");
		PortDownInputV2 input = FullPathInput(target);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.True(result.Unsupported);
		Assert.Equal(detect, result.DeviceTypeDetected);
		Assert.Equal(detect ? "cisco_ioswlc" : "generic", result.DeviceType);
		Assert.Empty(result.Interfaces);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		string[] expectedOperations = detect ? ["Detect"] : [];
		Assert.Equal(expectedOperations, harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a profile activity that faults (the worker refuses the request) ends the device as Failed with the failure's code and the device type that was known, instead of faulting the orchestration, and that
	/// nothing is read from or sent to the device.
	/// </summary>
	/// <param name="detect">Whether the device type is detected rather than supplied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PortDown_ProfileActivityFaults_EndsFailedWithTheFailureCode(bool detect)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		harness.Fleet.OnPortProfile = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Per-request connection overrides are disabled.");
		PortDownInputV2 input = FullPathInput(detect ? new DeviceTargetV2("r1", "r1") : IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("overrides are disabled", result.Error, StringComparison.Ordinal);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.Equal(detect, result.DeviceTypeDetected);
		Assert.False(result.Unsupported);
		Assert.Empty(result.Interfaces);
		string[] expectedOperations = detect ? ["Detect"] : [];
		Assert.Equal(expectedOperations, harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a profile the worker returns but the orchestration cannot compile (a pattern the linear-time engine does not support) ends the device as Failed with the Unsupported code and a message that names the
	/// pattern list, and that nothing is read from or sent to the device: the orchestration never judges a device by a profile it could not read.
	/// </summary>
	[Fact]
	public async Task PortDown_ProfileThatCannotBeCompiled_EndsFailedAsUnsupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		PortProfileV2 broken = BuiltInPortProfiles.Dto("cisco_ios")! with { OperUpPatterns = [@"(up)\1"] };
		harness.Fleet.PortProfiles["cisco_ios"] = broken;
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("OperUp", result.Error, StringComparison.Ordinal);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.False(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
		Assert.Empty(harness.Fleet.Operations("r1"));
	}
}
