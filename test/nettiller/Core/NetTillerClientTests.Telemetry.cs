// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientTests
{
	#region Telemetry and logging

	/// <summary>
	/// Verifies the instruments of a successful operation and that the tags are bounded to the device type and the outcome.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_RecordsBoundedTelemetry()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, Name: "core-sw01"), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(h.Recorder.Of("nettiller.session.connect.attempts"));
		Assert.Single(h.Recorder.Of("nettiller.session.connect.duration"));
		Assert.Empty(h.Recorder.Of("nettiller.session.connect.failures"));
		Assert.Single(h.Recorder.Of("nettiller.command.runs"));
		Assert.Single(h.Recorder.Of("nettiller.command.duration"));
		Assert.Empty(h.Recorder.Of("nettiller.command.failures"));
		Assert.Equal("success", h.Recorder.Of("nettiller.command.duration")[0].Tags["outcome"]);
		Assert.All(h.Recorder.Measurements, static measurement =>
		{
			Assert.All(measurement.Tags.Keys, static key => Assert.Contains(key, _boundedTagKeys));
			Assert.Equal("linux", measurement.Tags["device.type"]);
			Assert.DoesNotContain(HOST, measurement.Tags.Values.Select(static value => value?.ToString()), StringComparer.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that a failed connection is counted with its outcome, as a failed connect and a failed command (the call as a whole), and that the log names the host but carries no credentials. The failure
	/// is thrown to the caller, which owns reporting it, so the client logs it at Debug level only.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAuthenticationFails_CountsTheFailureAndLogsWithoutSecrets()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = "enable-secret-value");
		h.Farm.Factory.FailNextConnect(new DeviceAuthenticationException("Authentication to 'device.example.com:22' failed. Verify the configured credentials."));

		// Act
		await Assert.ThrowsAsync<DeviceAuthenticationException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));

		// Assert
		CapturedMeasurement failure = Assert.Single(h.Recorder.Of("nettiller.session.connect.failures"));
		Assert.Equal("auth", failure.Tags["outcome"]);
		CapturedMeasurement commandFailure = Assert.Single(h.Recorder.Of("nettiller.command.failures"));
		Assert.Equal("auth", commandFailure.Tags["outcome"]);
		Assert.Empty(h.Recorder.Of("nettiller.session.active"));
		Assert.All(h.Logger.Entries, static entry => Assert.Equal(LogLevel.Debug, entry.Level));
		Assert.Contains(h.Logger.Entries, static entry => entry.Message.Contains("device.example.com", StringComparison.Ordinal));
		Assert.DoesNotContain(TestSessions.PASSWORD, h.Logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("enable-secret-value", h.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of the operation on an open session is thrown to the caller and logged at Debug level only (the caller
	/// owns reporting it), naming the operation and the bounded outcome but not the message of an exception that may hold text of the device (the message of a NetTiller exception is fixed text and may be logged).
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationFails_LogsAtDebugLevelOnlyWithoutTheMessage()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		await Assert.ThrowsAsync<IOException>(() => h.Client.ExecuteAsync<string>(
			_linuxTarget,
			(_, _) => throw new IOException("message-that-may-hold-device-output"),
			Ct));

		// Assert
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		CapturedLog log = Assert.Single(h.Logger.Entries, static entry => entry.Message.StartsWith("Operation command", StringComparison.Ordinal) && entry.Message.Contains("failed", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Debug, log.Level);
		Assert.Contains("Outcome=error", log.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("message-that-may-hold-device-output", h.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the outcome mapping covers every failure category with a fixed, bounded value.
	/// </summary>
	/// <param name="failureType">The failure type.</param>
	/// <param name="expected">The expected outcome tag value.</param>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException), "auth")]
	[InlineData(typeof(DeviceHostKeyException), "host_key")]
	[InlineData(typeof(DeviceConnectTimeoutException), "connect_timeout")]
	[InlineData(typeof(DeviceConnectionException), "connect")]
	[InlineData(typeof(DeviceBusyException), "busy")]
	[InlineData(typeof(DeviceReadTimeoutException), "read_timeout")]
	[InlineData(typeof(DeviceReadException), "nettiller")]
	[InlineData(typeof(DevicePromptNotFoundException), "prompt")]
	[InlineData(typeof(DeviceConfigException), "config")]
	[InlineData(typeof(DeviceCommitOutcomeUnknownException), "commit_unknown")]
	[InlineData(typeof(DeviceModeException), "mode")]
	[InlineData(typeof(DeviceUnsupportedException), "unsupported")]
	[InlineData(typeof(DeviceFileTransferException), "transfer")]
	[InlineData(typeof(NetTillerException), "nettiller")]
	[InlineData(typeof(OperationCanceledException), "canceled")]
	[InlineData(typeof(InvalidOperationException), "error")]
	public void OutcomeFor_MapsEveryFailureToABoundedValue(Type failureType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failureType);
		Exception failure = (Exception)Activator.CreateInstance(failureType)!;

		// Act
		string outcome = NetTillerTagValues.OutcomeOf(failure);

		// Assert
		Assert.Equal(expected, outcome);
		Assert.Equal("success", NetTillerTagValues.OutcomeOf(null));
	}

	#endregion

	#region Failure messages

	/// <summary>
	/// Verifies that a provider failure propagates unchanged and nothing is connected or held.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheCredentialProviderFails_PropagatesBeforeConnecting()
	{
		// Arrange
		Harness h = CreateHarness(provider: new ThrowingCredentialProvider());

		// Act & Assert
		await Assert.ThrowsAsync<TimeoutException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));
		Assert.Empty(h.Farm.Factory.Connections);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	#endregion
}
