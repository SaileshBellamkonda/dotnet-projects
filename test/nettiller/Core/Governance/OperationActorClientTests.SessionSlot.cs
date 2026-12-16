// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class OperationActorClientTests
{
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
}
