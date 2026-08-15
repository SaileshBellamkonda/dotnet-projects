// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Provides durable-entity operations on <see cref="WorkflowRunContext"/>.
/// </summary>
/// <remarks>
/// Extensions on the hosting layer rather than members on the run context, matching
/// <see cref="WorkflowRunContextExtensions"/>: addressing an entity is a convention over the engine's plain
/// event-sending primitive, and the engine stays free of it.
/// </remarks>
public static class WorkflowEntityExtensions
{
	/// <summary>Signals a durable entity, creating it if it does not exist.</summary>
	/// <param name="context">The run context of the workflow doing the signalling.</param>
	/// <param name="entityName">The target entity's registered name.</param>
	/// <param name="entityKey">The target entity's key. May contain <c>@</c>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="entityName"/> contains <c>@</c>, or <paramref name="operationName"/> is <see langword="null"/>, empty or white space.</exception>
	/// <remarks>
	/// <strong>Fire-and-forget, and replay-safe.</strong> It returns nothing to await, so a workflow that signals
	/// an entity does not block on it and cannot deadlock against one that signals back. The send is recorded in
	/// history like any other, so replaying the turn does not send it twice.
	/// <para>
	/// Signalling an entity nobody has addressed before <em>creates</em> it: the message carries the instance row
	/// it needs, and the store writes that row only if it is genuinely absent. There is no separate "create
	/// entity" call and no window in which the signal exists but its target does not.
	/// </para>
	/// </remarks>
	public static void SignalEntity(this WorkflowRunContext context, string entityName, string entityKey, string operationName, object? input = null)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		context.SendEvent(EntityInstanceId.Format(entityName, entityKey), operationName, input);
	}

	/// <summary>Signals a durable entity, to be delivered no earlier than a given instant.</summary>
	/// <param name="context">The run context of the workflow doing the signalling.</param>
	/// <param name="entityName">The target entity's registered name.</param>
	/// <param name="entityKey">The target entity's key. May contain <c>@</c>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="deliverAt">The UTC instant before which the signal must not be delivered.</param>
	/// <param name="input">The operation's input, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="entityName"/> contains <c>@</c>, or <paramref name="operationName"/> is <see langword="null"/>, empty or white space.</exception>
	/// <remarks>
	/// The delay is durable, not a timer this workflow waits on: the message is enqueued invisible until
	/// <paramref name="deliverAt"/>, so the signalling workflow may complete — or the process may restart — long
	/// before it lands.
	/// <para>
	/// Compute <paramref name="deliverAt"/> from <see cref="WorkflowRunContext.CurrentUtcDateTime"/>, never from
	/// <see cref="DateTime.UtcNow"/>, or the instant differs on every replay.
	/// </para>
	/// </remarks>
	public static void SignalEntityAt(this WorkflowRunContext context, string entityName, string entityKey, string operationName, DateTime deliverAt, object? input = null)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		context.SendEvent(EntityInstanceId.Format(entityName, entityKey), operationName, input, deliverAt);
	}

	/// <summary>Calls a durable entity's operation and returns its reply, creating the entity if it does not exist.</summary>
	/// <typeparam name="TResult">The reply's type.</typeparam>
	/// <param name="context">The run context of the workflow making the call.</param>
	/// <param name="entityName">The target entity's registered name.</param>
	/// <param name="entityKey">The target entity's key. May contain <c>@</c>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes with the operation's reply.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="entityName"/> contains <c>@</c>, or <paramref name="operationName"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="Engine.Exceptions.EntityCallFailedException">The operation failed, or could not be applied at all.</exception>
	/// <remarks>
	/// <strong>The blocking counterpart to <see cref="SignalEntity"/>, and the difference is not just the return
	/// value.</strong> A signal is recorded and forgotten; a call parks this workflow until the entity answers.
	/// Reach for the signal unless the reply actually changes what this workflow does next — a workflow that
	/// waits is a workflow that can be kept waiting.
	/// <para>
	/// Replay-safe like every other awaited call: the request is recorded in history, so replaying the turn
	/// re-uses the recorded reply rather than calling the entity a second time.
	/// </para>
	/// <para>
	/// <strong>An entity operation must never call back into the workflow calling it.</strong> One claim covers
	/// an entity's whole batch, so an operation that waited on its caller would hold the entity's lease until it
	/// lapsed, then start over — a deadlock that resolves itself into a livelock.
	/// </para>
	/// </remarks>
	public static Task<TResult> CallEntityAsync<TResult>(this WorkflowRunContext context, string entityName, string entityKey, string operationName, object? input = null)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		return context.CallEntity<TResult>(EntityInstanceId.Format(entityName, entityKey), operationName, input);
	}

	/// <summary>Takes exclusive access to several durable entities at once, and holds it until the returned scope is disposed.</summary>
	/// <param name="context">The run context of the workflow entering the critical section.</param>
	/// <param name="entities">The entities to lock, by name and key. Order and duplicates do not matter.</param>
	/// <returns>A task that completes, once every entity is held, with the scope that releases them.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="entities"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="entities"/> is empty, or a name contains <c>@</c>.</exception>
	/// <remarks>
	/// <strong>What this buys is atomicity across entities, which nothing else here offers.</strong> Two entities
	/// signalled in sequence can interleave with another workflow doing the same; a critical section makes the
	/// pair indivisible.
	/// <para>
	/// <strong>Inside the section, use <see cref="CallEntityAsync{TResult}"/>, not
	/// <see cref="SignalEntity"/>.</strong> A signal carries no sender, so a locked entity cannot tell the
	/// holder's signal from anyone else's and defers them all — including the holder's own. A call carries the
	/// caller's identity and is admitted.
	/// </para>
	/// <para>
	/// Prefer <c>await using</c>, so an exception inside the section still releases. Locks are ordered
	/// canonically by the engine, so two workflows locking overlapping sets cannot deadlock against each other.
	/// </para>
	/// </remarks>
	public static Task<IAsyncDisposable> LockEntitiesAsync(this WorkflowRunContext context, params IEnumerable<(string Name, string Key)> entities)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(entities);

		return context.LockEntities([.. entities.Select(entity => EntityInstanceId.Format(entity.Name, entity.Key))]);
	}
}
