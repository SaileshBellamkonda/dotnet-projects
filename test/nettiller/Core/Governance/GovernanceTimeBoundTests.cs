// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the opt-in time bound on a call to a session write gate or to a connection guard (<see cref="NetTillerOptions.GovernanceCallTimeout"/>): off, a hung call waits for the cancellation of the caller as it always did; on, a call that has not
/// answered at the bound is refused, fails closed with one fixed reason code, is audited and logged, and the session, the slot of the operation and the lease are released; an answer just before the bound is honoured, and the cancellation of the
/// caller still wins.
/// </summary>
/// <remarks>
/// <para>
/// Every test runs on a <see cref="ManualTimeProvider"/>: the double of the gate or the guard hangs asynchronously (an unfinished task, never a blocked thread) and says when it was asked, which is after the timer of the bound exists, so a test advances
/// the clock at that moment and never sleeps. The only real time is the fail-safe of <see cref="Settled{T}"/>, which turns a call that regressed into one that holds into a failure instead of a hang.
/// </para>
/// <para>
/// The class is split: this file holds the options and the gates, <c>GovernanceTimeBoundTests.Guard.cs</c> the guards and the bound of the outcome that a guard is told.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GovernanceTimeBoundTests
{
	private const string TIMED_OUT = "governance.timeout";

	private static readonly NetTillerOptionsValidator _validator = new();

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(5);

	// The real-time fail-safe of a test that waits for a call that a regression could hold: the call fails the test at this bound instead of hanging it.
	private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(10);
	private static readonly string[] _lines = ["hostname lab1", "interface GigabitEthernet0/1", "description uplink"];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static void Bounded(NetTillerOptions options) => options.GovernanceCallTimeout = _bound;

	private static void BoundedAndPooled(NetTillerOptions options)
	{
		Bounded(options);
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(60);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
		options.MaxConcurrentSessionsPerDevice = 2;
		options.DeviceType = "cisco_ios";
	}

	private static Task<T> Settled<T>(Task<T> task) => task.WaitAsync(_failSafe, TimeProvider.System, Ct);

	private static Task Settled(Task task) => task.WaitAsync(_failSafe, TimeProvider.System, Ct);

	private static AuditOperationFilter AuditOf(RecordingAuditSink sink, ManualTimeProvider time) => new([sink], time, TimeSpan.FromSeconds(10));

	private static ScriptedDeviceTransport NewIos(ManualTimeProvider time)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		return device.Attach(time);
	}

	private static FileTransferRequest Upload() => new() { Direction = FileTransferDirection.Put, RemotePath = "/tmp/archive.bin", Content = Encoding.ASCII.GetBytes("archive bytes") };

	private static WriteGateRequest RequestOf(string text) => new() { Writes = [new GatedWrite { Kind = WriteKind.Command, Text = text }], DeviceType = "linux" };

	/// <summary>
	/// A gate that hangs: for the first questions it returns a task that does not end until the test answers it, says when it was asked, and keeps the token it was given; after that it allows every request.
	/// </summary>
	/// <param name="hangsOn">Which requests hang; every request when <see langword="null"/>.</param>
	/// <param name="hangs">How many questions hang before the gate answers at once.</param>
	private sealed class HangingGate(Func<WriteGateRequest, bool>? hangsOn = null, int hangs = 1) : ISessionWriteGate
	{
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<CommandPolicyDecision> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _hanging;

		/// <summary>Gets a task that ends when the first question that hangs has been asked.</summary>
		public Task Asked => _asked.Task;

		/// <summary>Gets the token the gate was given for the question that hangs.</summary>
		public CancellationToken Token { get; private set; }

		/// <summary>Answers the question that hangs, as a gate that is slow would.</summary>
		/// <param name="decision">The decision.</param>
		public void Answer(CommandPolicyDecision decision) => _ = _answer.TrySetResult(decision);

		/// <summary>Fails the question that hangs, as a gate that fails late would.</summary>
		/// <param name="failure">The failure.</param>
		public void Fail(Exception failure) => _ = _answer.TrySetException(failure);

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			if ((hangsOn is not null && !hangsOn(request)) || Interlocked.Increment(ref _hanging) > hangs)
			{
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			}

			Token = cancellationToken;
			_ = _asked.TrySetResult();
			return new ValueTask<CommandPolicyDecision>(_answer.Task);
		}
	}

	#region Options

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	/// <summary>
	/// Verifies that the time bound is off by default and that a value from one millisecond up to int.MaxValue milliseconds is accepted.
	/// </summary>
	[Fact]
	public void Validate_WithTheBoundOffOrPositive_Succeeds()
	{
		// Act and Assert
		Assert.Null(new NetTillerOptions().GovernanceCallTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromMilliseconds(1)).Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromSeconds(30)).Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, oversized or sub-millisecond bound is refused and named in the failure, with the credential domain in front of it for a keyed one. A bound under one millisecond is refused because the timer of a
	/// call truncates it to zero milliseconds, so that every call to an asynchronous gate or guard would expire at once.
	/// </summary>
	/// <param name="ticks">The invalid bound in ticks (a tick is a hundred nanoseconds).</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-TimeSpan.TicksPerMillisecond)]
	[InlineData(-5000 * TimeSpan.TicksPerMillisecond)]
	[InlineData(1)]
	[InlineData(TimeSpan.TicksPerMillisecond / 2)]
	[InlineData(TimeSpan.TicksPerMillisecond - 1)]
	[InlineData(((long)int.MaxValue + 1) * TimeSpan.TicksPerMillisecond)]
	public void Validate_WithAZeroNegativeSubMillisecondOrOversizedBound_Fails(long ticks)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(options => options.GovernanceCallTimeout = TimeSpan.FromTicks(ticks));
		ValidateOptionsResult keyed = Validate(options => options.GovernanceCallTimeout = TimeSpan.FromTicks(ticks), "lab");

		// Assert
		Assert.StartsWith("GovernanceCallTimeout must be at least one millisecond and at most int.MaxValue milliseconds", Assert.Single(unkeyed.Failures!), StringComparison.Ordinal);
		Assert.StartsWith("[lab] GovernanceCallTimeout must be at least one millisecond and at most int.MaxValue milliseconds", Assert.Single(keyed.Failures!), StringComparison.Ordinal);
	}

	#endregion

	#region A session write gate

	/// <summary>
	/// Verifies that with no bound a gate that never answers holds the call exactly as before: the clock can run for an hour and nothing ends, the token of the gate is not canceled, and only the cancellation of the caller ends the call, as a
	/// cancellation; the lease is released and the next call gets the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithNoBound_AGateThatNeverAnswers_HoldsTheCallUntilTheCallerCancels()
	{
		// Arrange
		HangingGate gate = new();
		using ClientRig rig = new(writeGate: gate);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: caller.Token);
		await Settled(gate.Asked);

		// Act
		rig.Time.Advance(TimeSpan.FromHours(1));
		bool endedByTime = call.IsCompleted || gate.Token.IsCancellationRequested;
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Settled(call));
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.False(endedByTime);
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		Assert.Equal(2, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that with a bound a gate that never answers is refused at the bound: the call fails with the fixed refusal and the reason code of the bound, no text of the command reaches the device, the token of the gate is canceled, the
	/// audit holds one event that is Denied with that code, the session is closed, the lease is released, and the next call gets the slot (the gate answers at once from then on).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGateThatNeverAnswers_IsRefusedAtTheBound_AndTheLeaseIsReleased()
	{
		// Arrange
		ManualTimeProvider time = new();
		HangingGate gate = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(Bounded, filters: [AuditOf(sink, time)], time: time, writeGate: gate);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(gate.Asked);

		// Act
		time.Advance(_bound);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {TIMED_OUT}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("uname", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, refusal.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.True(gate.Token.IsCancellationRequested);
		ScriptedDeviceTransport first = rig.Transports.Transports[0];
		Assert.DoesNotContain(first.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
		Assert.True(first.Disposed);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		AuditEvent auditEvent = sink.Events[0];
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(TIMED_OUT, auditEvent.ReasonCode);
		Assert.Equal(2, sink.Events.Count);
		Assert.Equal(AuditOutcome.Succeeded, sink.Events[1].Outcome);
	}

	/// <summary>
	/// Verifies that the slot of the operation is cleared on a session that a hung gate refused: a session that the caller keeps after the call has no operation any more, so a later call never sees the actor of this one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WithABound_AGateThatNeverAnswers_ClearsTheOperationOfTheSession()
	{
		// Arrange
		HangingGate gate = new();
		using ClientRig rig = new(Bounded, writeGate: gate);
		DeviceSession? seen = null;
		Task<CommandResult> call = rig.Client.ExecuteAsync(
			Target,
			(session, token) =>
			{
				seen = session;
				return session.SendCommandAsync("uname -r", null, token);
			},
			Ct);
		await Settled(gate.Asked);

		// Act
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));

		// Assert
		Assert.NotNull(seen);
		Assert.Null(seen.CurrentOperation);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a gate that answers just before the bound is honoured, whether it allows or denies: the call runs, or is refused with the code of the gate, and the bound that passes afterwards changes nothing and logs nothing.
	/// </summary>
	/// <param name="allows">Whether the slow gate allows the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WithABound_AGateThatAnswersJustBeforeTheBound_IsHonoured(bool allows)
	{
		// Arrange
		CapturingLogger logger = new();
		HangingGate gate = new();
		using ClientRig rig = new(Bounded, logger: logger, writeGate: gate);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(gate.Asked);

		// Act
		rig.Time.Advance(_bound - TimeSpan.FromTicks(1));
		gate.Answer(allows ? CommandPolicyDecision.Allow() : CommandPolicyDecision.Deny("slow.denied"));
		Exception? failure = null;
		CommandResult? result = null;
		try
		{
			result = await Settled(call);
		}
		catch (DeviceUnsupportedException ex)
		{
			failure = ex;
		}

		rig.Time.Advance(_bound);

		// Assert
		if (allows)
		{
			Assert.Null(failure);
			Assert.Contains("6.8.0-generic", result!.Output, StringComparison.Ordinal);
		}
		else
		{
			Assert.NotNull(failure);
			Assert.Contains("reason code: slow.denied", failure.Message, StringComparison.Ordinal);
		}

		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller before the bound stays a cancellation: it is not a refusal by the bound, it is not audited as a denial, nothing is logged for the bound, and the time that passes afterwards changes nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_TheCallerCancelingBeforeTheBound_StaysACancellation()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		HangingGate gate = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(Bounded, filters: [AuditOf(sink, time)], logger: logger, time: time, writeGate: gate);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: caller.Token);
		await Settled(gate.Asked);

		// Act
		await caller.CancelAsync();
		time.Advance(_bound);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Settled(call));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.NotEqual(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Null(auditEvent.ReasonCode);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that a gate that ends with a failure after the bound has refused the call changes nothing: the late failure is read and dropped, and the next call is not affected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AnAnswerOrAFailureAfterTheBound_IsIgnored()
	{
		// Arrange
		HangingGate gate = new();
		using ClientRig rig = new(Bounded, writeGate: gate);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(gate.Asked);
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));

		// Act
		gate.Fail(new InvalidOperationException("a late failure that quotes the command"));
		gate.Answer(CommandPolicyDecision.Allow());
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		ScriptedDeviceTransport first = rig.Transports.Transports[0];
		Assert.DoesNotContain(first.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the bound is logged once, at Warning, with the event id 11020 of the governance block, the component and the bound in milliseconds, and nothing of the call: neither the host nor the text of the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGateThatNeverAnswers_IsLoggedOnce_WithNothingOfTheCall()
	{
		// Arrange
		CapturingLogger logger = new();
		HangingGate gate = new();
		using ClientRig rig = new(Bounded, logger: logger, writeGate: gate);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(gate.Asked);

		// Act
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries, static log => log.EventId.Id == 11020);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Equal("GovernanceCallTimedOut", entry.EventId.Name);
		Assert.Contains("Component=gate", entry.Message, StringComparison.Ordinal);
		Assert.Contains("TimeoutMilliseconds=5000", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("uname", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an upload under a gate that never answers is refused at the bound before anything is opened: the fixed refusal with the reason code of the bound, no lease and no transport, and one Denied event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WithABound_AGateThatNeverAnswers_IsRefusedAtTheBound_BeforeAnythingIsOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		HangingGate gate = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(Bounded, filters: [AuditOf(sink, time)], time: time, writeGate: gate);
		Task<FileTransferResult> call = rig.Client.TransferFileAsync(Target, Upload(), Ct);
		await Settled(gate.Asked);

		// Act
		time.Advance(_bound);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));

		// Assert
		Assert.Contains($"reason code: {TIMED_OUT}", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Transports);
		Assert.Empty(rig.Leases.Requests);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(TIMED_OUT, auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that a pooled session is not given back in a half-written state: the gate hangs on a later line of a configuration send, the bound refuses the line after earlier lines were written, the refusal says that the device may be
	/// changed, and the session is closed, so that the next call logs in again on a new session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_OnAClientWithAPool_WhenTheGateHangsOnALaterLine_RefusesAtTheBound_AndClosesTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeDeviceSessionFactory sessions = new(_ => NewIos(time));
		HangingGate gate = new(static request => request.Writes.Count == 1 && request.Writes[0].Text == "interface GigabitEthernet0/1");
		using ClientRig rig = new(BoundedAndPooled, sessions: sessions, time: time, writeGate: gate);
		Task<ConfigResult> call = rig.Client.SendConfigAsync(Target, _lines, cancellationToken: Ct);
		await Settled(gate.Asked);

		// Act
		time.Advance(_bound);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Settled(call));
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "show clock", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {TIMED_OUT}", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Contains("12:00:00 UTC", next.Output, StringComparison.Ordinal);
		Assert.Equal(2, sessions.Transports.Count);
		Assert.True(sessions.Transports[0].Disposed);
	}

	/// <summary>
	/// Verifies that the bound is the time one gate has and not the time of all of them: two gates that each answer after most of the bound allow the request, although together they took more than the bound.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CompositeSessionWriteGate_WithABound_GivesEachGateTheWholeBound()
	{
		// Arrange
		ManualTimeProvider time = new();
		HangingGate first = new();
		HangingGate second = new();
		CompositeSessionWriteGate composite = new([first, second], new CallBound(_bound, time, logger: null));
		Task<CommandPolicyDecision> asking = composite.EvaluateAsync(RequestOf("show clock"), Ct).AsTask();

		// Act
		await Settled(first.Asked);
		time.Advance(_bound - TimeSpan.FromSeconds(1));
		first.Answer(CommandPolicyDecision.Allow());
		await Settled(second.Asked);
		time.Advance(_bound - TimeSpan.FromSeconds(1));
		second.Answer(CommandPolicyDecision.Allow());
		CommandPolicyDecision decision = await Settled(asking);

		// Assert
		Assert.True(decision.Allowed);
	}

	/// <summary>
	/// Verifies that a gate that hangs among several is the first denial: it is refused at the bound with the reason code of the bound, and the gates after it are not asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CompositeSessionWriteGate_WithABound_AGateThatHangs_IsTheFirstDenial_AndTheGatesAfterItAreNotAsked()
	{
		// Arrange
		ManualTimeProvider time = new();
		HangingGate hanging = new();
		HangingGate after = new();
		CompositeSessionWriteGate composite = new([hanging, after], new CallBound(_bound, time, logger: null));
		Task<CommandPolicyDecision> asking = composite.EvaluateAsync(RequestOf("show clock"), Ct).AsTask();
		await Settled(hanging.Asked);

		// Act
		time.Advance(_bound);
		CommandPolicyDecision decision = await Settled(asking);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(TIMED_OUT, decision.ReasonCode);
		Assert.False(after.Asked.IsCompleted);
	}

	/// <summary>
	/// Verifies that the bound is put on the gate that the container hands over, whatever its shape: a single gate is wrapped, a composition is rebuilt with the bound, no gate stays none, and no bound leaves the gate as it is.
	/// </summary>
	[Fact]
	public void Bound_OfAGate_WrapsAGateAndRebuildsAComposition_AndLeavesTheRestAsTheyAre()
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);
		HangingGate single = new();
		CompositeSessionWriteGate composite = new([new HangingGate(), new HangingGate()]);

		// Act and Assert
		Assert.Null(SessionWriteGates.Bound(null, bound));
		Assert.Same(single, SessionWriteGates.Bound(single, null));
		Assert.Same(composite, SessionWriteGates.Bound(composite, null));
		Assert.IsType<CompositeSessionWriteGate>(SessionWriteGates.Bound(single, bound));
		CompositeSessionWriteGate rebuilt = Assert.IsType<CompositeSessionWriteGate>(SessionWriteGates.Bound(composite, bound));
		Assert.NotSame(composite, rebuilt);
	}

	/// <summary>A gate whose answer is made by a function, so that a test shows how a gate that fails is judged under a bound.</summary>
	/// <param name="answer">Makes the answer.</param>
	private sealed class FuncGate(Func<ValueTask<CommandPolicyDecision>> answer) : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => answer();
	}

	/// <summary>
	/// Verifies that a gate that throws, faults or answers nothing is a failure of the gate under a bound as it is without one: it denies with the reason code of a failed gate, and nothing it threw is in the decision.
	/// </summary>
	/// <param name="how">How the gate fails: 0 throws before it returns a task, 1 returns a task that faults, 2 answers nothing, 3 cancels itself.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task AskAsync_WithABound_AGateThatFails_Denies_AsItDoesWithoutABound(int how)
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);
		TaskCompletionSource<CommandPolicyDecision> faulting = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FuncGate gate = new(() => how switch
		{
			0 => throw new InvalidOperationException("a failure that quotes the command"),
			1 => ValueTask.FromException<CommandPolicyDecision>(new InvalidOperationException("a failure that quotes the command")),
			2 => ValueTask.FromResult<CommandPolicyDecision>(null!),
			_ => new ValueTask<CommandPolicyDecision>(faulting.Task),
		});
		_ = faulting.TrySetCanceled(Ct);

		// Act
		CommandPolicyDecision decision = await SessionWriteGates.AskAsync(gate, RequestOf("show clock"), bound, Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(SessionWriteGates.FAILED_CODE, decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that a gate that is still running when it fails, before the bound, is a failure of the gate and not an expiry: it denies with the reason code of a failed gate, also when the failure is a <see cref="TimeoutException"/> of the
	/// gate itself, and nothing is logged for the bound.
	/// </summary>
	/// <param name="timeout">Whether the failure is a <see cref="TimeoutException"/> (otherwise an <see cref="InvalidOperationException"/>).</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AskAsync_WithABound_AGateThatIsStillRunningWhenItFails_Denies_AsAFailedGate_NotAsAnExpiry(bool timeout)
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		HangingGate gate = new();
		Task<CommandPolicyDecision> asking = SessionWriteGates.AskAsync(gate, RequestOf("show clock"), new CallBound(_bound, time, logger), Ct).AsTask();
		await Settled(gate.Asked);

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));
		gate.Fail(timeout ? new TimeoutException("a failure that quotes the command") : new InvalidOperationException("a failure that quotes the command"));
		CommandPolicyDecision decision = await Settled(asking);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(SessionWriteGates.FAILED_CODE, decision.ReasonCode);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that a question under a bound needs a gate and a request, and that the composition that carries a bound is made from a bound.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AskAsync_WithABound_RefusesMissingArguments()
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await SessionWriteGates.AskAsync(null!, RequestOf("show clock"), bound, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await SessionWriteGates.AskAsync(new HangingGate(), null!, bound, Ct));
		_ = Assert.Throws<ArgumentNullException>(() => new CompositeSessionWriteGate([new HangingGate()]).WithBound(null!));
	}

	/// <summary>
	/// Verifies that a bound is read from the options only when the option is set: no bound is none, and a bound carries the limit, the clock and the logger it was made with.
	/// </summary>
	[Fact]
	public void CallBound_Of_IsNoneForNoLimit_AndCarriesWhatItWasMadeWith()
	{
		// Arrange
		ManualTimeProvider time = new();

		// Act
		CallBound? none = CallBound.Of(limit: null, time, logger: null);
		CallBound? some = CallBound.Of(_bound, time, new CapturingLogger());

		// Assert
		Assert.Null(none);
		Assert.NotNull(some);
		Assert.Equal(_bound, some.Limit);
		Assert.Same(time, some.TimeProvider);
		Assert.IsType<CapturingLogger>(some.Logger);
		Assert.IsType<Microsoft.Extensions.Logging.Abstractions.NullLogger>(new CallBound(_bound, time, logger: null).Logger);
		Assert.Throws<ArgumentNullException>(() => new CallBound(_bound, null!, logger: null));
	}

	#endregion
}
