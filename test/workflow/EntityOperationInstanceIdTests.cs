// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

namespace GoldBull.Workflow;

/// <summary>Proves that an entity operation cannot start or signal an instance id that <see cref="InstanceIdRule"/> refuses.</summary>
/// <remarks>
/// The effects of an operation commit with the entity's state, so an id the store refuses would fail the whole checkpoint and
/// the batch would be delivered again without end. The refusal therefore has to happen inside the operation.
/// </remarks>
public sealed class EntityOperationInstanceIdTests
{
	private const string START = "start";
	private const string SIGNAL = "signal";
	private const string CALLER = "caller";

	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData(START, "report-v1.2")]
	[InlineData(START, "a b")]
	[InlineData(START, "a#b")]
	[InlineData(START, "")]
	[InlineData(SIGNAL, "@counter@r1.dc1")]
	[InlineData(SIGNAL, "@counter@a?b")]
	[InlineData(SIGNAL, "@a b@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Operation_WithABadId_FailsAlone_AndTheBatchCommits(string operation, string instanceId)
	{
		WorkflowCheckpointRequest request = await DispatchAsync(Signal(operation, instanceId), Signal("add", null));

		// Nothing the failed operation asked for is queued, not even the signal it sent before the refused id.
		Assert.Empty(request.WorkflowMessages);
		Assert.NotNull(request.NewExecution);
		Assert.Equal("added", request.NewExecution.SeedState.ExecutionStartedEvent?.Input);
	}

	[Theory]
	[InlineData(START, "marker.4711")]
	[InlineData(SIGNAL, "marker.4711")]
	[InlineData(SIGNAL, "@counter@marker.4711")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_WithABadId_AnswersAFailureThatDoesNotQuoteTheId(string operation, string instanceId)
	{
		WorkflowMessage call = new()
		{
			Event = new EntityCallScheduledRecord { EventId = 0, InstanceId = "@counter@k", Name = operation, Input = instanceId, ReplyToInstanceId = CALLER, ReplyToExecutionId = "caller-e1" },
			Instance = Instance,
		};

		WorkflowCheckpointRequest request = await DispatchAsync(call);

		WorkflowMessage reply = Assert.Single(request.WorkflowMessages);
		Assert.Equal(CALLER, reply.Instance.InstanceId);
		EntityCallFailedRecord failure = Assert.IsType<EntityCallFailedRecord>(reply.Event);
		Assert.DoesNotContain("marker", JsonPayloadSerializer.Default.Serialize(failure)!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(START, "report-v12")]
	[InlineData(START, null)]
	[InlineData(SIGNAL, "@other@r1:dc1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Operation_WithAGoodOrNoId_CommitsItsEffects(string operation, string? instanceId)
	{
		WorkflowCheckpointRequest request = await DispatchAsync(Signal(operation, instanceId));

		Assert.Equal(2, request.WorkflowMessages.Count);
		string target = request.WorkflowMessages[^1].Instance.InstanceId;
		if (instanceId is null)
		{
			Assert.NotEmpty(target);
		}
		else
		{
			Assert.Equal(instanceId, target);
		}
	}

	private static WorkflowInstanceId Instance => new() { InstanceId = "@counter@k", ExecutionId = "e-1" };

	private static WorkflowMessage Signal(string name, string? input)
		=> new() { Event = new EventRaisedRecord { EventId = -1, Name = name, Input = input }, Instance = Instance };

	/// <summary>Runs one batch through a real dispatcher and returns the checkpoint it produced.</summary>
	private static async Task<WorkflowCheckpointRequest> DispatchAsync(params WorkflowMessage[] messages)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "@counter@k",
			ExecutionId = "e-1",
			LockedUntilUtc = DateTime.MaxValue,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [.. messages],
		};
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => new RelayEntity()));
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		int served = 0;
		using EntityDispatcher dispatcher = new(
			"entities",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);
		return result;
	}

	/// <summary>An entity that signals <c>@other@k</c> and then starts or signals the id its input names.</summary>
	private sealed class RelayEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);

			// A call carries its input as it stands, and so does a signal: both are the id, unserialized.
			if (context.OperationName is START or SIGNAL)
			{
				context.SignalEntity("@other@k", "ping", null);
			}

			if (context.OperationName == START)
			{
				context.StartWorkflow("Report", version: null, context.Input, input: null);
			}
			else if (context.OperationName == SIGNAL)
			{
				context.SignalEntity(context.Input!, "ping", null);
			}

			return Task.FromResult(new EntityOperationResult { State = context.OperationName == "add" ? "added" : context.State });
		}
	}
}
