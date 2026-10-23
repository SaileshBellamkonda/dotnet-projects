// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// End-to-end tests of the approval hooks that <c>AddApprovalHook</c> adds: through the container and the real client over a scripted device. They prove that a hook is asked for every kind of
/// operation, that a denial opens no connection and takes no lease, that it is audited as a denied operation, that the approval filter runs before the operation filters and inside the audit and the telemetry filter, that hooks are
/// shared by every credential domain, and that the timeout is the one of the domain of the call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalHookEndToEndTests : IDisposable
{
	private const string HOST = "approval-device.example.test";

	private static readonly byte[] _payload = [1];

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly RecordingLeaseCoordinator _leases;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="ApprovalHookEndToEndTests"/> class.</summary>
	public ApprovalHookEndToEndTests()
	{
		_farm = new ScriptedDeviceFarm(_time)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
		_leases = new RecordingLeaseCoordinator(new InProcessDeviceLeaseCoordinator(_time));
	}

	/// <summary>Gets one row for each kind of operation.</summary>
	/// <value>The kinds.</value>
	public static TheoryData<DeviceOperationKind> Kinds => [.. Enum.GetValues<DeviceOperationKind>()];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => new(HOST);

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the test doubles.
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		services.AddSingleton<IDeviceLeaseCoordinator>(_leases);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Action<NetTillerOptions> Domain(TimeSpan? approvalTimeout = null) => options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "login-pass-47110815";
		options.Port = 22;
		options.SessionAcquireTimeout = TimeSpan.Zero;
		if (approvalTimeout is { } timeout)
		{
			options.ApprovalTimeout = timeout;
		}
	};

	private static Task CallAsync(IServiceProvider provider, DeviceOperationKind kind, string? key = null) => CallWithTokenAsync(provider, kind, key, Ct);

	private static Task CallWithTokenAsync(IServiceProvider provider, DeviceOperationKind kind, string? key, CancellationToken cancellationToken)
	{
		INetTillerClient client = key is null ? provider.GetRequiredService<INetTillerClient>() : provider.GetRequiredKeyedService<INetTillerClient>(key);
		return kind switch
		{
			DeviceOperationKind.SendCommand => client.SendCommandAsync(Target, "uname -r", cancellationToken: cancellationToken),
			DeviceOperationKind.SendCommands => client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: cancellationToken),
			DeviceOperationKind.SendConfig => client.SendConfigAsync(Target with { DeviceType = "cisco_ios" }, ["interface Loopback1"], cancellationToken: cancellationToken),
			DeviceOperationKind.GetConfig => client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "uname -r" }, cancellationToken),
			DeviceOperationKind.TransferFile => client.TransferFileAsync(Target, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/x", Content = _payload }, cancellationToken),
			DeviceOperationKind.TestConnection => client.TestConnectionAsync(Target, cancellationToken),
			DeviceOperationKind.Execute => client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), cancellationToken),
			DeviceOperationKind.DetectDeviceType => client.DetectDeviceTypeAsync(Target, cancellationToken: cancellationToken),
			DeviceOperationKind.Open => OpenAsync(provider, cancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};
	}

	private static async Task OpenAsync(IServiceProvider provider, CancellationToken cancellationToken)
	{
		await using DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(Target, cancellationToken: cancellationToken);
		Assert.NotNull(lease);
	}

	private static async Task<DeviceUnsupportedException> RefusedAsync(Task call) => await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call);

	private static string RefusalText(string code) => $"The operation was refused by the approval hook (reason code: {code}). Nothing was sent to the device.";

	/// <summary>
	/// Verifies, for every kind of operation of the client, that the real client asks the hook that was added exactly once, with the context of the call, and that an allowance lets the operation run.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task EveryKindOfOperation_AsksTheHookOnce_AndAnAllowanceLetsItRun(DeviceOperationKind kind)
	{
		// Arrange
		RecordingApprovalHook hook = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		ServiceProvider provider = Build(services);
		_farm.CiscoStartsPrivileged = true;

		// Act
		if (kind == DeviceOperationKind.TransferFile)
		{
			// The scripted device has no file channel, so the transfer fails after the approval; the failure is not the approval's.
			NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(provider, kind));
			Assert.DoesNotContain("approval", failure.Message, StringComparison.OrdinalIgnoreCase);
		}
		else
		{
			await CallAsync(provider, kind);
		}

		// Assert
		DeviceOperationContext context = Assert.Single(hook.Contexts);
		Assert.Equal(kind, context.Kind);
		Assert.Equal(HOST, context.Host);
		Assert.Equal(22, context.Port);
		Assert.Equal($"{HOST}:22", context.Identity);
		Assert.Null(context.CredentialDomain);
		Assert.NotEmpty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies, for every kind of operation of the client, that a denial reaches the caller as <see cref="DeviceUnsupportedException"/> with the fixed message, and that it leaves nothing behind: no connection was attempted, no
	/// lease was requested, so none is held.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task EveryKindOfOperation_WhenTheHookDenies_OpensNoConnectionAndTakesNoLease(DeviceOperationKind kind)
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await RefusedAsync(CallAsync(provider, kind));

		// Assert
		Assert.Equal(RefusalText("change-window.closed"), refusal.Message);
		Assert.Equal(kind, Assert.Single(hook.Contexts).Kind);
		Assert.Empty(_farm.Factory.Connections);
		Assert.Empty(_leases.Requests);
		Assert.Equal(0, _leases.Releases);
	}

	/// <summary>
	/// Verifies that a hook that does not answer in time fails closed through the real client too: the call is refused with the code <c>approval.timeout</c>, and no connection is opened and no lease taken.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDoesNotAnswer_RefusesAfterTheTimeout_AndOpensNothing()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook hook = new() { Handler = (_, _) => new ValueTask<ApprovalDecision>(pending.Task) };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain(TimeSpan.FromSeconds(8))).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		ServiceProvider provider = Build(services);
		Task call = CallAsync(provider, DeviceOperationKind.SendCommand);

		// Act
		_time.Advance(TimeSpan.FromSeconds(8));
		DeviceUnsupportedException refusal = await RefusedAsync(call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Empty(_farm.Factory.Connections);
		Assert.Empty(_leases.Requests);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller while the hook waits reaches the caller as a cancellation through the real client, not as a refusal, and opens nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerCancelsWhileTheHookWaits_ReachesTheCallerAsACancellation()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook hook = new() { Handler = (_, _) => new ValueTask<ApprovalDecision>(pending.Task) };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		ServiceProvider provider = Build(services);
		using CancellationTokenSource caller = new();
		Task call = CallWithTokenAsync(provider, DeviceOperationKind.SendCommand, key: null, caller.Token);

		// Act
		await caller.CancelAsync();
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(canceled);
		Assert.Empty(_farm.Factory.Connections);
		Assert.Empty(_leases.Requests);
	}

	/// <summary>
	/// Verifies that a denial is audited as a denied operation with the reason code of the hook, since the approval filter sits inside the audit filter, that the audit sink runs inside the span of the operation, and that a denial
	/// is a failed span of the telemetry filter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDenies_IsAuditedAsDenied_InsideTheSpan()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("ticket.missing") };
		using SpanCapture spans = SpanCapture.ForHost(HOST);
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddAuditSink(sink));
		ServiceProvider provider = Build(services);

		// Act
		_ = await RefusedAsync(CallAsync(provider, DeviceOperationKind.SendCommand));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommand, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("ticket.missing", auditEvent.ReasonCode);
		Assert.Null(auditEvent.FailureKind);
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, Assert.Single(sink.Activities));
		Activity span = Assert.Single(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_COMMAND);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.DoesNotContain("refused by the approval hook", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the position of the approval filter with an audit sink registered: the hook is asked first (before an operation filter that was registered before the hook), the operation filter runs only when the hook
	/// allowed, the audit event is written last, and the hook is asked while the span of the operation is current.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_RunsTheApprovalFilterFirstAmongTheOperationFilters_InsideAuditAndTelemetry()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		using SpanCapture spans = SpanCapture.ForHost(HOST);
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);

		// The operation filter is registered first, and the hook after it: the position of the approval filter does not follow the order of registration.
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<LoggingFilter>().AddAuditSink(sink).AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		await CallAsync(provider, DeviceOperationKind.SendCommand);

		// Assert
		Assert.Equal(["hook", "filter:before", "filter:after", "audit"], log.Events);
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, Assert.Single(hook.Activities));
		Assert.Contains(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_COMMAND);
	}

	/// <summary>
	/// Verifies that a denied operation never reaches an operation filter, and that it is still audited.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDenies_NeverReachesTheOperationFilters()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook", Decision = ApprovalDecision.Deny() };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<LoggingFilter>().AddAuditSink(sink).AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		_ = await RefusedAsync(CallAsync(provider, DeviceOperationKind.SendCommand));

		// Assert
		Assert.Equal(["hook", "audit"], log.Events);
	}

	/// <summary>
	/// Verifies the position of the approval filter with no audit sink: it is still first among the operation filters, and the operation filters keep their order behind it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutAnAuditSink_StillRunsTheApprovalFilterFirst()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<LoggingFilter>().AddOperationFilter<SecondLoggingFilter>().AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		await CallAsync(provider, DeviceOperationKind.SendCommand);

		// Assert
		Assert.Equal(["hook", "filter:before", "second:before", "second:after", "filter:after"], log.Events);
	}

	/// <summary>
	/// Verifies that the hooks are shared by every credential domain: a hook added through a keyed builder is asked for the calls of the default domain too, and learns which domain each call belongs to.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Hooks_AreSharedByEveryCredentialDomain()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		ServiceProvider provider = Build(services);

		// Act
		await CallAsync(provider, DeviceOperationKind.SendCommand);
		await CallAsync(provider, DeviceOperationKind.SendCommand, "lab");

		// Assert
		Assert.Equal([null, "lab"], hook.Contexts.Select(static context => context.CredentialDomain));
	}

	/// <summary>
	/// Verifies that a hook added from the builder of each credential domain, with a new hook object each time, is asked once for an operation and not once for each domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Hook_AddedFromEveryDomain_IsAskedOncePerOperation()
	{
		// Arrange
		List<RecordingApprovalHook> created = [];
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(New(created)));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(New(created)));
		ServiceProvider provider = Build(services);

		// Act
		await CallAsync(provider, DeviceOperationKind.SendCommand, "lab");

		// Assert
		Assert.Equal(1, created.Sum(static hook => hook.Contexts.Count));
	}

	/// <summary>
	/// Verifies that the hooks are asked in registration order, that the first denial stops the chain, and that the later hooks never see the operation, through the real client.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithSeveralHooks_AsksThemInOrder_AndTheFirstDenialStopsTheChain()
	{
		// Arrange
		EventLog log = new();

		// Hooks are kept once by type, so the three are of three types.
		RecordingApprovalHook first = new() { Log = log, Name = "first" };
		SecondHook second = new() { Log = log, Name = "second", Decision = ApprovalDecision.Deny("second.no") };
		ThirdHook third = new() { Log = log, Name = "third" };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(first).AddApprovalHook(second).AddApprovalHook(third));
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await RefusedAsync(CallAsync(provider, DeviceOperationKind.SendCommand));

		// Assert
		Assert.Equal(RefusalText("second.no"), refusal.Message);
		Assert.Equal(["first", "second"], log.Events);
		Assert.Empty(third.Contexts);
	}

	/// <summary>
	/// Verifies that the timeout is the one of the domain of the call: with a short timeout for the default domain and a long one for a keyed domain, the same hanging hook is given up on after the first and after the second.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ApprovalTimeout_IsTheOneOfTheDomainOfTheCall()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook hook = new() { Handler = (_, _) => new ValueTask<ApprovalDecision>(pending.Task) };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain(TimeSpan.FromSeconds(5))).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook));
		_ = services.AddNetTiller(Domain(TimeSpan.FromSeconds(60)), "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		Task shortCall = CallAsync(provider, DeviceOperationKind.SendCommand);
		Task longCall = CallAsync(provider, DeviceOperationKind.SendCommand, "lab");

		// Act
		_time.Advance(TimeSpan.FromSeconds(5));
		DeviceUnsupportedException early = await RefusedAsync(shortCall.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// The timeout of a hook is a timer of the fake clock, which cancels the token of the hook inside Advance: the token of the long call tells whether its time ran out.
		bool shortExpired = hook.Tokens[0].IsCancellationRequested;
		bool longExpired = hook.Tokens[1].IsCancellationRequested;
		bool longEnded = longCall.IsCompleted;
		_time.Advance(TimeSpan.FromSeconds(55));
		DeviceUnsupportedException late = await RefusedAsync(longCall.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("approval.timeout"), early.Message);
		Assert.True(shortExpired);
		Assert.False(longExpired);
		Assert.False(longEnded);
		Assert.Equal(RefusalText("approval.timeout"), late.Message);
	}

	/// <summary>
	/// Verifies the order of the two questions of an upload through the container: the session write gate is asked first and the approval hook second, each once, and the call then goes on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderAGateAndAnApprovalHook_AsksTheGateFirst_ThenTheHook()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Allow());
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);

		// Act
		// The scripted device has no file channel, so the transfer fails after both questions; the failure is neither the gate's nor the hook's.
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Equal(["gate", "hook"], log.Events);
		Assert.DoesNotContain("approval", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("session write gate", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(DeviceOperationKind.TransferFile, Assert.Single(hook.Contexts).Kind);
		Assert.Equal(DeviceOperationKind.TransferFile, Assert.Single(gate.Requests).Operation!.Kind);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies is refused with the fixed text of the gate through the container, that the hook is never asked, and that the refusal is audited as one denied operation with the reason code of the
	/// gate: nothing is opened and no lease is taken.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGate_NeverAsksTheHook_AndIsAuditedAsOneDeniedOperation()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		RecordingAuditSink sink = new() { Log = log, Name = "audit" };
		LoggingGate gate = new(log, CommandPolicyDecision.Deny("gate.readonly"));
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate).AddAuditSink(sink));
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException refusal = await RefusedAsync(CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Contains("refused by the session write gate (reason code: gate.readonly)", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(["gate", "audit"], log.Events);
		Assert.Empty(hook.Contexts);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.TransferFile, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("gate.readonly", auditEvent.ReasonCode);
		Assert.Empty(_farm.Factory.Connections);
		Assert.Empty(_leases.Requests);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies reaches neither the approval hook nor an operation filter that was registered before the hook: the gate refuses it first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGate_NeverReachesTheHookOrTheOperationFilters()
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Deny("gate.readonly"));
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddOperationFilter<LoggingFilter>().AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);

		// Act
		_ = await RefusedAsync(CallAsync(provider, DeviceOperationKind.TransferFile));

		// Assert
		Assert.Equal(["gate"], log.Events);
	}

	/// <summary>
	/// Verifies that the order of the hook and the gate is unchanged for the operations whose writes a session asks the gate about: the approval hook is asked first, as the first of the filters, and the gate second, when the session
	/// writes.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceOperationKind.SendCommand)]
	[InlineData(DeviceOperationKind.SendConfig)]
	public async Task GatedOperations_UnderAGateAndAnApprovalHook_AskTheHookFirst_ThenTheGate(DeviceOperationKind kind)
	{
		// Arrange
		EventLog log = new();
		RecordingApprovalHook hook = new() { Log = log, Name = "hook" };
		LoggingGate gate = new(log, CommandPolicyDecision.Allow());
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddApprovalHook(hook).AddSessionWriteGate(gate));
		ServiceProvider provider = Build(services);
		_farm.CiscoStartsPrivileged = true;

		// Act
		await CallAsync(provider, kind);

		// Assert
		Assert.Equal(["hook", "gate"], log.Events.Take(2));
		_ = Assert.Single(hook.Contexts);
		Assert.NotEmpty(gate.Requests);
	}

	/// <summary>A session write gate that records the requests it is asked about and the moment it is asked, and answers with the decision it was given.</summary>
	/// <param name="log">The log that receives <c>gate</c> each time the gate is asked.</param>
	/// <param name="decision">The answer.</param>
	private sealed class LoggingGate(EventLog log, CommandPolicyDecision decision) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate was asked about, in order.</summary>
		public IReadOnlyList<WriteGateRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			log.Add("gate");
			_requests.Add(request);
			return ValueTask.FromResult(decision);
		}
	}

	private sealed class SecondHook : RecordingApprovalHook;

	private sealed class ThirdHook : RecordingApprovalHook;

	private static RecordingApprovalHook New(List<RecordingApprovalHook> created)
	{
		RecordingApprovalHook hook = new();
		created.Add(hook);
		return hook;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LoggingFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("filter:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("filter:after");
			}
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondLoggingFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("second:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("second:after");
			}
		}
	}
}
