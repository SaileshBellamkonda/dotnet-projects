// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The base class user durable entities derive from: a typed façade over the engine's untyped
/// <see cref="EntityDefinition"/>.
/// </summary>
/// <remarks>
/// The same boundary <see cref="WorkflowBase{TInput, TResult}"/> and <see cref="StepBase{TInput, TResult}"/> draw
/// — the engine deals in serialized strings because that is what it persists, and authors deal in their own
/// types. The serializer is chosen in the same order: the <see cref="IPayloadSerializer"/> the derived class
/// passes to the constructor, else the operation context's <see cref="EntityOperationContext.PayloadSerializer"/>
/// (the engine's configured one), else <see cref="JsonPayloadSerializer.Default"/>.
/// <para>
/// <strong><see cref="State"/> is mutated, not returned.</strong> An operation reads it, changes it, and the
/// engine commits whatever it holds afterwards. Setting it to <see langword="null"/> deletes the entity, because
/// "has no state" and "does not exist" are the same condition — an entity is not a row that lingers empty.
/// </para>
/// <para>
/// <strong>A throwing operation commits nothing.</strong> The state is captured in its serialized form before
/// the operation runs and restored verbatim if it throws, so a half-applied mutation never reaches storage. That
/// is stricter than a step, which has no state to roll back, and it is why an entity author can throw freely
/// rather than having to unwind by hand.
/// </para>
/// </remarks>
/// <typeparam name="TState">The entity's state type.</typeparam>
public abstract class EntityBase<TState> : EntityDefinition
	where TState : class
{
	private readonly IPayloadSerializer? _serializer;

	/// <summary>Initializes a new instance of the <see cref="EntityBase{TState}"/> class.</summary>
	/// <param name="serializer">
	/// The serializer used for this entity's state, operation input and reply payloads, or <see langword="null"/>
	/// to follow the engine's configured serializer (<see cref="EntityOperationContext.PayloadSerializer"/>, which is
	/// the <see cref="IPayloadSerializer"/> registered in dependency injection, else
	/// <see cref="JsonPayloadSerializer.Default"/>). An argument supplied here always wins over the engine's.
	/// </param>
	protected EntityBase(IPayloadSerializer? serializer = null)
	{
		_serializer = serializer;
	}

	/// <summary>Gets or sets the entity's state for the operation currently running.</summary>
	/// <remarks>
	/// <see langword="null"/> on the way in means the entity does not exist yet — the ordinary case for the first
	/// operation, since signalling an entity nobody has addressed before creates it. <see langword="null"/> on the
	/// way out deletes it.
	/// </remarks>
	protected TState? State { get; set; }

	/// <summary>Gets the context for the operation currently running, or <see langword="null"/> before the first one.</summary>
	/// <remarks>Set per operation rather than held across them, for the same reason <see cref="WorkflowBase{TInput, TResult}.Context"/> is: the next operation may be a different one, on a different generation.</remarks>
	protected EntityOperationContext? Context { get; private set; }

	/// <inheritdoc/>
	public sealed override async Task<EntityOperationResult> RunOperation(EntityOperationContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		Context = context;

		// Captured in its SERIALIZED form, not as the object: an operation that mutates the state in place would
		// otherwise leave the "original" already changed by the time the restore ran.
		string? originalState = context.State;
		IPayloadSerializer serializer = ResolveSerializer(context);
		State = originalState is null ? null : (TState?)serializer.Deserialize(originalState, typeof(TState));

		try
		{
			object? result = await ExecuteOperationAsync(context.OperationName, context.Input).ConfigureAwait(false);

			return new EntityOperationResult
			{
				Result = serializer.Serialize(result),
				State = State is null ? null : serializer.Serialize(State),
			};
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			return new EntityOperationResult
			{
				State = originalState,
				FailureDetails = FailureDetails.FromException(exception),
			};
		}
	}

	/// <summary>Applies one operation to <see cref="State"/>.</summary>
	/// <param name="operationName">The operation that was asked for.</param>
	/// <param name="input">The operation's serialized input, or <see langword="null"/> if it carried none.</param>
	/// <returns>A task completing with the reply to return to a caller that awaited one, or <see langword="null"/> for none.</returns>
	/// <remarks>
	/// Read and write <see cref="State"/> directly; whatever it holds when this returns is what is committed. An
	/// unrecognized operation name should throw — it reaches a caller as a failure, which is far easier to
	/// diagnose than a silent no-op against a durable value.
	/// <para>
	/// No <see cref="CancellationToken"/>, for the same reason a step takes none: an entity's cancellation story
	/// is its lease, not a token, and an operation that abandoned half-way would leave the batch it belongs to in
	/// a state nothing can describe.
	/// </para>
	/// </remarks>
	protected abstract Task<object?> ExecuteOperationAsync(string operationName, string? input);

	/// <summary>Deserializes an operation's input into the type it was sent as.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <param name="input">The serialized input, or <see langword="null"/>.</param>
	/// <returns>The deserialized input, or <see langword="null"/> if there was none.</returns>
	protected TInput? ReadInput<TInput>(string? input)
		where TInput : class
		=> input is null ? null : (TInput?)ResolveSerializer(Context).Deserialize(input, typeof(TInput));

	/// <summary>Picks the serializer for one call: the constructor argument, else the operation context's, else the default.</summary>
	/// <param name="context">The context of the current operation, or <see langword="null"/> before the first one.</param>
	/// <returns>The serializer to use.</returns>
	private IPayloadSerializer ResolveSerializer(EntityOperationContext? context)
		=> _serializer ?? context?.PayloadSerializer ?? JsonPayloadSerializer.Default;
}
