// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the actor as the client carries it, over the client rig: it is resolved once at the entry of each member (the target, then the ambient scope, then the provider), before the credentials are looked up and before the
/// policy, and it travels on the context that the policy, the filters and the session see; the session shows each operation its own actor, whether the session is pooled or held open by a caller, and none when no operation is running.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationActorClientTests
{
	private static OperationActor Alice { get; } = new("alice", ["operator"]);

	private static OperationActor Bob { get; } = new("bob", ["auditor"]);

	private static OperationActor Service { get; } = new("worker-service");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static DeviceTarget As(OperationActor actor) => Target with { Actor = actor };

	private static void Pooled(NetTillerOptions options)
	{
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
		options.MaxConcurrentSessionsPerDevice = 2;
	}

	#region The actor travels with the operation

	/// <summary>
	/// Verifies that the actor of the target reaches the command policy and the operation filters of a command: the policy gets it on its context, the filter on the operation context, and both are the same actor.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAnActorOnTheTarget_GivesItToThePolicyAndTheFilters()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy policy = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, policies: [policy]);

		// Act
		_ = await rig.Client.SendCommandAsync(As(Alice), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(Alice, Assert.Single(policy.Contexts).Actor);
		Assert.Same(Alice, Assert.Single(filter.Contexts).Actor);
	}

	/// <summary>
	/// Verifies that the actor reaches the policy at each of the four members that ask it: a batch, a configuration send, and a configuration read with a command of the caller as well as a single command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EveryMemberThatAsksThePolicy_GivesItTheActor()
	{
		// Arrange
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(policies: [policy]);
		DeviceTarget cisco = As(Alice) with { DeviceType = "cisco_ios" };
		rig.Transports.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["show cfg"] = ["hostname r1"];
		};

		// Act
		_ = await rig.Client.SendCommandAsync(As(Alice), "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandsAsync(As(Alice), ["uname -r", "uname -r"], cancellationToken: Ct);
		_ = await rig.Client.GetConfigAsync(As(Alice), ConfigSource.Running, new ConfigRetrievalOptions { Command = "show cfg" }, Ct);
		policy.Decision = CommandPolicyDecision.Deny("stop.here");
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(cisco, ["hostname r1"], cancellationToken: Ct));

		// Assert
		Assert.Equal([DeviceOperationKind.SendCommand, DeviceOperationKind.SendCommands, DeviceOperationKind.GetConfig, DeviceOperationKind.SendConfig], policy.Contexts.Select(static context => context.Kind));
		Assert.All(policy.Contexts, static context => Assert.Same(Alice, context.Actor));
	}

	/// <summary>
	/// Verifies that the actor reaches the filters of the members that do not ask the policy: a caller-defined operation, a probe and an open session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteTestConnectionAndOpen_GiveTheActorToTheFilters()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);

		// Act
		_ = await rig.Client.ExecuteAsync(As(Alice), static (_, _) => Task.FromResult(1), Ct);
		_ = await rig.Client.TestConnectionAsync(As(Alice), Ct);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(As(Alice), cancellationToken: Ct);

		// Assert
		Assert.Equal([DeviceOperationKind.Execute, DeviceOperationKind.TestConnection, DeviceOperationKind.Open], filter.Contexts.Select(static context => context.Kind));
		Assert.All(filter.Contexts, static context => Assert.Same(Alice, context.Actor));
	}

	/// <summary>
	/// Verifies that the detection of a device type keeps the actor of the target, although the client detects over a copy of the target.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DetectDeviceTypeAsync_KeepsTheActorOfTheTarget()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);

		// Act
		try
		{
			_ = await rig.Client.DetectDeviceTypeAsync(As(Alice), cancellationToken: Ct);
		}
		catch (NetTillerException)
		{
			// Whether the scripted device is recognised is not what the test is about: the filter saw the operation either way.
		}

		// Assert
		DeviceOperationContext context = Assert.Single(filter.Contexts);
		Assert.Equal(DeviceOperationKind.DetectDeviceType, context.Kind);
		Assert.Same(Alice, context.Actor);
	}

	/// <summary>
	/// Verifies that a call with no actor anywhere has none on any context, and runs as it always did.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithNoActorAnywhere_HasNoActor_AndRunsAsItAlwaysDid()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy policy = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, policies: [policy]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Null(Assert.Single(policy.Contexts).Actor);
		Assert.Null(Assert.Single(filter.Contexts).Actor);
	}

	#endregion

	#region Where the actor comes from

	/// <summary>
	/// Verifies that the actor of the target wins over the ambient scope and the provider, that the ambient scope wins over the provider, and that the provider serves a call that has neither; the provider is asked only for the last.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Actor_ComesFromTheTarget_ThenTheAmbientScope_ThenTheProvider()
	{
		// Arrange
		FixedProvider provider = new(Service);
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, actors: provider);

		// Act
		using (ActorScope.Begin(Bob))
		{
			_ = await rig.Client.SendCommandAsync(As(Alice), "uname -r", cancellationToken: Ct);
			_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		}

		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(["alice", "bob", "worker-service"], filter.Contexts.Select(static context => context.Actor?.Id));
		Assert.Equal(1, provider.Calls);
	}

	/// <summary>
	/// Verifies that the provider is asked once for each call, although the policy, the filters and the session all use the actor, and that a provider that answers nothing leaves the call anonymous.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Provider_IsAskedOncePerCall_AndNullMeansAnonymous()
	{
		// Arrange
		FixedProvider provider = new(null);
		EventLog events = new();
		RecordingCommandPolicy policy = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, policies: [policy], actors: provider);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(2, provider.Calls);
		Assert.All(policy.Contexts, static context => Assert.Null(context.Actor));
		Assert.All(filter.Contexts, static context => Assert.Null(context.Actor));
	}

	/// <summary>
	/// Verifies that an ambient scope names the actor of every call made inside it and of none after it, and that two flows with different scopes do not see each other's actor.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AmbientScope_NamesTheActorOfTheCallsInsideIt_ForEachFlowSeparately()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, configure: static options => options.MaxConcurrentSessionsPerDevice = 4);

		async Task CallAsync(OperationActor actor)
		{
			using (ActorScope.Begin(actor))
			{
				await Task.Yield();
				_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
			}
		}

		// Act
		await Task.WhenAll(CallAsync(Alice), CallAsync(Bob));
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(3, filter.Contexts.Count);
		Assert.Equal(["alice", "bob"], filter.Contexts.Take(2).Select(static context => context.Actor?.Id).Order(StringComparer.Ordinal));
		Assert.Null(filter.Contexts[2].Actor);
	}

	/// <summary>
	/// Verifies that a call inside an ambient scope which the command policy refuses, and one that is cancelled, leave the scope in force until its owner ends it, and that the scope ends with its block whichever way the
	/// block is left. The ambient actor is read inside the asynchronous block, because a value set in an asynchronous method is never seen by its caller whether or not the scope was disposed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AmbientScope_AfterACallThatIsRefusedOrCancelled_StillEndsWithItsBlock()
	{
		// Arrange
		RecordingCommandPolicy denying = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig refusing = new(policies: [denying]);
		using ClientRig cancelling = new();
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		await source.CancelAsync();
		OperationActor? afterRefusal = null;
		OperationActor? afterRefusedBlock = Alice;
		OperationActor? afterCancellation = null;
		OperationActor? afterCancelledBlock = Bob;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () =>
		{
			try
			{
				using (ActorScope.Begin(Alice))
				{
					try
					{
						_ = await refusing.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
					}
					finally
					{
						afterRefusal = ActorScope.Current;
					}
				}
			}
			finally
			{
				afterRefusedBlock = ActorScope.Current;
			}
		});
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			try
			{
				using (ActorScope.Begin(Bob))
				{
					try
					{
						_ = await cancelling.Client.SendCommandAsync(Target, "uname -r", cancellationToken: source.Token);
					}
					finally
					{
						afterCancellation = ActorScope.Current;
					}
				}
			}
			finally
			{
				afterCancelledBlock = ActorScope.Current;
			}
		});

		// Assert
		Assert.Same(Alice, Assert.Single(denying.Contexts).Actor);
		Assert.Same(Alice, afterRefusal);
		Assert.Null(afterRefusedBlock);
		Assert.Same(Bob, afterCancellation);
		Assert.Null(afterCancelledBlock);
	}

	/// <summary>
	/// Verifies that a provider which throws refuses the call before anything is done for it: the credentials are not looked up, no filter sees the operation, no lease is requested and no transport is created; the refusal is
	/// <see cref="DeviceUnsupportedException"/> with fixed text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Provider_WhenItThrows_RefusesTheCall_BeforeAnythingIsOpened()
	{
		// Arrange
		EventLog events = new();
		RecordingCredentialProvider credentials = new(null);
		RecordingOperationFilter filter = new("filter", events);
		RecordingCommandPolicy policy = new();
		using ClientRig rig = new(filters: [filter], credentials: credentials, eventLog: events, policies: [policy], actors: new FixedProvider(null) { Throws = new InvalidOperationException("lookup of alice failed") });

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TestConnectionAsync(Target, Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.OpenAsync(Target, cancellationToken: Ct));

		// Assert
		Assert.Contains("actor.failed", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("alice", refusal.ToString(), StringComparison.Ordinal);
		Assert.Empty(credentials.Requests);
		Assert.Empty(filter.Contexts);
		Assert.Empty(policy.Evaluations);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a request which the preflight refuses as malformed never asks the provider, so that a provider that would throw cannot hide the error of the request.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAMalformedCommand_IsRefusedBeforeTheProviderIsAsked()
	{
		// Arrange
		FixedProvider provider = new(Alice);
		using ClientRig rig = new(actors: provider);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendCommandAsync(Target, "uname -r\nreload", cancellationToken: Ct));

		// Assert
		Assert.Equal(0, provider.Calls);
	}

	#endregion

	#region The slot of the session

	/// <summary>
	/// Verifies that the session of a caller-defined operation shows the context of the operation while it runs, with its kind and its actor, and none after the operation ended.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Execute_ShowsTheSessionTheOperationWhileItRuns_AndClearsItAfterwards()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);
		DeviceSession? held = null;
		DeviceOperationContext? during = null;

		// Act
		_ = await rig.Client.ExecuteAsync(As(Alice), (session, _) =>
		{
			held = session;
			during = session.CurrentOperation;
			return Task.FromResult(1);
		}, Ct);

		// Assert
		Assert.NotNull(held);
		Assert.NotNull(during);
		Assert.Same(Assert.Single(filter.Contexts), during);
		Assert.Same(Alice, during.Actor);
		Assert.Equal(DeviceOperationKind.Execute, during.Kind);
		Assert.Null(held.CurrentOperation);
	}

	/// <summary>
	/// Verifies that the slot is cleared when the operation throws, and when it is cancelled, so that no failure leaves an actor behind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Execute_ClearsTheSlot_WhenTheOperationThrowsOrIsCancelled()
	{
		// Arrange
		using ClientRig rig = new();
		DeviceSession? failed = null;
		DeviceSession? cancelled = null;
		DeviceOperationContext? failedDuring = null;
		DeviceOperationContext? cancelledDuring = null;
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.ExecuteAsync<int>(As(Alice), (session, _) =>
		{
			failed = session;
			failedDuring = session.CurrentOperation;
			throw new InvalidOperationException("the operation failed");
		}, Ct));
		Task<int> pending = rig.Client.ExecuteAsync(As(Bob), async (session, token) =>
		{
			cancelled = session;
			cancelledDuring = session.CurrentOperation;
			await source.CancelAsync();
			token.ThrowIfCancellationRequested();
			return 1;
		}, source.Token);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);

		// Assert
		Assert.NotNull(failed);
		Assert.NotNull(cancelled);
		Assert.Same(Alice, failedDuring?.Actor);
		Assert.Same(Bob, cancelledDuring?.Actor);
		Assert.Null(failed.CurrentOperation);
		Assert.Null(cancelled.CurrentOperation);
	}

	/// <summary>
	/// Verifies that a pooled session which two operations with different actors use one after the other shows each operation its own actor to the policy, the filters and the session itself (the context in force at each write), and
	/// none between them: the actor never enters the pool key and is never stale. A write the engine makes outside an operation, such as the check of a session that is taken from the pool, sees no operation at all.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task PooledSession_UsedByTwoOperationsWithDifferentActors_ShowsEachItsOwnActor()
	{
		// Arrange
		ManualTimeProvider time = new();
		EventLog events = new();
		ScriptedTransportFactory scripted = new(TestProtocols.SSH, time, events) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		List<string?> writers = [];
		SessionRecorder? recorder = null;
		recorder = new SessionRecorder(new DeviceSessionFactory([new ProbingTransportFactory(scripted, () => writers.Add(recorder?.Latest?.CurrentOperation?.Actor?.Id ?? "none"))]));
		RecordingCommandPolicy policy = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(configure: Pooled, filters: [filter], eventLog: events, time: time, sessions: recorder, policies: [policy]);

		// Act
		_ = await rig.Client.SendCommandAsync(As(Alice), "uname -r", cancellationToken: Ct);
		int writesAfterFirst = writers.Count;
		DeviceSession pooled = Assert.Single(recorder.Sessions);
		DeviceOperationContext? betweenCalls = pooled.CurrentOperation;
		_ = await rig.Client.SendCommandAsync(As(Bob), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(recorder.Sessions);
		Assert.Null(betweenCalls);
		Assert.Null(pooled.CurrentOperation);
		Assert.Equal(["alice", "bob"], policy.Contexts.Select(static context => context.Actor?.Id));
		Assert.Equal(["alice", "bob"], filter.Contexts.Select(static context => context.Actor?.Id));
		Assert.Contains("alice", writers.Take(writesAfterFirst));
		Assert.DoesNotContain("bob", writers.Take(writesAfterFirst));
		Assert.Contains("bob", writers.Skip(writesAfterFirst));
		Assert.DoesNotContain("alice", writers.Skip(writesAfterFirst));
	}

	/// <summary>
	/// Verifies that a session which a caller holds open keeps the context of its opening, with the actor of the opener, whatever happens around it: another call with another actor and a scope that begins later do not change it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenLease_KeepsTheActorCapturedAtOpen()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		using ClientRig rig = new(filters: [filter], eventLog: events, configure: static options => options.MaxConcurrentSessionsPerDevice = 3);

		// Act
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(As(Alice), cancellationToken: Ct);
		DeviceOperationContext? atOpen = lease.Session.CurrentOperation;
		_ = await rig.Client.ExecuteAsync(As(Bob), static (_, _) => Task.FromResult(1), Ct);
		using (ActorScope.Begin(Service))
		{
			_ = await lease.Session.SendCommandAsync("uname -r", cancellationToken: Ct);
		}

		// Assert
		Assert.NotNull(atOpen);
		Assert.Same(Alice, atOpen.Actor);
		Assert.Equal(DeviceOperationKind.Open, atOpen.Kind);
		Assert.Same(Alice, lease.Session.CurrentOperation?.Actor);
		Assert.Same(filter.Contexts[0], atOpen);
	}

	/// <summary>
	/// Verifies that an open session with no actor anywhere shows a context without one, so a later gate sees an anonymous operation and not a missing one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenLease_WithNoActor_ShowsAnAnonymousOperation()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Assert
		DeviceOperationContext context = Assert.IsType<DeviceOperationContext>(lease.Session.CurrentOperation);
		Assert.Null(context.Actor);
		Assert.Equal(DeviceOperationKind.Open, context.Kind);
	}

	#endregion

	private sealed class FixedProvider(OperationActor? actor) : IActorProvider
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public Exception? Throws { get; init; }

		public OperationActor? GetActor()
		{
			_ = Interlocked.Increment(ref _calls);
			return Throws is { } thrown ? throw thrown : actor;
		}
	}

	private sealed class SessionRecorder(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		private readonly Lock _gate = new();

		private readonly List<DeviceSession> _sessions = [];

		public IReadOnlyList<DeviceSession> Sessions
		{
			get
			{
				lock (_gate)
				{
					return [.. _sessions];
				}
			}
		}

		public DeviceSession? Latest
		{
			get
			{
				lock (_gate)
				{
					return _sessions.Count == 0 ? null : _sessions[^1];
				}
			}
		}

		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			DeviceSession session = await inner.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
			lock (_gate)
			{
				_sessions.Add(session);
			}

			return session;
		}
	}

	private sealed class ProbingTransportFactory(ScriptedTransportFactory inner, Action onWrite) : IDeviceTransportFactory
	{
		public string Name => inner.Name;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			new ProbingTransport(await inner.CreateAsync(request, cancellationToken).ConfigureAwait(false), onWrite);
	}

	private sealed class ProbingTransport(IDeviceTransport inner, Action onWrite) : IDeviceTransport
	{
		public bool IsAlive => inner.IsAlive;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			onWrite();
			return inner.WriteAsync(data, cancellationToken);
		}

		public string ReadAvailable() => inner.ReadAvailable();

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}
}
