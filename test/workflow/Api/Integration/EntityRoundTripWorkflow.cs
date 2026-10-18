// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>The workflow input for <see cref="EntityRoundTripWorkflow"/>: which entity key to exercise.</summary>
/// <remarks>A fresh key per test run, so parallel or repeated runs never collide on the same entity row.</remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches this workflow.")]
internal sealed record EntityRoundTripInput : BaseInput
{
	/// <summary>Gets the key of the <see cref="CounterEntity"/> instance to exercise.</summary>
	public required string EntityKey { get; init; }
}

/// <summary>A minimal accumulating durable entity - the only one anywhere in this repo run against a real worker.</summary>
/// <remarks>
/// <c>add</c> creates the entity on first use (an entity with no prior state starts from zero) and returns the
/// running total, so a caller can observe accumulation without a separate read operation. <c>delete</c> sets
/// <see cref="State"/> to <see langword="null"/> - per <see cref="EntityBase{TState}"/>'s own remarks, that is
/// deletion, not a separate flag.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via the worker builder's AddEntity factory.")]
[Entity(Name = "counter")]
internal sealed class CounterEntity : EntityBase<CounterState>
{
	/// <inheritdoc/>
	protected override Task<object?> ExecuteOperationAsync(string operationName, string? input) => operationName switch
	{
		"add" => Add(input),
		"delete" => Delete(),
		_ => throw new InvalidOperationException($"Unknown operation '{operationName}'."),
	};

	private Task<object?> Add(string? input)
	{
		State ??= new CounterState();
		State.Value += int.Parse(input!, CultureInfo.InvariantCulture);
		return Task.FromResult<object?>(State.Value);
	}

	private Task<object?> Delete()
	{
		State = null;
		return Task.FromResult<object?>(null);
	}
}

/// <summary><see cref="CounterEntity"/>'s state: a running total.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization inside EntityBase<TState>.")]
internal sealed class CounterState
{
	/// <summary>Gets or sets the running total.</summary>
	public int Value { get; set; }
}

/// <summary>
/// Exercises a <see cref="CounterEntity"/> through every path a workflow can reach one by: a fire-and-forget
/// signal, a blocking call, a critical section, and a deleting signal - the only workflow anywhere in this repo
/// that touches a durable entity at all, written so <c>EntityRoundTripTests</c> has something real to observe
/// through the REST API's read-only entity surface.
/// </summary>
/// <remarks>
/// Holds the lock for a short durable timer, deliberately, so a polling test has a real window in which
/// <c>GET /entities/counter/{key}</c> reports <c>lockedBy</c> non-null before it clears again on release.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(EntityRoundTripWorkflow), Version = "V1")]
internal sealed class EntityRoundTripWorkflow : WorkflowBase<EntityRoundTripInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EntityRoundTripInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		// Signal then call: the reply from the call proves the signal already landed (5 + 10 = 15), since a batch
		// claimed together is applied in send order - see WorkflowEntityExtensions' own remarks.
		context.SignalEntity("counter", input.EntityKey, "add", 5);
		await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 10).ConfigureAwait(true);

		await using (ConfiguredAsyncDisposable @lock = (await context.LockEntitiesAsync(("counter", input.EntityKey)).ConfigureAwait(true)).ConfigureAwait(true))
		{
			// A call, not a signal - a locked entity defers every signal, including the holder's own.
			await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 1).ConfigureAwait(true);
			await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(8), true).ConfigureAwait(true);
		}

		// A no-op call, awaited, before the closing delete: releasing the lock alone updates only the workflow's
		// own history, not the entity's published lockedBy token, which only clears the next time the entity
		// itself is actually dispatched again. Without this call, that next dispatch IS the delete below, and
		// "unlocked but not yet deleted" is never independently observable.
		await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 0).ConfigureAwait(true);

		context.SignalEntity("counter", input.EntityKey, "delete");
		return new EmptyResult();
	}
}
