// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow;

/// <summary>
/// The base class user steps derive from: a typed façade over the engine's untyped
/// <see cref="StepDefinition"/>.
/// </summary>
/// <remarks>
/// The same boundary <see cref="WorkflowBase{TInput, TResult}"/> draws, on the other half of the programming
/// model — and the asymmetry between the two is the point of the model. A workflow is replayed and must be
/// deterministic; a step is not replayed, runs at-least-once, and may freely call the outside world. That is why
/// I/O belongs here and never in a workflow body.
/// <para>
/// At-least-once means a step can run twice: after a lease lapses mid-run, its message is redelivered. A step
/// whose effect is not idempotent needs its own guard — <see cref="WorkflowRunContext.NewGuid"/> gives a
/// workflow a replay-stable key to pass in for exactly this.
/// </para>
/// <para>
/// A workflow passes the step exactly one argument, its <typeparamref name="TInput"/>.
/// </para>
/// </remarks>
/// <typeparam name="TInput">The step's input type.</typeparam>
/// <typeparam name="TResult">The step's result type.</typeparam>
public abstract class StepBase<TInput, TResult> : StepDefinition
	where TInput : BaseInput
	where TResult : BaseResult
{
	private readonly IPayloadSerializer? _serializer;

	/// <summary>Initializes a new instance of the <see cref="StepBase{TInput, TResult}"/> class.</summary>
	/// <param name="serializer">
	/// The serializer used for this step's input and output payloads, or <see langword="null"/> to follow the
	/// engine's configured serializer (<see cref="StepRunContext.PayloadSerializer"/>, which is the
	/// <see cref="IPayloadSerializer"/> registered in dependency injection, else
	/// <see cref="JsonPayloadSerializer.Default"/>). An argument supplied here always wins over the engine's.
	/// </param>
	protected StepBase(IPayloadSerializer? serializer = null)
	{
		_serializer = serializer;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The step was scheduled with no argument or with more than one.</exception>
	public sealed override async Task<string?> Run(StepRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);

		IPayloadSerializer serializer = _serializer ?? context.PayloadSerializer;
		TResult result = await RunAsync(context, (TInput)serializer.Deserialize(ReadArgument(input), typeof(TInput))!).ConfigureAwait(false);

		return serializer.Serialize(result);
	}

	/// <summary>Gets the payload of the input from the argument array a workflow schedules a step with.</summary>
	/// <remarks>Text that is not an array is the input itself, as a direct caller of <see cref="Run"/> passes it.</remarks>
	private static string? ReadArgument(string? input)
	{
		if (input is null || !input.AsSpan().TrimStart().StartsWith('['))
		{
			return input;
		}

		using JsonDocument arguments = JsonDocument.Parse(input);
		int count = arguments.RootElement.GetArrayLength();

		return count == 1
			? arguments.RootElement[0].GetRawText()
			: throw new InvalidOperationException($"A step with input '{typeof(TInput).Name}' takes one argument, but {count} were provided.");
	}

	/// <summary>Runs the step.</summary>
	/// <param name="context">Describes the workflow instance on whose behalf this step is running.</param>
	/// <param name="input">The deserialized input.</param>
	/// <returns>A task completing with the step's result.</returns>
	/// <remarks>
	/// Free to do anything a normal method can — call a service, write to a database, read the clock. Throwing
	/// reports a failure the workflow observes and can handle; throw
	/// <see cref="Engine.Exceptions.StepFailureException"/> to control the structured detail it sees.
	/// </remarks>
	protected abstract Task<TResult> RunAsync(StepRunContext context, TInput input);
}
