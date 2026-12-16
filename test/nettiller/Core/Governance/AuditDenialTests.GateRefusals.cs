// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class AuditDenialTests
{
	/// <summary>
	/// Verifies that a refusal by a session write gate is audited as Denied: one event with the reason code of the gate and no command text, for a command that is sent on the session of a one-shot call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGateRefusal_IsAuditedAsOneDeniedEvent_WithNoCommandText()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static _ => "gate.readonly");
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, SECRET_COMMAND, cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.readonly", auditEvent.ReasonCode);
		Assert.Equal(DeviceOperationKind.SendCommand, auditEvent.Kind);
		Assert.Null(auditEvent.FailureKind);
		Assert.DoesNotContain("hunter2", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a gate that throws denies and is audited with the reason code of a gate that failed, not with what it threw.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGateThatThrows_IsAuditedAsDenied_WithTheGateFailedCode()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static _ => throw new InvalidOperationException("gate-secret-3377"));
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(SessionWriteGates.FAILED_CODE, auditEvent.ReasonCode);
		Assert.DoesNotContain("gate-secret", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the event follows the refusal and not the exception: a caller-defined operation that catches the refusal of a write and goes on to return a result still leaves one Denied event, because a refusal happened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGateRefusalTheBodyCatches_IsStillAuditedAsDenied()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static text => text == "reload" ? "gate.readonly" : null);
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, writeGate: gate);

		// Act
		string result = await rig.Client.ExecuteAsync(
			Target,
			async (session, token) =>
			{
				try
				{
					_ = await session.SendCommandAsync("reload", null, token);
				}
				catch (DeviceUnsupportedException)
				{
					// The step goes on, as the configuration step does after a refused rollback line.
				}

				return (await session.SendCommandAsync("uname -r", null, token)).Output;
			},
			Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result, StringComparison.Ordinal);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.readonly", auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that one call that is refused twice leaves one event, and that it carries the reason code of the first refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TwoRefusalsInOneCall_LeaveOneEvent_WithTheFirstReasonCode()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static text => text switch { "first" => "gate.first", "second" => "gate.second", _ => null });
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, writeGate: gate);

		// Act
		_ = await rig.Client.ExecuteAsync(
			Target,
			async (session, token) =>
			{
				foreach (string command in (string[])["first", "second"])
				{
					try
					{
						_ = await session.SendCommandAsync(command, null, token);
					}
					catch (DeviceUnsupportedException)
					{
						// Refused; the next one is tried.
					}
				}

				return 0;
			},
			Ct);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.first", auditEvent.ReasonCode);
	}
}
