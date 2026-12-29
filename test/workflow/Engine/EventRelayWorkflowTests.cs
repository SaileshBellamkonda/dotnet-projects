// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The built-in event relay: it sends the one event its input names, a replay of its history sends nothing more, and it
/// refuses a target that is not a workflow instance. The expectations follow from the input type: the event name and the
/// JSON text of the data reach the target unchanged.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EventRelayWorkflowTests
{
	private const string INPUT = """{"instanceId":"order-1","eventName":"paid","data":{"b":1,"a":[2,null]}}""";

	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "relay-instance", ExecutionId = "relay-execution" };

	[Fact]
	public void Execute_SendsTheEventOnce_AndCompletes()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(INPUT);

		SendEventAction sent = Assert.Single(actions.OfType<SendEventAction>());
		Assert.Equal("order-1", sent.InstanceId);
		Assert.Equal("paid", sent.EventName);
		Assert.Equal("""{"b":1,"a":[2,null]}""", sent.EventData);
		Assert.Null(sent.DeliverAt);
		Assert.Equal(WorkflowStatus.Completed, Assert.Single(actions.OfType<CompleteWorkflowAction>()).Status);
	}

	[Theory]
	[InlineData("""{"instanceId":"order-1","eventName":"paid"}""")]
	[InlineData("""{"instanceId":"order-1","eventName":"paid","data":null}""")]
	public void Execute_WithoutData_SendsAnEventWithoutAPayload(string input)
		=> Assert.Null(Assert.Single(Replay(input).OfType<SendEventAction>()).EventData);

	[Fact]
	public void Execute_ReplayingTheStoredSend_DoesNotSendAgain()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(INPUT, new EventSentRecord { EventId = 0, InstanceId = "order-1", Name = "paid" });

		Assert.Empty(actions.OfType<SendEventAction>());
		Assert.Equal(WorkflowStatus.Completed, Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions)).Status);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("""{"instanceId":"@counter@k","eventName":"add"}""")]
	[InlineData("""{"instanceId":"@@","eventName":"add"}""")]
	[InlineData("""{"instanceId":" ","eventName":"paid"}""")]
	[InlineData("""{"instanceId":"order-1","eventName":" "}""")]
	public async Task Execute_ThatAddressesNoWorkflowEvent_IsRefused(string? input)
	{
		ReplayWorkflowRunContext context = new(_instance, JsonPayloadSerializer.Default);

		await Assert.ThrowsAsync<ArgumentException>(() => new EventRelayWorkflow().Execute(context, input)).ConfigureAwait(true);

		Assert.Empty(context.PendingActions);
	}

	[Fact]
	public void TheWorkflow_IsRegisteredUnderTheReservedNameAndVersion()
	{
		WorkflowAttribute? attribute = typeof(EventRelayWorkflow).GetCustomAttribute<WorkflowAttribute>();

		Assert.NotNull(attribute);
		Assert.Equal("Workflow/EventRelay", attribute.Name);
		Assert.Equal("V1", attribute.Version);
	}

	// One turn over a history that starts the relay with the input and holds the given records after that.
	private static IReadOnlyList<WorkflowAction> Replay(string input, params WorkflowEvent[] history)
	{
		WorkflowReplayState state = new(
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Name = "Workflow/EventRelay", Input = input, Instance = _instance },
			.. history,
		]);

		return new WorkflowReplayExecutor(state, new EventRelayWorkflow()).Execute();
	}
}
