// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the Debug lines that <see cref="SessionPoolTelemetry"/> logs when the pool closes a session on its own or closes one that a call gave back: the event, the bounded values, and that a logger that fails does not fail the pool.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionPoolTelemetryLogTests
{
	private readonly EventLogger _logger = new();

	private static SessionPoolTelemetry NewTelemetry(ILogger? logger) => new(new NetTillerTelemetry(meterFactory: null, new ManualTimeProvider()), logger);

	/// <summary>
	/// Verifies that an eviction is logged once, at Debug, with the device type and the reason, whatever the reason.
	/// </summary>
	/// <param name="reasonName">The name of the reason why the pool closed the session (the enumeration is internal, so a test method cannot take it).</param>
	[Theory]
	[InlineData(nameof(SessionPoolEviction.IdleTimeout))]
	[InlineData(nameof(SessionPoolEviction.Lifetime))]
	[InlineData(nameof(SessionPoolEviction.Closed))]
	[InlineData(nameof(SessionPoolEviction.Capacity))]
	[InlineData(nameof(SessionPoolEviction.DeviceSlot))]
	[InlineData(nameof(SessionPoolEviction.Disposed))]
	[InlineData(nameof(SessionPoolEviction.HealthCheck))]
	public void Evicted_WithALogger_LogsTheDeviceTypeAndTheReason(string reasonName)
	{
		// Arrange
		SessionPoolEviction reason = Enum.Parse<SessionPoolEviction>(reasonName);
		SessionPoolTelemetry telemetry = NewTelemetry(_logger);

		// Act
		telemetry.Evicted("Cisco_IOS", reason);

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal(LogLevel.Debug, logged.Level);
		Assert.Equal(NetTillerLogEvents.Pool.SESSION_EVICTED, logged.EventId);
		Assert.Equal("PooledSessionEvicted", logged.EventName);
		Assert.Equal("cisco_ios", logged.State["DeviceType"]);
		Assert.Equal(reason, logged.State["Reason"]);
		Assert.Null(logged.Exception);
	}

	/// <summary>
	/// Verifies that a session that a call gave back and the pool closed is logged once, at Debug, with the device type.
	/// </summary>
	[Fact]
	public void Discarded_WithALogger_LogsTheDeviceType()
	{
		// Arrange
		SessionPoolTelemetry telemetry = NewTelemetry(_logger);

		// Act
		telemetry.Discarded("cisco_ios");

		// Assert
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal(LogLevel.Debug, logged.Level);
		Assert.Equal(NetTillerLogEvents.Pool.SESSION_DISCARDED, logged.EventId);
		Assert.Equal("PooledSessionDiscarded", logged.EventName);
		Assert.Equal("cisco_ios", logged.State["DeviceType"]);
		Assert.Null(logged.Exception);
	}

	/// <summary>
	/// Verifies that a device type that is not a bounded name is logged as the fixed fallback value, in both lines, so no free text of a caller reaches the log.
	/// </summary>
	[Fact]
	public void Evicted_AndDiscarded_WithAFreeFormDeviceType_LogTheFixedFallbackValue()
	{
		// Arrange
		SessionPoolTelemetry telemetry = NewTelemetry(_logger);

		// Act
		telemetry.Evicted("Router 10.0.0.1", SessionPoolEviction.Lifetime);
		telemetry.Discarded("Router 10.0.0.1");

		// Assert
		Assert.Equal([NetTillerTelemetryNames.VALUE_OTHER, NetTillerTelemetryNames.VALUE_OTHER], _logger.Events.Select(static logged => logged.State["DeviceType"]));
		Assert.DoesNotContain("10.0.0.1", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a logger that throws does not fail the pool through the telemetry, for an eviction and for a discard: the logger is asked to write each of the two lines, and what it throws is swallowed.
	/// </summary>
	[Fact]
	public void Evicted_AndDiscarded_WhenTheLoggerThrows_DoNotThrow()
	{
		// Arrange
		ThrowingLogger logger = new();
		SessionPoolTelemetry telemetry = NewTelemetry(logger);

		// Act
		Exception? evicted = Record.Exception(() => telemetry.Evicted("cisco_ios", SessionPoolEviction.IdleTimeout));
		int callsAfterTheEviction = logger.LogCalls;
		Exception? discarded = Record.Exception(() => telemetry.Discarded("cisco_ios"));

		// Assert
		Assert.Null(evicted);
		Assert.Null(discarded);
		Assert.Equal(1, callsAfterTheEviction);
		Assert.Equal(2, logger.LogCalls);
	}
}
