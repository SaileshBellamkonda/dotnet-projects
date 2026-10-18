// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>The input of <see cref="HttpMessageOrderWorkflow"/>.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record HttpMessageOrderInput : BaseInput;

/// <summary>What <see cref="HttpMessageOrderWorkflow"/> saw, in the order it arrived.</summary>
internal sealed record HttpMessageOrderResult : BaseResult
{
	/// <summary>Gets the operations the entity applied, in the order it applied them.</summary>
	public required string Journal { get; init; }

	/// <summary>Gets the payloads of the events the workflow received, in the order it received them.</summary>
	public required string Events { get; init; }
}

/// <summary>An entity that records the order in which it applies its operations.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via the worker builder's AddEntity factory.")]
[Entity(Name = "journal")]
internal sealed class HttpJournalEntity : EntityBase<List<string>>
{
	/// <inheritdoc/>
	protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
	{
		State ??= [];
		State.Add(operationName);
		return Task.FromResult<object?>(string.Join(',', State));
	}
}

/// <summary>
/// Sends mixed messages that share one turn: a signal and then a call to one entity, several rounds over, and several
/// events of one name.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(HttpMessageOrderWorkflow), Version = "V1")]
internal sealed class HttpMessageOrderWorkflow : WorkflowBase<HttpMessageOrderInput, HttpMessageOrderResult>
{
	/// <summary>How many rounds and events the workflow sends: enough that no order but the sent one passes by chance.</summary>
	internal const int ROUNDS = 8;

	/// <inheritdoc/>
	protected override async Task<HttpMessageOrderResult> ExecuteAsync(WorkflowRunContext context, HttpMessageOrderInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		string journal = string.Empty;
		for (int round = 1; round <= ROUNDS; round++)
		{
			context.SignalEntity("journal", context.Instance.InstanceId, $"signal{round}");
			journal = await context.CallEntityAsync<string>("journal", context.Instance.InstanceId, $"call{round}").ConfigureAwait(true);
		}

		for (int position = 1; position <= ROUNDS; position++)
		{
			context.SendEvent(context.Instance.InstanceId, "item", position);
		}

		List<int> received = [];
		for (int position = 1; position <= ROUNDS; position++)
		{
			received.Add(await context.ReceiveEvent<int>("item").ConfigureAwait(true));
		}

		return new HttpMessageOrderResult { Journal = journal, Events = string.Join(',', received) };
	}
}
