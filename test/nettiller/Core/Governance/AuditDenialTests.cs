// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the refusals that the audit records as <see cref="AuditOutcome.Denied"/>: a command policy, a session write gate and an approval hook each leave exactly one event for the call, with the reason code and the actor,
/// and with no command text, whatever the call (or a step inside it) did with the refusal afterwards; a refusal that is not a decision of governance stays <see cref="AuditOutcome.Failed"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditDenialTests
{
	private const string SECRET_COMMAND = "enable secret hunter2-4711";

	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static DeviceTarget CiscoTarget => new(ClientRig.HOST, DeviceType: "cisco_ios");

	/// <summary>Gets one row for each member of the client that a command policy judges.</summary>
	/// <value>The kinds.</value>
	public static TheoryData<DeviceOperationKind> PolicyKinds =>
	[
		DeviceOperationKind.SendCommand,
		DeviceOperationKind.SendCommands,
		DeviceOperationKind.SendConfig,
		DeviceOperationKind.GetConfig,
	];

	private static CommandPolicy DenyAll()
	{
		CommandPolicyOptions options = new();
		options.DenyPatterns.Add(".");
		return CommandPolicy.Create(options, "configure");
	}

	private static AuditOperationFilter AuditOf(RecordingAuditSink sink, ManualTimeProvider time) => new([sink], time, _limit);

	private static Task CallAsync(ClientRig rig, DeviceOperationKind kind, string command, DeviceTarget? target = null)
	{
		DeviceTarget device = target ?? (kind == DeviceOperationKind.SendConfig ? CiscoTarget : Target);
		return kind switch
		{
			DeviceOperationKind.SendCommand => rig.Client.SendCommandAsync(device, command, cancellationToken: Ct),
			DeviceOperationKind.SendCommands => rig.Client.SendCommandsAsync(device, [command], cancellationToken: Ct),
			DeviceOperationKind.SendConfig => rig.Client.SendConfigAsync(device, [command], cancellationToken: Ct),
			DeviceOperationKind.GetConfig => rig.Client.GetConfigAsync(device, ConfigSource.Running, new ConfigRetrievalOptions { Command = command }, Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};
	}

	/// <summary>
	/// Verifies, for each member that a command policy judges, that a refusal by the policy is audited: exactly one event with the outcome Denied and the reason code of the policy, the kind and the device of the call, the count
	/// of its lines, no classification of a failure, a duration of zero, and nothing opened for it.
	/// </summary>
	/// <param name="kind">The member of the client.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(PolicyKinds))]
	public async Task APolicyRefusal_IsAuditedAsOneDeniedEvent(DeviceOperationKind kind)
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, policies: [DenyAll()]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => CallAsync(rig, kind, SECRET_COMMAND));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(kind, auditEvent.Kind);
		Assert.Equal(ClientRig.HOST, auditEvent.Host);
		Assert.Equal(1, auditEvent.CommandCount);
		Assert.Null(auditEvent.FailureKind);
		Assert.Null(auditEvent.Actor);
		Assert.Equal(TimeSpan.Zero, auditEvent.Duration);
		Assert.True(auditEvent.Sequence > 0);
		Assert.Contains("policy.denied", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the event of a refusal holds no text of the command, whatever the way the event is printed: neither the command nor a fragment of it is in any member or in the text of the event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ADeniedEvent_HoldsNoTextOfTheCommand()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, policies: [DenyAll()]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, SECRET_COMMAND, cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		string text = auditEvent.ToString();
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
		Assert.DoesNotContain("enable secret", text, StringComparison.Ordinal);
		Assert.All(typeof(AuditEvent).GetProperties().Where(static property => property.PropertyType == typeof(string)), property => Assert.DoesNotContain("hunter2", property.GetValue(auditEvent) as string ?? string.Empty, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a policy that throws is a refusal like any other: it is audited as Denied with the reason code of a policy that failed, and what it threw is in neither the event nor the exception.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task APolicyThatThrows_IsAuditedAsDenied_WithThePolicyFailedCode()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Throws = new InvalidOperationException("secret-detail-9911") };
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.failed", auditEvent.ReasonCode);
		Assert.DoesNotContain("secret-detail", auditEvent.ToString() + refusal, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the actor of the call is recorded as its identifier only, and that a call without an actor records none: the roles, which are asserted text, are not in the event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ADeniedEvent_CarriesTheActorId_AndNoActorWhenThereIsNone()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, policies: [DenyAll()]);
		OperationActor alice = new("alice", ["network-operator"]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target with { Actor = alice }, "uname -r", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(["alice", null], sink.Events.Select(static auditEvent => auditEvent.Actor));
		Assert.DoesNotContain("network-operator", sink.Events[0].ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the actor is recorded on the events of a call that is not denied too: a success carries the identifier of the actor of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ASucceededEvent_CarriesTheActorId()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time);

		// Act
		_ = await rig.Client.SendCommandAsync(Target with { Actor = new OperationActor("bob") }, "uname -r", cancellationToken: Ct);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal("bob", auditEvent.Actor);
		Assert.Null(auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that a refusal by an approval hook is audited as Denied, not as a failure: one event with the reason code of the hook and no classification, and that nothing was opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnApprovalRefusal_IsAuditedAsOneDeniedEvent()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		using ClientRig rig = new(filters: [AuditOf(sink, time), new ApprovalOperationFilter([hook], time, _limit)], time: time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("change-window.closed", auditEvent.ReasonCode);
		Assert.Null(auditEvent.FailureKind);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a hook that fails (it throws) denies like a hook that says no, and that the reason code of the failure, not what the hook threw, is recorded.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnApprovalHookThatFails_IsAuditedAsDenied_WithTheApprovalFailedCode()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new InvalidOperationException("ticket-secret-5521") };
		using ClientRig rig = new(filters: [AuditOf(sink, time), new ApprovalOperationFilter([hook], time, _limit)], time: time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(ApprovalOperationFilter.FAILED_CODE, auditEvent.ReasonCode);
		Assert.DoesNotContain("ticket-secret", auditEvent.ToString(), StringComparison.Ordinal);
	}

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

	/// <summary>
	/// Verifies that a denial belongs to its call: a pooled session that one call had refused serves the next call, which succeeds and is audited as a success.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ADenial_DoesNotLeakIntoTheNextCallOnAPooledSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static text => text == "reload" ? "gate.readonly" : null);
		using ClientRig rig = new(
			static options =>
			{
				options.SessionPoolEnabled = true;
				options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
				options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
			},
			filters: [AuditOf(sink, time)],
			time: time,
			writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", cancellationToken: Ct));
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal([AuditOutcome.Denied, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal(["gate.readonly", null], sink.Events.Select(static auditEvent => auditEvent.ReasonCode));
	}

	/// <summary>
	/// Verifies that a refusal by a filter of a plugin is not a decision of governance and stays a failed operation with the classification of the exception.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ARefusalByAPluginFilter_StaysFailed()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, time), new RefusingFilter()], time: time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.Unsupported, auditEvent.FailureKind);
		Assert.Null(auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that a client with no audit sink still refuses a request that a policy denies, with the exception it always did, and writes nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task APolicyRefusal_WithNoAuditSink_IsStillTheSameRefusal()
	{
		// Arrange
		using ClientRig rig = new(policies: [DenyAll()]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal("The request was refused by the command policy (reason code: policy.denied). Nothing was sent to the device.", refusal.Message);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies the limit of the audit of a leased session: a refusal by a gate on a session that <c>OpenAsync</c> handed out is not audited, because the event of the opening was written when the lease was returned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGateRefusalOnALeasedSession_AfterTheOpen_IsNotAudited()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		CodedGate gate = new(static _ => "gate.readonly");
		using ClientRig rig = new(filters: [AuditOf(sink, time)], time: time, writeGate: gate);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("uname -r", null, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.Open, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
	}

	/// <summary>
	/// Verifies that the note of a refusal on the context keeps the first reason code, refuses a text that is not a reason code, and is empty for a call that was not refused.
	/// </summary>
	[Fact]
	public void TheDenialNote_KeepsTheFirstCode_AndRefusesFreeText()
	{
		// Arrange
		DeviceOperationContext context = new(DeviceOperationKind.SendCommand, "device.example.com", 22, "linux", "device.example.com:22");

		// Act
		Assert.Null(context.DenialReasonCode);
		context.NoteDenial("gate.first");
		context.NoteDenial("gate.second");

		// Assert
		Assert.Equal("gate.first", context.DenialReasonCode);
		_ = Assert.Throws<ArgumentException>(() => context.NoteDenial("Reload the router now"));
		_ = Assert.Throws<ArgumentNullException>(() => context.NoteDenial(null!));
	}

	/// <summary>
	/// Verifies that the reason code of an event is bounded by the grammar of reason codes: a code is accepted, nothing is accepted as no code, and free text is refused when it is set, with a message that does not repeat it.
	/// </summary>
	[Fact]
	public void TheReasonCode_OfAnEvent_IsBoundedByTheGrammar()
	{
		// Arrange
		AuditEvent denied = new() { Timestamp = default, Kind = DeviceOperationKind.SendCommand, Host = "h", Port = 22, DeviceType = "linux", Identity = "h:22", Outcome = AuditOutcome.Denied, Duration = TimeSpan.Zero, ReasonCode = "gate.readonly" };

		// Act
		AuditEvent cleared = denied with { ReasonCode = null };
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => denied with { ReasonCode = "reload 10.0.0.1 now" });

		// Assert
		Assert.Equal("gate.readonly", denied.ReasonCode);
		Assert.Null(cleared.ReasonCode);
		Assert.DoesNotContain("10.0.0.1", refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the filter writes nothing for a request that holds no refusal, and checks its argument: the path that the client uses for a refused request is not a way to write an arbitrary event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RecordDeniedAsync_WithNoRefusalOnTheContext_WritesNothing()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = AuditOf(sink, new ManualTimeProvider());
		DeviceOperationContext context = new(DeviceOperationKind.SendCommand, "device.example.com", 22, "linux", "device.example.com:22");

		// Act
		await filter.RecordDeniedAsync(context);

		// Assert
		Assert.Empty(sink.Events);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.RecordDeniedAsync(null!));
	}

	// A gate that denies the text it is told to, with the code it is given, and allows the rest; a decision function that throws makes the gate throw.
	private sealed class CodedGate(Func<string, string?> codeOf) : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			foreach (GatedWrite write in request.Writes)
			{
				if (codeOf(write.Text) is { } code)
				{
					return ValueTask.FromResult(CommandPolicyDecision.Deny(code));
				}
			}

			return ValueTask.FromResult(CommandPolicyDecision.Allow());
		}
	}

	private sealed class RefusingFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) =>
			throw new DeviceUnsupportedException("A filter of a plugin refused the operation.");
	}
}
