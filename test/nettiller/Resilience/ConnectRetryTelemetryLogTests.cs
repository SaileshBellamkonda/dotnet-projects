// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the Debug line that <see cref="ConnectRetryTelemetry"/> logs for each repeat of a connect step: the id and the name it is filtered on, which bounded values it carries, that nothing the failure says is logged, and that a logger
/// that fails does not fail the step.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryTelemetryLogTests : IDisposable
{
	private readonly EventLogger _logger = new();

	private readonly TelemetryRig _rig = new();

	/// <inheritdoc/>
	public void Dispose() => _rig.Dispose();

	/// <summary>
	/// Verifies that a repeat is logged once, at Debug, under the id 14000 and the name ConnectRetrying, with the device type, the attempt, the most attempts, the wait and the error type of the failure, and that neither the host nor the
	/// text of the failure is logged.
	/// </summary>
	[Fact]
	public void Retrying_WithALogger_LogsOneDebugLineWithBoundedValues()
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("Cisco_IOS", logger: _logger);
		ConnectRetry retry = new(2, 4, TimeSpan.FromMilliseconds(250), new DeviceConnectionException("no route to 10.9.8.7 with hunter2"));

		// Act
		telemetry.Retrying(retry);

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal(LogLevel.Debug, logged.Level);
		Assert.Equal(14000, logged.EventId);
		Assert.Equal("ConnectRetrying", logged.EventName);
		Assert.Equal("The connect step failed and will be repeated. DeviceType=cisco_ios, Attempt=2, MaxAttempts=4, DelayMs=250, ErrorType=connect_failed.", logged.Message);
		Assert.Equal("cisco_ios", logged.State["DeviceType"]);
		Assert.Equal(2, logged.State["Attempt"]);
		Assert.Equal(4, logged.State["MaxAttempts"]);
		Assert.Equal(250d, logged.State["DelayMs"]);
		Assert.Equal("connect_failed", logged.State["ErrorType"]);
		Assert.Null(logged.Exception);
		Assert.DoesNotContain("10.9.8.7", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of a library under NetTiller, which no classifier knows, is logged with the fallback error type and not with its type name or text.
	/// </summary>
	[Fact]
	public void Retrying_WithAFailureThatIsNotClassified_LogsTheFallbackErrorType()
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("cisco_ios", logger: _logger);
		ConnectRetry retry = new(1, 3, TimeSpan.FromSeconds(1), new InvalidOperationException("vendor text 10.1.1.1"));

		// Act
		telemetry.Retrying(retry);

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("_OTHER", logged.State["ErrorType"]);
		Assert.Equal(1000d, logged.State["DelayMs"]);
		Assert.DoesNotContain("10.1.1.1", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("InvalidOperationException", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device type that is not a bounded name (it holds a space and an address) is logged as the fixed fallback value, so the line has no free text from the caller, and that a timed-out connection has its own error type.
	/// </summary>
	[Fact]
	public void Retrying_WithAFreeFormDeviceType_LogsTheFixedFallbackValue()
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("Router 10.0.0.1", logger: _logger);
		ConnectRetry retry = new(1, 2, TimeSpan.FromMilliseconds(100), new DeviceConnectTimeoutException("slow"));

		// Act
		telemetry.Retrying(retry);

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("other", logged.State["DeviceType"]);
		Assert.Equal("connect_timeout", logged.State["ErrorType"]);
		Assert.DoesNotContain("10.0.0.1", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a logger that throws does not fail the connect step: the logger is asked to write the line, and whatever it throws is swallowed.
	/// </summary>
	[Fact]
	public void Retrying_WhenTheLoggerThrows_DoesNotThrow()
	{
		// Arrange
		ThrowingLogger logger = new();
		ConnectRetryTelemetry telemetry = _rig.Observer("cisco_ios", logger: logger);
		ConnectRetry retry = new(1, 2, TimeSpan.FromMilliseconds(100), new DeviceConnectionException("down"));

		// Act
		Exception? thrown = Record.Exception(() => telemetry.Retrying(retry));

		// Assert
		Assert.Null(thrown);
		Assert.Equal(1, logger.LogCalls);
	}

	/// <summary>
	/// Verifies that without a logger nothing is logged and the repeat is still counted.
	/// </summary>
	[Fact]
	public void Retrying_WithoutALogger_StillCountsTheRepeat()
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("linux");

		// Act
		telemetry.Retrying(new ConnectRetry(1, 2, TimeSpan.FromMilliseconds(100), new DeviceConnectionException("down")));

		// Assert
		Assert.Single(_rig.Meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Empty(_logger.Events);
	}
}
