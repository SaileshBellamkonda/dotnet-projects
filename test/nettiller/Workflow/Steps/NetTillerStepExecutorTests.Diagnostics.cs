// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerStepExecutorTests
{
	#region Logging

	private static NetTillerStepExecutor LoggingExecutor(CapturingLogger logger, ManualTimeProvider? time = null)
		=> TestHarness.Executor(timeProvider: time, logger: logger);

	/// <summary>
	/// Verifies that a classified failure is logged as exactly one line at Warning, without an exception object, naming the code, the
	/// operation, and the device type, and never the failure message (which can quote a configuration line or device output).
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceReadTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceCommitOutcomeUnknownException), DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData(typeof(DevicePromptNotFoundException), DeviceErrorCodes.PROMPT_NOT_FOUND)]
	[InlineData(typeof(DeviceConfigException), DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(typeof(DeviceModeException), DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	[InlineData(typeof(DeviceUnsupportedException), DeviceErrorCodes.UNSUPPORTED)]
	[InlineData(typeof(DeviceFileTransferException), DeviceErrorCodes.TRANSFER_FAILED)]
	[InlineData(typeof(TimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(OperationCanceledException), DeviceErrorCodes.TIMEOUT)]
	public async Task RunAsync_ClassifiedFailure_LogsOneWarningLineWithoutTheException(Type exceptionType, string expectedCode)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		Exception thrown = (Exception)Activator.CreateInstance(exceptionType, "message-with-device-output-and-a-secret")!;

		// Act
		await CaptureFailureAsync(executor, _ => throw thrown, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={expectedCode}", entry.Message, StringComparison.Ordinal);
		Assert.Contains(OPERATION, entry.Message, StringComparison.Ordinal);
		Assert.Contains("DeviceType=cisco_ios", entry.Message, StringComparison.Ordinal);
		Assert.Contains("Device=unspecified", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("message-with-device-output-and-a-secret", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a call site that passes the target gets the device's host and port in the line, with the configured port when the
	/// target names none, for a classified failure and for an unclassified one.
	/// </summary>
	[Theory]
	[InlineData(830, "Device=sw01.example.net:830")]
	[InlineData(null, "Device=sw01.example.net:22")]
	public async Task RunAsync_WithATarget_NamesTheDeviceInTheLogLines(int? port, string expected)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		DeviceTarget target = new("sw01.example.net", port);

		// Act
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new DeviceConnectionException("refused"), CancellationToken.None, target: target)).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "cisco_ios", _ => throw new InvalidOperationException("defect"), CancellationToken.None, target: target)).ConfigureAwait(true);

		// Assert
		Assert.Equal(2, logger.Entries.Count);
		Assert.All(logger.Entries, entry => Assert.Contains(expected, entry.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a failure no code describes is logged as an error with its exception, once.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnknownFailure_LogsOneErrorWithTheException()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);
		InvalidOperationException thrown = new("defect");

		// Act
		await CaptureFailureAsync(executor, _ => throw thrown, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(thrown, entry.Exception);
		Assert.Contains("Code=Unknown", entry.Message, StringComparison.Ordinal);
		Assert.Contains(OPERATION, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an operation-specific classification also logs one Warning line, with the classified code.
	/// </summary>
	[Fact]
	public async Task RunAsync_ClassifiedByTheOperation_LogsOneWarningLineWithThatCode()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		await CaptureFailureAsync(executor, _ => throw new InvalidOperationException("defect"), classify: _ => DeviceErrorCodes.VERIFY_FAILED, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={DeviceErrorCodes.VERIFY_FAILED}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a step timeout is one Warning line, and that a timeout during a commit is logged with its own code.
	/// </summary>
	/// <param name="commitRequested">Whether the operation may commit.</param>
	/// <param name="expectedCode">The expected code.</param>
	[Theory]
	[InlineData(false, DeviceErrorCodes.TIMEOUT)]
	[InlineData(true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	public async Task RunAsync_StepTimeout_LogsOneWarningLine(bool commitRequested, string expectedCode)
	{
		// Arrange
		CapturingLogger logger = new();
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger, time);

		// Act
		Task<int> running = executor.RunAsync<int>(OPERATION, "cisco_ios", async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, CancellationToken.None, commitRequested: commitRequested);
		time.Advance(TimeSpan.FromMinutes(5));
		await Assert.ThrowsAsync<StepFailureException>(() => running).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={expectedCode}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transport failure that is converted into a result is still logged once, and that the device type tag stays bounded.
	/// </summary>
	[Theory]
	[InlineData(null, "DeviceType=unspecified")]
	[InlineData("cisco_ios", "DeviceType=cisco_ios")]
	[InlineData("10.0.0.1 with spaces", "DeviceType=other")]
	public async Task RunAsync_TransportFailureConvertedToAResult_LogsOneWarningWithABoundedDeviceType(string? deviceType, string expected)
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		int result = await executor.RunAsync<int>(
			OPERATION,
			deviceType,
			_ => throw new DeviceConnectionException("refused"),
			CancellationToken.None,
			onTransportFailure: _ => -1).ConfigureAwait(true);

		// Assert
		Assert.Equal(-1, result);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains(expected, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a success and a failure the operation raised itself (a deterministic answer to a malformed request) log nothing.
	/// </summary>
	[Fact]
	public async Task RunAsync_SuccessAndPassThroughFailure_LogNothing()
	{
		// Arrange
		CapturingLogger logger = new();
		NetTillerStepExecutor executor = LoggingExecutor(logger);

		// Act
		await executor.RunAsync(OPERATION, "cisco_ios", _ => Task.FromResult(1), CancellationToken.None).ConfigureAwait(true);
		await CaptureFailureAsync(executor, _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "not allowed"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Empty(logger.Entries);
	}

	#endregion

	#region Transport failures

	/// <summary>
	/// Verifies that a transport failure is converted into a result when the caller asks for that, and only then.
	/// </summary>
	[Fact]
	public async Task RunAsync_TransportFailure_ConvertedToResultWhenRequested()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		string result = await executor.RunAsync<string>(
			OPERATION,
			null,
			_ => throw new DeviceAuthenticationException($"bad {TestHarness.PASSWORD}"),
			CancellationToken.None,
			onTransportFailure: info => $"{info.Code}:{info.Message}").ConfigureAwait(true);

		// Assert
		Assert.Equal("AuthFailed:bad ***", result);
	}

	/// <summary>
	/// Verifies that a non-transport failure, and a failure the operation raised itself, still throw when a converter is supplied.
	/// </summary>
	[Fact]
	public async Task RunAsync_NonTransportFailure_StillThrowsWithConverter()
	{
		// Arrange
		NetTillerStepExecutor executor = TestHarness.Executor();

		// Act
		StepFailureException unsupported = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(
			OPERATION, null, _ => throw new DeviceUnsupportedException("nope"), CancellationToken.None, onTransportFailure: _ => "converted")).ConfigureAwait(true);
		StepFailureException own = await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<string>(
			OPERATION, null, _ => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "already shaped"), CancellationToken.None, onTransportFailure: _ => "converted")).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", unsupported.Message, StringComparison.Ordinal);
		Assert.Equal("[NT:AuthFailed] already shaped", own.Message);
	}

	#endregion

	#region Telemetry

	/// <summary>
	/// Verifies that the instruments carry only the bounded tags, count runs and failures, and never see the host.
	/// </summary>
	[Fact]
	public async Task RunAsync_Telemetry_UsesOnlyBoundedTags()
	{
		// Arrange
		using TestMeterFactory factory = new();
		NetTillerStepTelemetry telemetry = new(factory);
		NetTillerStepExecutor executor = TestHarness.Executor(telemetry: telemetry);
		List<(string Instrument, double Value, Dictionary<string, object?> Tags)> measurements = [];

		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, meterListener) =>
		{
			if (factory.Meters.Contains(instrument.Meter))
			{
				meterListener.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray().ToDictionary(static t => t.Key, static t => t.Value))));
		listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray().ToDictionary(static t => t.Key, static t => t.Value))));
		listener.Start();

		// Act
		await executor.RunAsync(OPERATION, "cisco_ios", _ => Task.FromResult(1), CancellationToken.None).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => executor.RunAsync<int>(OPERATION, "10.0.0.1 weird host name!", _ => throw new DeviceBusyException("busy"), CancellationToken.None)).ConfigureAwait(true);

		// Assert
		string[] allowedKeys = ["device.type", "operation", "outcome"];
		Assert.NotEmpty(measurements);
		Assert.All(measurements, measurement => Assert.All(measurement.Tags.Keys, key => Assert.Contains(key, allowedKeys)));
		Assert.All(measurements.SelectMany(static m => m.Tags.Values), value => Assert.DoesNotContain("10.0.0.1", value?.ToString() ?? string.Empty, StringComparison.Ordinal));

		string prefix = $"step.nettiller.{OPERATION}";
		Assert.Equal(2, measurements.Count(m => m.Instrument == $"{prefix}.runs"));
		Assert.Single(measurements, m => m.Instrument == $"{prefix}.failures");
		Assert.Contains(measurements, m => m.Instrument == $"{prefix}.runs" && (string?)m.Tags["outcome"] == "success" && (string?)m.Tags["device.type"] == "cisco_ios");
		Assert.Contains(measurements, m => m.Instrument == $"{prefix}.runs" && (string?)m.Tags["outcome"] == "failure" && (string?)m.Tags["device.type"] == "other");
		Assert.Equal(2, measurements.Count(m => m.Instrument == $"{prefix}.duration"));

		double active = measurements.Where(m => m.Instrument == $"{prefix}.active").Sum(static m => m.Value);
		Assert.Equal(0, active);
	}

	/// <summary>
	/// Verifies the device type tag normalization.
	/// </summary>
	[Theory]
	[InlineData(null, "unspecified")]
	[InlineData("", "unspecified")]
	[InlineData("  ", "unspecified")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("a-b_c9", "a-b_c9")]
	[InlineData("10.0.0.1", "other")]
	[InlineData("has space", "other")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "other")]
	public void NormalizeDeviceType_BoundsTagValues(string? deviceType, string expected)
	{
		// Act and Assert
		Assert.Equal(expected, NetTillerStepTelemetry.NormalizeDeviceType(deviceType));
	}

	#endregion
}
