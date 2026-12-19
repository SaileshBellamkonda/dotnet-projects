// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests read the experimental members of the recorded events

using System.Diagnostics;
using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="RecordingSinks"/>: every seam records its calls and can be told to refuse, and the logs and telemetry are captured as text and tags.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordingSinksTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PolicyContext Operation() => new() { Kind = DeviceOperationKind.Open, Host = "h", Port = 7, DeviceType = "linux", Identity = "h:7" };

	/// <summary>
	/// Verifies that the policy, the gate, the hook and the guard record what they saw and answer as they were told.
	/// </summary>
	/// <param name="name">The answer.</param>
	[Theory]
	[InlineData(nameof(RecordingVerdict.Allow))]
	[InlineData(nameof(RecordingVerdict.Deny))]
	[InlineData(nameof(RecordingVerdict.RequireApproval))]
	[InlineData(nameof(RecordingVerdict.Throw))]
	public async Task Governance_RecordsEveryCall_AndAnswersAsTold(string name)
	{
		// Arrange
		RecordingVerdict verdict = Enum.Parse<RecordingVerdict>(name);
		using RecordingSinks sinks = new();
		sinks.PolicyVerdict = sinks.GateVerdict = sinks.ApprovalVerdict = sinks.GuardVerdict = verdict;
		WriteGateRequest write = new() { DeviceType = "linux", Writes = [new GatedWrite { Kind = WriteKind.Operation, Text = "echo set /a" }] };
		DeviceOperationContext context = new(DeviceOperationKind.Open, "h", 7, "linux", "h:7", null, null, null, 0, null);
		ConnectionAttempt attempt = new() { Operation = Operation(), Number = 1, MaxAttempts = 1, Purpose = ConnectionPurpose.Session, CredentialFingerprint = "f" };

		// Act and Assert
		if (verdict == RecordingVerdict.Throw)
		{
			_ = Assert.Throws<InvalidOperationException>(() => sinks.Policy.Evaluate(Operation(), ["echo set /a"]));
			_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sinks.WriteGate.EvaluateAsync(write, Ct));
			_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sinks.Approval.RequestAsync(context, Ct));
			_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sinks.Guard.EvaluateAsync(attempt, Ct));
		}
		else
		{
			CommandPolicyDecision policy = sinks.Policy.Evaluate(Operation(), ["echo set /a"]);
			CommandPolicyDecision gate = await sinks.WriteGate.EvaluateAsync(write, Ct);
			ApprovalDecision approval = await sinks.Approval.RequestAsync(context, Ct);
			ConnectionGuardDecision guard = await sinks.Guard.EvaluateAsync(attempt, Ct);
			Assert.Equal(verdict == RecordingVerdict.Allow, policy.Allowed);
			Assert.Equal(verdict == RecordingVerdict.RequireApproval, policy.RequiresApproval);
			Assert.Equal(policy, gate);
			Assert.Equal(verdict == RecordingVerdict.Allow, approval.Allowed);
			Assert.Equal(verdict == RecordingVerdict.Allow, guard.Allowed);
		}

		await sinks.Guard.ObserveAsync(attempt, new ConnectionAttemptOutcome { Result = ConnectionAttemptResult.Connected });
		Assert.Equal(["echo set /a"], Assert.Single(sinks.PolicyCalls).Texts);
		Assert.Same(write, Assert.Single(sinks.GateCalls));
		Assert.Same(context, Assert.Single(sinks.ApprovalCalls));
		Assert.Same(attempt, Assert.Single(sinks.GuardCalls));
		_ = Assert.Single(sinks.GuardOutcomes);
	}

	/// <summary>
	/// Verifies that an approval grants the reason code that the recording policy asks for.
	/// </summary>
	[Fact]
	public async Task Approval_GrantsTheCodeThatThePolicyAsksFor()
	{
		// Arrange
		using RecordingSinks sinks = new() { PolicyVerdict = RecordingVerdict.RequireApproval };

		// Act
		CommandPolicyDecision asked = sinks.Policy.Evaluate(Operation(), ["echo set /a"]);
		ApprovalDecision granted = await sinks.Approval.RequestAsync(new DeviceOperationContext(DeviceOperationKind.Open, "h", 7, "linux", "h:7", null, null, null, 0, null), Ct);

		// Assert
		Assert.Contains(asked.ReasonCode, granted.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the audit and transcript sinks keep what they are given in order, and that the audit sink can fail.
	/// </summary>
	[Fact]
	public async Task AuditAndTranscript_KeepTheEntries_AndTheAuditCanFail()
	{
		// Arrange
		using RecordingSinks sinks = new();
		AuditEvent audit = new() { Timestamp = DateTimeOffset.UnixEpoch, Kind = DeviceOperationKind.Open, Host = "h", Port = 7, DeviceType = "linux", Identity = "h:7", Outcome = AuditOutcome.Succeeded, Duration = TimeSpan.Zero };

		// Act
		await sinks.Audit.WriteAsync(audit, Ct);
		await using (ISessionTranscript transcript = await sinks.Transcripts.OpenAsync(new TranscriptSessionInfo { SessionId = Guid.Empty, DeviceType = "linux" }, Ct))
		{
			await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Write, "show"), Ct);
		}

		sinks.AuditFails = true;

		// Assert
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await sinks.Audit.WriteAsync(audit, Ct));
		Assert.Same(audit, Assert.Single(sinks.AuditEvents));
		Assert.Equal("show", Assert.Single(sinks.TranscriptEntries).Text);
	}

	/// <summary>
	/// Verifies that a log entry keeps its category, level, id and rendered text, and the type of an exception but not its message.
	/// </summary>
	[Fact]
	public void Logging_KeepsTheRenderedTextOnly()
	{
		// Arrange
		using RecordingSinks sinks = new();
		ILogger logger = sinks.Logging.CreateLogger("kit");

		// Act
		using (logger.BeginScope("scope"))
		{
			logger.Log(LogLevel.Warning, new EventId(12, "kit"), "value-1", new IOException("secret-fake"), static (state, _) => $"saw {state}");
		}

		logger.Log(LogLevel.Debug, default, "value-2", null, static (state, _) => state);
		sinks.Logging.Dispose();

		// Assert
		Assert.True(logger.IsEnabled(LogLevel.Trace));
		Assert.Equal("value-2", sinks.LogEntries[1].Text);
		RecordedLogEntry entry = sinks.LogEntries[0];
		Assert.Equal(("kit", LogLevel.Warning, 12, "saw value-1 (IOException)"), (entry.Category, entry.Level, entry.EventId, entry.Text));
	}

	/// <summary>
	/// Verifies that spans of the library's source are recorded with their tags, and measurements of its meter in the scope of the sinks only, of every number type.
	/// </summary>
	[Fact]
	public void Telemetry_RecordsSpansAndTheMeasurementsOfItsScope()
	{
		// Arrange
		object scope = new();
		using RecordingSinks sinks = new(scope);
		using ActivitySource source = new(NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME);
		using Meter meter = new(new MeterOptions(NetTillerTelemetryNames.METER_NAME) { Scope = scope });
		using Meter foreign = new(new MeterOptions(NetTillerTelemetryNames.METER_NAME) { Scope = new object() });
		string marker = Guid.NewGuid().ToString("N");

		// Act
		using (Activity? activity = source.StartActivity("kit.span"))
		{
			_ = activity?.SetTag("marker", marker);
		}

		meter.CreateCounter<long>("kit.long").Add(2, new KeyValuePair<string, object?>("outcome", "success"));
		meter.CreateCounter<int>("kit.int").Add(3);
		meter.CreateHistogram<double>("kit.double").Record(1.5);
		foreign.CreateCounter<long>("kit.foreign").Add(1);

		// Assert
		Assert.Single(sinks.Activities, activity => activity.Name == "kit.span" && Equals(activity.Tags["marker"], marker));
		Assert.Equal([("kit.long", 2d), ("kit.int", 3d), ("kit.double", 1.5d)], sinks.Measurements.Select(static measurement => (measurement.Instrument, measurement.Value)));
		Assert.Equal("success", sinks.Measurements[0].Tags["outcome"]);
	}
}
