// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The raise event action. The expectations come from the rules of the trigger contract: the event reaches a running
/// instance of the configured workflow through the relay workflow, and a relay id is the derived id and an attempt number,
/// with three attempts in all.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class RaiseEventDispatchTests
{
	[Fact]
	public async Task Dispatch_ForAWaitingTarget_DeliversTheEvent()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowSnapshot target = await host.FinishedAsync("order-1");
		WorkflowTriggerResult again = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted), result);
		Assert.Equal(WorkflowStatus.Completed, target.Status);
		Assert.Equal("order-1", (string?)JsonNode.Parse(target.Output!)!["event"]!["body"]!["orderId"]);
		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate), again);
	}

	[Fact]
	public async Task Dispatch_ForAMissingTarget_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_NOT_FOUND), result);
	}

	[Fact]
	public async Task Dispatch_ForATargetOfAnotherWorkflow_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);
		await host.Client.StartWorkflowAsync("order-1", "Failing", "V1", new EmptyInput(), host.Token);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.OTHER_WORKFLOW), result);
	}

	[Fact]
	public async Task Dispatch_ForAFinishedTarget_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		await host.Client.StartWorkflowAsync("order-1", "Orders", "V1", new EmptyInput(), host.Token);
		await host.Client.RaiseEventAsync("order-1", "paid", new EmptyInput(), host.Token);
		await host.FinishedAsync("order-1");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.TARGET_FINISHED), result);
	}

	[Fact]
	public async Task Dispatch_ForAnEntityAddress_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise);

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message("""{"orderId":"@counter@k"}"""));

		Assert.Equal(Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID), result);
	}

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public async Task Dispatch_TargetExpressionThatFails_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options =>
		{
			Raise(options);
			options.InstanceIdExpression = "abs(body.orderId)";
		});

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED), result);
	}

	[Fact]
	public async Task Dispatch_AfterThreeFailedRelays_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(Raise, withWorker: true);
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			string relay = string.Create(CultureInfo.InvariantCulture, $"{TriggerTestHost.DerivedId("m-1")}:{attempt}");
			await host.Client.StartWorkflowAsync(relay, "Failing", "V1", new EmptyInput(), host.Token);
			Assert.Equal(WorkflowStatus.Failed, (await host.FinishedAsync(relay)).Status);
		}

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(Rejected(WorkflowTriggerReasons.DISPATCH_FAILED), result);
	}

	private static void Raise(WorkflowTriggerOptions options)
	{
		options.Action = WorkflowTriggerAction.RaiseEvent;
		options.EventName = "paid";
		options.InstanceIdExpression = "body.orderId";
	}

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);
}
