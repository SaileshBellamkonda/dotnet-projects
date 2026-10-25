// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the wait-until-reachable orchestration on the real in-process engine for the rule that decides whether a failed probe is probed again: the probe's own statement about the failure
/// (<c>IsRetriable</c> with its <c>FailureKind</c>) when it makes one, the code of the failure otherwise, and a failure nothing can classify is waited on.
/// </summary>
/// <remarks>
/// Every run's history is replayed offline by the harness, so each branch is also proven deterministic.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceWaitRetriableTests
{
	private static readonly TimeSpan _millis20 = TimeSpan.FromMilliseconds(20);
	private static readonly TimeSpan _millis50 = TimeSpan.FromMilliseconds(50);

	private static DeviceWaitInputV2 InputOf(TimeSpan timeout) => new(OrchestrationTestData.Target("r1")) { Timeout = timeout, Interval = _millis20, BackoffCoefficient = 1.0, MaxInterval = _millis50 };

	private static Task<HarnessRun<DeviceProbeResultV2>> WaitAsync(NetTillerOrchestrationHarness harness, DeviceWaitInputV2 input)
		=> harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a probe that reports its failure as final ends the wait at once, whatever the code says: no second probe and no timer.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeReportsTheFailureAsFinalWithARetriableCode_StopsWithoutWaiting()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED) { FailureKind = DeviceFailureKind.ConnectFailed, IsRetriable = false };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, run.Result.ErrorCode);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a probe that reports its failure as retriable is probed again whatever the code says (the activity's classification wins over the code), and that the wait ends connected.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeReportsTheFailureAsRetriableWithAFinalCode_KeepsWaiting()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = index => index < 2
			? new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED) { FailureKind = DeviceFailureKind.DeviceBusy, IsRetriable = true }
			: new DeviceProbeResultV2(true, "r1", 22);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a failure of the library that no category covers is waited on although the library does not call it retriable: the orchestration retries what it cannot classify, so a
	/// probe that failed for an unclassified reason is probed again until the deadline.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeFailureOfUnknownKindReportedAsFinal_IsWaitedOn()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = index => index < 2
			? new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED) { FailureKind = DeviceFailureKind.Unknown, IsRetriable = false }
			: new DeviceProbeResultV2(true, "r1", 22);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Probe"));
	}

	/// <summary>
	/// Verifies that an unclassified failure never lifts a code that a retry cannot fix: a probe of unknown kind whose code is authentication ends the wait at once.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeFailureOfUnknownKindWithAFinalCode_StopsWithoutWaiting()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED) { FailureKind = DeviceFailureKind.Unknown, IsRetriable = true };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Result.ErrorCode);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a failure raised without a code of the activity (the worker went away) is waited on: the probe is repeated after a durable timer until the device answers.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeRaisesAFailureWithoutACode_IsProbedAgainUntilTheDeviceAnswers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = index => index < 2
			? throw new InvalidOperationException("The worker went away.")
			: new DeviceProbeResultV2(true, "r1", 22);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a wait for a device that only ever raises a failure without a code ends at the deadline and not before, and that the result carries the unknown code and says it can be retried, so the wait does not end on a
	/// failure nobody classified. The number of probes is not asserted: on a loaded machine the first one alone can outlast the deadline.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ProbeRaisesAFailureWithoutACode_IsWaitedOnUntilTheDeadline()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw new InvalidOperationException("The worker went away.");
		TimeSpan deadline = TimeSpan.FromMilliseconds(500);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(deadline));

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, run.Result.ErrorCode);
		Assert.True(run.Result.IsRetriable);
		Assert.True(run.Result.Duration >= deadline, $"Waited only {run.Result.Duration}.");
	}

	/// <summary>
	/// Verifies that a failure raised with a code that a retry cannot fix is returned at once as a failed probe that says so (<c>IsRetriable</c> false): one probe, no timer.
	/// </summary>
	/// <param name="code">The code of the raised failure.</param>
	[Theory]
	[InlineData(DeviceErrorCodes.UNSUPPORTED)]
	[InlineData(DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(DeviceErrorCodes.AUTH_FAILED)]
	public async Task WaitUntilReachable_RaisedFailureThatCannotBeRetried_IsReturnedAtOnceAsFinal(string code)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw NetTillerFailure.Create(code, "The probe failed.");

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.False(run.Result.IsRetriable);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a failure raised with a transient code is waited on: the probe is repeated after a durable timer until the device answers.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_RaisedTransientFailure_IsWaitedOnUntilTheDeviceAnswers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = index => index < 2
			? throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The probe failed.")
			: new DeviceProbeResultV2(true, "r1", 22);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, InputOf(TimeSpan.FromSeconds(30)));

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that the failed probe the orchestration builds from a raised failure carries the port the target names, and zero when it names none: the orchestration holds no port of its own, because the port a call would have used is
	/// decided by the session protocol of the credential domain, which an orchestration body cannot ask.
	/// </summary>
	/// <param name="targetPort">The port of the target, or <see langword="null"/> for none.</param>
	/// <param name="expected">The port of the failed probe.</param>
	[Theory]
	[InlineData(null, 0)]
	[InlineData(2222, 2222)]
	public async Task WaitUntilReachable_RaisedFailure_ReportsThePortOfTheTargetOrZero(int? targetPort, int expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The probe failed.");
		DeviceWaitInputV2 input = new(new DeviceTargetV2("r1", "r1", targetPort)) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20, BackoffCoefficient = 1.0, MaxInterval = _millis50 };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await WaitAsync(harness, input);

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(expected, run.Result.Port);
	}
}
