// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests that every duration the step layer reports (the <c>Duration</c> of a result and the duration instrument) is read from the <see cref="TimeProvider"/> of the executor, so a fake
/// clock that a test advances during the device operation drives it and nothing sleeps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepDurationTests
{
	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	/// <summary>
	/// Verifies that the duration of a probe that the step timeout cut off is the time the clock advanced.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_WhenTheTimeoutCutsTheProbeOff_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		TimeSpan timeout = TimeSpan.FromSeconds(30);
		FakeNetTillerClient hung = new();
		hung.OnTestConnection = async _ =>
		{
			await Task.Delay(Timeout.Infinite, hung.LastProbeToken).ConfigureAwait(true);
			return new DeviceProbeResult { Connected = true, Host = "10.0.0.1" };
		};
		NetTillerCommandSteps steps = TestHarness.Commands(hung, stepOptions: TestHarness.StepOptions(o => o.StepTimeout = timeout), timeProvider: time);

		// Act
		Task<DeviceProbeResultV2> running = steps.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken);
		time.Advance(timeout);
		DeviceProbeResultV2 result = await running.ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(timeout, result.Duration);
	}

	/// <summary>
	/// Verifies that the duration of a detection, whether it found the device or failed, is the time the clock advanced during the operation.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient detecting = new()
		{
			OnDetectDeviceType = _ =>
			{
				time.Advance(TimeSpan.FromMilliseconds(250));
				return Task.FromResult(new DeviceTypeDetectionResult([], null, 0));
			},
		};
		FakeNetTillerClient busy = new()
		{
			OnDetectDeviceType = _ =>
			{
				time.Advance(TimeSpan.FromMilliseconds(40));
				throw new DeviceBusyException("all sessions in use");
			},
		};

		// Act
		DeviceDetectResultV2 detected = await TestHarness.Commands(detecting, timeProvider: time).DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceDetectResultV2 failed = await TestHarness.Commands(busy, timeProvider: time).DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(detected.Connected);
		Assert.Equal(TimeSpan.FromMilliseconds(250), detected.Duration);
		Assert.False(failed.Connected);
		Assert.Equal(TimeSpan.FromMilliseconds(40), failed.Duration);
	}

	/// <summary>
	/// Verifies that the duration of a command batch is the time the clock advanced while its commands ran.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, command, _) =>
			{
				time.Advance(TimeSpan.FromSeconds(2));
				return Task.FromResult(new CommandResult { Command = command, Output = "ok" });
			},
		};
		NetTillerCommandSteps steps = TestHarness.Commands(client, timeProvider: time);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show clock"]), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Completed);
		Assert.Equal(TimeSpan.FromSeconds(4), result.Duration);
	}

	/// <summary>
	/// Verifies that the duration of a configuration snapshot is the time the clock advanced while the client read it.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			OnGetConfig = (_, _) =>
			{
				time.Advance(TimeSpan.FromMilliseconds(750));
				return Task.FromResult("hostname r1");
			},
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client, timeProvider: time);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(750), snapshot.Duration);
	}

	/// <summary>
	/// Verifies that the duration of an applied configuration is the time the clock advanced while the lines were sent.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenApplied_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) =>
			{
				time.Advance(TimeSpan.FromMilliseconds(1500));
				return Task.FromResult(new ConfigResult { Output = "ok" });
			},
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client, timeProvider: time);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Equal(TimeSpan.FromMilliseconds(1500), result.Duration);
	}

	/// <summary>
	/// Verifies that the duration of a push that its guard skipped is the time the clock advanced while the guard's check ran.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheGuardSkipsThePush_ReportsTheClockAdvanceAsDuration()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, command, _) =>
			{
				time.Advance(TimeSpan.FromMilliseconds(400));
				return Task.FromResult(new CommandResult { Command = command, Output = " description uplink" });
			},
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client, timeProvider: time);
		DeviceConfigRequestV2 request = new(_lines) { Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink") };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Skipped);
		Assert.Empty(client.Configs);
		Assert.Equal(TimeSpan.FromMilliseconds(400), result.Duration);
	}

	/// <summary>
	/// Verifies that the duration instrument records the time the clock advanced during the operation, in milliseconds.
	/// </summary>
	[Fact]
	public async Task RunAsync_Telemetry_RecordsTheClockAdvanceAsDuration()
	{
		// Arrange
		using TestMeterFactory factory = new();
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = TestHarness.Executor(telemetry: new NetTillerStepTelemetry(factory), timeProvider: time);
		List<double> durations = [];

		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, meterListener) =>
		{
			if (factory.Meters.Contains(instrument.Meter) && instrument.Name.EndsWith(".duration", StringComparison.Ordinal))
			{
				meterListener.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<double>((_, value, _, _) => durations.Add(value));
		listener.Start();

		// Act
		await executor.RunAsync(
			NetTillerOperations.COMMAND_SEND,
			"cisco_ios",
			_ =>
			{
				time.Advance(TimeSpan.FromSeconds(3));
				return Task.FromResult(1);
			},
			CancellationToken.None).ConfigureAwait(true);

		// Assert
		Assert.Equal(3000d, Assert.Single(durations));
	}
}
