// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The start action. The expectations come from the rules of the trigger contract: the id is <c>msg:</c>, the
/// subscription and the SHA-256 of the message key, a second message with the same key starts nothing, and an outage, a
/// refusal and any other failure give different outcomes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class StartDispatchTests
{
	[Fact]
	public async Task Dispatch_NewMessage_IsAcceptedUnderTheDerivedId()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.HeaderAllowList.Add("x-tenant"));
		Dictionary<string, string> headers = new() { ["x-tenant"] = "acme", ["authorization"] = "secret" };

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(headers: headers));

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted), result);
		WorkflowSnapshot? state = await host.StateAsync(TriggerTestHost.DerivedId("m-1"));
		Assert.NotNull(state);
		Assert.Equal("Orders", state.Name);
		JsonNode input = JsonNode.Parse(state.Input!)!;
		Assert.Equal("orders", (string?)input["source"]);
		Assert.Equal("m-1", (string?)input["messageId"]);
		Assert.Equal("order-1", (string?)input["body"]!["orderId"]);
		Assert.Equal("""{"x-tenant":"acme"}""", input["headers"]!.ToJsonString());
	}

	[Fact]
	public async Task Dispatch_SameMessageAgain_IsDuplicate()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		await host.DispatchAsync(TriggerTestHost.Message());

		WorkflowTriggerResult again = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate), again);
	}

	[Fact]
	public async Task Dispatch_KeyExpression_KnowsARepeatByItsValue()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.MessageKeyExpression = "body.orderId");

		WorkflowTriggerResult first = await host.DispatchAsync(TriggerTestHost.Message(messageId: "m-1"));
		WorkflowTriggerResult second = await host.DispatchAsync(TriggerTestHost.Message(messageId: "m-2"));

		Assert.Equal(WorkflowTriggerOutcome.Accepted, first.Outcome);
		Assert.Equal(WorkflowTriggerOutcome.Duplicate, second.Outcome);
		Assert.NotNull(await host.StateAsync(TriggerTestHost.DerivedId("order-1")));
	}

	[Fact]
	public async Task Dispatch_IdHeldByAnotherWorkflow_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		await host.Client.StartWorkflowAsync(TriggerTestHost.DerivedId("m-1"), "Failing", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.OTHER_WORKFLOW), result);
	}

	[Fact]
	public async Task Dispatch_InstanceIdExpression_ReplacesTheHashNotThePrefix()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.InstanceIdExpression = "body.orderId");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(WorkflowTriggerOutcome.Accepted, result.Outcome);
		Assert.NotNull(await host.StateAsync("msg:orders:order-1"));
	}

	/// <summary>Verifies that a sender cannot take an entity address or an id the engine refuses.</summary>
	/// <param name="orderId">The value the expression reads.</param>
	/// <param name="repeat">How often the value is repeated, to exceed the 255 characters of an instance id.</param>
	[Theory]
	[InlineData("@counter@k", 1)]
	[InlineData("x", 300)]
	public async Task Dispatch_IdThatIsNotAllowed_IsRejected(string orderId, int repeat)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.InstanceIdExpression = "body.orderId");
		string value = string.Concat(Enumerable.Repeat(orderId, repeat));

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message($$"""{"orderId":"{{value}}"}"""));

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.INVALID_INSTANCE_ID), result);
	}

	[Fact]
	public async Task Dispatch_ClientRefusesTheMessage_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		host.Faults.Create = new ArgumentException("Refused.");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.START_REFUSED), result);
	}

	[Fact]
	public async Task Dispatch_StoreAway_IsUnavailable()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		host.Faults.Everything = new TransientWorkflowStoreException("The store is away.");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable), result);
	}

	[Fact]
	public async Task Dispatch_CreationFailsWhileTheStoreAnswers_IsFailed()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();
		host.Faults.Create = new InvalidOperationException("Broken.");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Failed), result);
	}
}
