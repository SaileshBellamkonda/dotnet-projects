// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the built-in entity call workflow: the operation and its input reach the entity as given, the reply comes
/// back as stored, and an input that addresses no entity is refused.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntityCallWorkflowTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task Execute_CallsTheEntity_AndReturnsTheReplyAsStored()
	{
		// A serializer that records every call: none of the two payloads may pass through it.
		RecordingPayloadSerializer serializer = new();
		ReplayWorkflowRunContext context = NewContext(serializer);
		string? input = JsonPayloadSerializer.Default.Serialize(new EntityCallWorkflowInput
		{
			EntityId = "@counter@k",
			Operation = "add",
			Input = JsonSerializer.Deserialize<JsonElement>("""{"n":123456789012345678901234567890}"""),
		});

		Task<string?> pending = new EntityCallWorkflow().Execute(context, input);

		CallEntityAction action = Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions));
		Assert.Equal("@counter@k", action.InstanceId);
		Assert.Equal("add", action.OperationName);
		Assert.Equal("""{"n":123456789012345678901234567890}""", action.Input);

		context.HandleEntityCallCompletedEvent(new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = action.Id, Result = """{"total":5}""" });

		Assert.Equal("""{"total":5}""", await pending.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(serializer.Calls);
	}

	[Fact]
	public void Execute_WithoutAnOperationInput_SendsNone()
	{
		ReplayWorkflowRunContext context = NewContext(JsonPayloadSerializer.Default);

		_ = new EntityCallWorkflow().Execute(context, """{"entityId":"@counter@k","operation":"get"}""");

		Assert.Null(Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions)).Input);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("""{"entityId":"an-ordinary-instance","operation":"add"}""")]
	[InlineData("""{"entityId":"@counter@k","operation":" "}""")]
	public async Task Execute_ThatAddressesNoEntityOperation_IsRefused(string? input)
	{
		ReplayWorkflowRunContext context = NewContext(JsonPayloadSerializer.Default);

		await Assert.ThrowsAsync<ArgumentException>(() => new EntityCallWorkflow().Execute(context, input)).ConfigureAwait(true);

		Assert.Empty(context.PendingActions);
	}

	[Fact]
	public void TheWorkflow_IsRegisteredUnderTheReservedNameAndVersion()
	{
		WorkflowAttribute? attribute = typeof(EntityCallWorkflow).GetCustomAttribute<WorkflowAttribute>();

		Assert.NotNull(attribute);
		Assert.Equal(WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME, attribute.Name);
		Assert.Equal(WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION, attribute.Version);
	}

	private static ReplayWorkflowRunContext NewContext(IPayloadSerializer serializer)
		=> new(new WorkflowInstanceId { InstanceId = "caller-instance", ExecutionId = "caller-execution" }, serializer);
}
