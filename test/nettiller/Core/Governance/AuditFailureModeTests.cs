// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="AuditFailureMode"/> in the audit filter and in the client: the default fails open and is unchanged (one event, a failing sink is logged and the operation goes on), and a domain that fails closed
/// writes the intent event first and refuses the operation, with fixed text and before anything is opened, when a sink cannot record it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditFailureModeTests : IDisposable
{
	private const string HOST = "audit-device.example.test";

	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));

	private readonly EventLogger _logger = new();

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceOperationContext ContextOf() => new(DeviceOperationKind.SendCommand, "device.example.com", 22, "linux", "device.example.com:22", actor: new OperationActor("alice"));

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private AuditOperationFilter Filter(AuditFailureMode mode, params IReadOnlyList<IAuditSink> sinks) => new(sinks, _time, _limit, _logger, failureMode: mode, sequence: new AuditSequence());

	private static ValueTask<string> InvokeAsync(AuditOperationFilter filter, Func<ValueTask<string>>? operation = null) =>
		filter.InvokeAsync(ContextOf(), _ => operation is null ? ValueTask.FromResult("result") : operation(), Ct);

	private async Task WaitForTimersAsync(int count)
	{
		for (int i = 0; i < 2000 && _time.LiveTimerCount < count; i++)
		{
			await Task.Delay(1, Ct);
		}

		Assert.True(_time.LiveTimerCount >= count, $"only {_time.LiveTimerCount} timers were created.");
	}

	private static Action<NetTillerOptions> Domain(AuditFailureMode mode = AuditFailureMode.FailOpen) => options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "login-pass-47110815";
		options.Port = 22;
		options.AuditFailureMode = mode;
	};

	#region The default: fail open

	/// <summary>
	/// Verifies that a filter that fails open is unchanged: one event for an operation, no intent event, and the actor of the call on the event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailOpen_WritesOneEvent_AndNoIntentEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();

		// Act
		string result = await InvokeAsync(Filter(AuditFailureMode.FailOpen, sink));

		// Assert
		Assert.Equal("result", result);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal("alice", auditEvent.Actor);
	}

	/// <summary>
	/// Verifies that a sink that fails does not stop an operation that fails open: the result reaches the caller, the failure is logged once with the type of the exception (event 11000), and the operation ran.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailOpen_WhenTheSinkThrows_TheOperationGoesOn_AndTheFailureIsLogged()
	{
		// Arrange
		RecordingAuditSink sink = new() { ThrowsSynchronously = new IOException("disk /secret/path is full") };
		int ran = 0;

		// Act
		string result = await InvokeAsync(Filter(AuditFailureMode.FailOpen, sink), () =>
		{
			ran++;
			return ValueTask.FromResult("result");
		});

		// Assert
		Assert.Equal("result", result);
		Assert.Equal(1, ran);
		Assert.Single(sink.Events);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal(NetTillerLogEvents.Governance.AUDIT_SINK_FAILED, logged.EventId);
		Assert.Equal("IOException", logged.State["ExceptionType"]);
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
	}

	#endregion

	#region Fail closed

	/// <summary>
	/// Verifies that a domain that fails closed writes the intent event before the operation runs and the event that records its end after it, in that order, with the numbers increasing, and that the intent event has a duration of
	/// zero, no classification, no reason, and the fields of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WritesTheIntentEventFirst_ThenTheEndEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = Filter(AuditFailureMode.FailClosed, sink);
		IReadOnlyList<AuditEvent>? beforeTheOperation = null;

		// Act
		string result = await InvokeAsync(filter, () =>
		{
			beforeTheOperation = sink.Events;
			_time.Advance(TimeSpan.FromMilliseconds(250));
			return ValueTask.FromResult("result");
		});

		// Assert
		Assert.Equal("result", result);
		AuditEvent intent = Assert.Single(beforeTheOperation!);
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal(AuditOutcome.Started, intent.Outcome);
		Assert.Equal(TimeSpan.Zero, intent.Duration);
		Assert.Null(intent.FailureKind);
		Assert.Null(intent.ReasonCode);
		Assert.Equal("alice", intent.Actor);
		Assert.Equal("device.example.com", intent.Host);
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.Equal(sink.Events[0].Timestamp, sink.Events[1].Timestamp);
		Assert.Equal(TimeSpan.FromMilliseconds(250), sink.Events[1].Duration);
	}

	/// <summary>
	/// Verifies that a failure to record the intent refuses the operation: the operation does not run, the caller gets a <see cref="NetTillerException"/> whose message is fixed text that names neither the sink nor what it threw,
	/// nothing was done to the device (impact none), the refusal is not retriable, and the failure of the sink is logged.
	/// </summary>
	/// <param name="mode">How the sink fails: <c>sync</c>, <c>async</c> or <c>cancelled</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("sync")]
	[InlineData("async")]
	[InlineData("cancelled")]
	public async Task FailClosed_WhenTheSinkCannotRecordTheIntent_RefusesTheOperation(string mode)
	{
		// Arrange
		RecordingAuditSink sink = new();
		switch (mode)
		{
			case "sync":
				sink.ThrowsSynchronously = new IOException("disk /secret/path is full");
				break;
			case "async":
				sink.Faults = new IOException("disk /secret/path is full");
				break;
			default:
				sink.Faults = new OperationCanceledException("the store gave up");
				break;
		}

		int ran = 0;

		// Act
		NetTillerException refusal = await Assert.ThrowsAsync<NetTillerException>(async () => await InvokeAsync(Filter(AuditFailureMode.FailClosed, sink), () =>
		{
			ran++;
			return ValueTask.FromResult("result");
		}));

		// Assert
		Assert.Equal(0, ran);
		Assert.Equal(AuditOutcome.Started, Assert.Single(sink.Events).Outcome);
		Assert.Equal(NetTillerFailureKind.Unknown, refusal.FailureKind);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.False(refusal.IsRetriable);
		Assert.Equal("The operation was refused because its start could not be recorded in the audit trail (the audit fails closed). Nothing was sent to the device.", refusal.Message);
		Assert.DoesNotContain("secret", refusal + _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("gave up", refusal + _logger.AllText, StringComparison.Ordinal);
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal(NetTillerLogEvents.Governance.AUDIT_SINK_FAILED, logged.EventId);
	}

	/// <summary>
	/// Verifies that a sink that does not answer within the bound has failed to record the intent: the operation is refused at the bound, not held for as long as the sink hangs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenTheSinkNeverAnswers_RefusesTheOperationAtTheBound()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingAuditSink sink = new() { Gate = gate.Task };
		int ran = 0;
		Task<string> call = InvokeAsync(Filter(AuditFailureMode.FailClosed, sink), () =>
		{
			ran++;
			return ValueTask.FromResult("result");
		}).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_limit);
		_ = await Assert.ThrowsAsync<NetTillerException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		gate.SetResult();

		// Assert
		Assert.Equal(0, ran);
		Assert.Equal("TimeoutException", Assert.Single(_logger.Events).State["ExceptionType"]);
	}

	/// <summary>
	/// Verifies that every sink must record the intent: when one of two sinks fails the operation is refused, and the sink that worked holds the intent event and no event after it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenOneOfTwoSinksFails_RefusesTheOperation()
	{
		// Arrange
		RecordingAuditSink working = new();
		RecordingAuditSink failing = new() { ThrowsSynchronously = new IOException("down") };

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await InvokeAsync(Filter(AuditFailureMode.FailClosed, working, failing)));

		// Assert
		Assert.Equal(AuditOutcome.Started, Assert.Single(working.Events).Outcome);
	}

	/// <summary>
	/// Verifies that the event that records the end of an operation is best effort in a domain that fails closed: when the sink took the intent and then fails, the result of the operation reaches the caller and the failure is logged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenTheSinkFailsAfterTheIntent_TheResultIsNotChanged()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = Filter(AuditFailureMode.FailClosed, sink);

		// Act
		string result = await InvokeAsync(filter, () =>
		{
			sink.ThrowsSynchronously = new IOException("down");
			return ValueTask.FromResult("result");
		});

		// Assert
		Assert.Equal("result", result);
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Single(_logger.Events);
	}

	/// <summary>
	/// Verifies that a failed operation in a domain that fails closed is recorded with an intent event and an event of the failure, and that the exception reaches the caller unchanged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenTheOperationFails_WritesTheIntentAndTheFailure()
	{
		// Arrange
		RecordingAuditSink sink = new();
		DeviceBusyException failure = new("busy");

		// Act
		DeviceBusyException thrown = await Assert.ThrowsAsync<DeviceBusyException>(async () => await InvokeAsync(Filter(AuditFailureMode.FailClosed, sink), () => throw failure));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Failed], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal(NetTillerFailureKind.DeviceBusy, sink.Events[1].FailureKind);
	}

	/// <summary>
	/// Verifies that the intent event comes first even for an operation that governance then refuses: an approval hook that denies leaves the intent event and then one Denied event, so the trail shows the attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenAnApprovalHookDenies_WritesTheIntentThenOneDeniedEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		using ClientRig rig = new(
			filters: [Filter(AuditFailureMode.FailClosed, sink), new ApprovalOperationFilter([hook], _time, _limit)],
			time: _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Denied], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([null, "change-window.closed"], sink.Events.Select(static auditEvent => auditEvent.ReasonCode));
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the client refuses an operation before it opens anything when the intent cannot be recorded: no lease was requested, no transport was created, and no filter behind the audit filter saw the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_InTheClient_WhenTheSinkFails_OpensNothing()
	{
		// Arrange
		RecordingAuditSink sink = new() { Faults = new IOException("down") };
		EventLog events = new();
		RecordingOperationFilter behind = new("behind", events);
		using ClientRig rig = new(filters: [Filter(AuditFailureMode.FailClosed, sink), behind], eventLog: events, time: _time);

		// Act
		NetTillerException refusal = await Assert.ThrowsAsync<NetTillerException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Empty(behind.Contexts);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	#endregion

	#region A refusal before the pipeline

	/// <summary>
	/// Verifies that a request a command policy refuses is not an operation of the pipeline, so a domain that fails closed writes only its Denied event for it: no intent event.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task FailClosed_WhenAPolicyDenies_WritesOnlyTheDeniedEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		CommandPolicyOptions policyOptions = new();
		policyOptions.DenyPatterns.Add("^reload");
		using ClientRig rig = new(filters: [Filter(AuditFailureMode.FailClosed, sink)], time: _time, policies: [CommandPolicy.Create(policyOptions, "configure")]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "reload", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
	}

	/// <summary>
	/// Verifies that a sink that cannot record the Denied event of a policy refusal does not change the refusal: the caller gets the refusal of the policy, with its fixed text, and the failure of the sink is logged.
	/// </summary>
	/// <param name="mode">The mode of the audit.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(AuditFailureMode.FailOpen)]
	[InlineData(AuditFailureMode.FailClosed)]
	public async Task APolicyRefusal_WhenTheSinkFails_StaysTheRefusalOfThePolicy(AuditFailureMode mode)
	{
		// Arrange
		RecordingAuditSink sink = new() { ThrowsSynchronously = new IOException("down") };
		CommandPolicyOptions policyOptions = new();
		policyOptions.DenyPatterns.Add("^reload");
		using ClientRig rig = new(filters: [Filter(mode, sink)], time: _time, logger: _logger, policies: [CommandPolicy.Create(policyOptions, "configure")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "reload", cancellationToken: Ct));

		// Assert
		Assert.Equal("The request was refused by the command policy (reason code: policy.denied). Nothing was sent to the device.", refusal.Message);
		Assert.Equal(AuditOutcome.Denied, Assert.Single(sink.Events).Outcome);
		Assert.Contains(_logger.Events, static logged => logged.EventId == NetTillerLogEvents.Governance.AUDIT_SINK_FAILED);
	}

	#endregion

	#region The container: the mode belongs to the credential domain

	/// <summary>
	/// Verifies that the mode is the option of the credential domain and the sinks are shared: through the container, the domain that fails closed writes an intent event for each call and the default domain does not, to one sink.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheMode_IsTheOptionOfTheCredentialDomain()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ScriptedDeviceFarm farm = new(_time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(farm.Factory);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		_ = services.AddNetTiller(Domain(AuditFailureMode.FailClosed), "strict").UseSshLikeProtocol();
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		DeviceTarget target = new(HOST);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("strict").SendCommandAsync(target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal([(null, AuditOutcome.Succeeded), ("strict", AuditOutcome.Started), ("strict", AuditOutcome.Succeeded)], sink.Events.Select(static auditEvent => (auditEvent.CredentialDomain, auditEvent.Outcome)));
		Assert.Equal([1L, 2L, 3L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
	}

	#endregion
}
