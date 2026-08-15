// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The base class user workflows derive from: a typed façade over the engine's untyped
/// <see cref="WorkflowDefinition"/>.
/// </summary>
/// <remarks>
/// The engine deals in serialized strings, because that is what it persists and replays. Workflow authors deal
/// in their own types. This class is the boundary between the two, and it defaults to JSON without forcing it.
/// The serializer is chosen in this order: the <see cref="IPayloadSerializer"/> the derived class passes to the
/// constructor, else the run context's <see cref="WorkflowRunContext.PayloadSerializer"/> (the engine's configured
/// one — the <see cref="IPayloadSerializer"/> registered in dependency injection), else
/// <see cref="JsonPayloadSerializer.Default"/>. Only the workflow's own input, output, status and event payloads
/// pass through it; the engine's history events and message envelopes never do.
/// <para>
/// The typed layer lives here, which is what lets the untyped <see cref="WorkflowDefinition"/> stay free of serialization policy — the
/// engine never needs to know what a workflow's input means.
/// </para>
/// <para>
/// Deriving from this rather than <see cref="WorkflowDefinition"/> directly costs nothing at runtime and buys
/// the input/output serialization, external-event dispatch and custom-status plumbing that every workflow would
/// otherwise repeat.
/// </para>
/// </remarks>
/// <typeparam name="TInput">The workflow's input type.</typeparam>
/// <typeparam name="TResult">The workflow's result type.</typeparam>
public abstract class WorkflowBase<TInput, TResult> : WorkflowDefinition
	where TInput : BaseInput
	where TResult : BaseResult
{
	private readonly IPayloadSerializer? _serializer;

	/// <summary>Initializes a new instance of the <see cref="WorkflowBase{TInput, TResult}"/> class.</summary>
	/// <param name="serializer">
	/// The serializer used for this workflow's input, output and status payloads, or <see langword="null"/> to
	/// follow the engine's configured serializer (<see cref="WorkflowRunContext.PayloadSerializer"/>, which is the
	/// <see cref="IPayloadSerializer"/> registered in dependency injection, else
	/// <see cref="JsonPayloadSerializer.Default"/>). An argument supplied here always wins over the engine's.
	/// </param>
	protected WorkflowBase(IPayloadSerializer? serializer = null)
	{
		_serializer = serializer;
	}

	/// <summary>Gets the run context for the turn currently executing, or <see langword="null"/> before the first turn.</summary>
	/// <remarks>
	/// Set on every turn rather than held across them, because a continue-as-new runs a genuinely new generation
	/// with its own context. Reading a stale one would schedule work against a generation that has ended.
	/// </remarks>
	protected WorkflowRunContext? Context { get; private set; }

	/// <inheritdoc/>
	public sealed override async Task<string?> Execute(WorkflowRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);

		Context = context;
		IPayloadSerializer serializer = ResolveSerializer(context);
		TResult result = await ExecuteAsync(context, (TInput)serializer.Deserialize(input, typeof(TInput))!).ConfigureAwait(true);

		return serializer.Serialize(result);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Forwards the raw serialized payload to <see cref="OnEvent"/> unchanged — there is no typed path to skip.
	/// Deliberately not <see langword="sealed"/>, so a workflow with more elaborate event-handling needs (an event
	/// whose shape varies by name, say) can override this instead and parse <paramref name="input"/> itself.
	/// </remarks>
	public override void HandleExternalEvent(WorkflowRunContext context, string name, string? input)
		=> OnEvent(name, input);

	/// <inheritdoc/>
	/// <remarks>Serialized so a caller reading it back gets the same shape every other payload has.</remarks>
	public override string? GetStatus() => ResolveSerializer(Context).Serialize(OnGetStatus());

	/// <summary>Runs the workflow.</summary>
	/// <param name="context">The run context: schedules steps, timers and sub-workflows, and supplies replay-safe time and identifiers.</param>
	/// <param name="input">The deserialized input.</param>
	/// <returns>A task completing with the workflow's result.</returns>
	/// <remarks>
	/// <strong>This method is replayed.</strong> Every decision it makes must depend only on its input and on
	/// what it awaits from <paramref name="context"/> — never on the clock, a random number, a static field or
	/// an I/O call. Use <see cref="WorkflowRunContext.CurrentUtcDateTime"/> and
	/// <see cref="WorkflowRunContext.NewGuid"/>, and put anything non-deterministic in a step.
	/// </remarks>
	protected abstract Task<TResult> ExecuteAsync(WorkflowRunContext context, TInput input);

	/// <summary>Handles an external event raised against this instance.</summary>
	/// <param name="name">The event name.</param>
	/// <param name="input">The event's serialized payload, or <see langword="null"/> if it carried none.</param>
	/// <remarks>Does nothing by default, so a workflow that receives no external events need not implement it.</remarks>
	protected virtual void OnEvent(string name, string? input)
	{
	}

	/// <summary>Describes this workflow's progress to whoever is watching it.</summary>
	/// <returns>The status to publish, or <see langword="null"/> to publish none.</returns>
	/// <remarks>
	/// Called after each turn, so it should report where the workflow is <em>now</em>. It must not have side
	/// effects: it runs during replay too.
	/// </remarks>
	protected virtual object? OnGetStatus() => null;

	/// <summary>Picks the serializer for one call: the constructor argument, else the run context's, else the default.</summary>
	/// <param name="context">The run context of the current turn, or <see langword="null"/> before the first one.</param>
	/// <returns>The serializer to use.</returns>
	/// <remarks><see cref="GetStatus"/> can be called before any turn has run, which is why <paramref name="context"/> may be <see langword="null"/>.</remarks>
	private IPayloadSerializer ResolveSerializer(WorkflowRunContext? context)
		=> _serializer ?? context?.PayloadSerializer ?? JsonPayloadSerializer.Default;
}
