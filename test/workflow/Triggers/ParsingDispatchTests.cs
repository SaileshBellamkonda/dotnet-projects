// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// What is decided before the action: the size cap, the JSON body, the filter and the message key. The reason codes are
/// those of the trigger contract. None of these messages may leave an instance behind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class ParsingDispatchTests
{
	[Fact]
	public async Task Dispatch_BodyOverTheLimit_IsRejected()
		=> await AssertRejectedAsync(WorkflowTriggerReasons.TOO_LARGE, TriggerTestHost.Message(), static options => options.MaxBodyBytes = 16);

	/// <summary>Verifies that only an empty body or one JSON document is accepted.</summary>
	/// <param name="body">The body.</param>
	[Theory]
	[InlineData("not json")]
	[InlineData("{")]
	[InlineData("{} {}")]
	public async Task Dispatch_BodyThatIsNotJson_IsRejected(string body)
		=> await AssertRejectedAsync(WorkflowTriggerReasons.INVALID_BODY, TriggerTestHost.Message(body));

	/// <summary>Verifies that the depth is bounded, so that nesting cannot exhaust the stack.</summary>
	[Fact]
	public async Task Dispatch_BodyNestedTooDeep_IsRejected()
		=> await AssertRejectedAsync(WorkflowTriggerReasons.INVALID_BODY, TriggerTestHost.Message(new string('[', 10_000) + new string(']', 10_000)));

	/// <summary>Verifies that the body is never used as a key.</summary>
	[Fact]
	public async Task Dispatch_WithoutMessageIdAndKeyExpression_IsRejected()
		=> await AssertRejectedAsync(WorkflowTriggerReasons.NO_KEY, TriggerTestHost.Message(messageId: null));

	/// <summary>Verifies that a configured key expression decides alone: the message id does not stand in for it.</summary>
	/// <param name="body">A body for which the expression gives no key.</param>
	[Theory]
	[InlineData("""{}""")]
	[InlineData("""{"orderId":null}""")]
	[InlineData("""{"orderId":"  "}""")]
	[InlineData("""{"orderId":{"id":1}}""")]
	[InlineData("""{"orderId":true}""")]
	public async Task Dispatch_KeyExpressionThatGivesNoKey_IsRejected(string body)
		=> await AssertRejectedAsync(WorkflowTriggerReasons.NO_KEY, TriggerTestHost.Message(body), static options => options.MessageKeyExpression = "body.orderId");

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public async Task Dispatch_FilterThatFails_IsRejected()
		=> await AssertRejectedAsync(WorkflowTriggerReasons.EXPRESSION_FAILED, TriggerTestHost.Message(), static options => options.Filter = "abs(body.orderId) > `0`");

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public async Task Dispatch_KeyExpressionThatFails_IsRejected()
		=> await AssertRejectedAsync(WorkflowTriggerReasons.EXPRESSION_FAILED, TriggerTestHost.Message(), static options => options.MessageKeyExpression = "abs(body.orderId)");

	[Fact]
	public async Task Dispatch_FilterThatDoesNotMatch_IsFiltered()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.Filter = "body.orderId == 'order-2'");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Filtered), result);
		Assert.Null(await host.StateAsync(TriggerTestHost.DerivedId("m-1")));
	}

	private static async Task AssertRejectedAsync(string reason, WorkflowTriggerMessage message, Action<WorkflowTriggerOptions>? configure = null)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(configure);

		WorkflowTriggerResult result = await host.DispatchAsync(message);

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, reason), result);
		Assert.Null(await host.StateAsync(TriggerTestHost.DerivedId("m-1")));
	}
}
