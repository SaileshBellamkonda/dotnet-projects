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
		List<string?> inputs = [];
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options => options.HeaderAllowList.Add("x-tenant"),
			clientFault: TriggerTestHost.Record(inputs));
		Dictionary<string, string> headers = new() { ["x-tenant"] = "acme", ["authorization"] = "secret" };

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(headers: headers));

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted), result);
		WorkflowSnapshot? state = await host.StateAsync(TriggerTestHost.DerivedId("m-1"));
		Assert.NotNull(state);
		Assert.Equal("Orders", state.Name);
		JsonNode input = JsonNode.Parse(Assert.Single(inputs)!)!;
		Assert.Equal("orders", (string?)input["source"]);
		Assert.Equal("m-1", (string?)input["messageId"]);
		Assert.Equal("order-1", (string?)input["body"]!["orderId"]);
		Assert.Equal("""{"x-tenant":"acme"}""", input["headers"]!.ToJsonString());
	}

	// The key is the subscription's, so that a sender cannot pick whose share of a limit its work uses.
	[Theory]
	[InlineData("tenant-a")]
	[InlineData(null)]
	public async Task Dispatch_Start_CarriesTheConfiguredFairnessKey_AndNoneFromTheMessage(string? configured)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(options =>
		{
			options.FairnessKey = configured;
			options.HeaderAllowList.Add("x-fairness-key");
		});
		Dictionary<string, string> headers = new() { ["x-fairness-key"] = "from-header" };

		await host.DispatchAsync(TriggerTestHost.Message("""{"fairnessKey":"from-body"}""", headers: headers));

		Assert.Equal(configured, (await host.StateAsync(TriggerTestHost.DerivedId("m-1")))!.FairnessKey);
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

	/// <summary>Verifies that a value which gives no id is refused: the hash does not stand in for it.</summary>
	/// <param name="body">A body for which the expression gives no id.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"orderId":""}""")]
	[InlineData("""{"orderId":"  "}""")]
	[InlineData("""{"orderId":["a"]}""")]
	[InlineData("""{"orderId":true}""")]
	[InlineData("""{"orderId":"@@"}""")]
	public async Task Dispatch_InstanceIdExpressionThatGivesNoId_IsRejected(string body)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.InstanceIdExpression = "body.orderId");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(body));

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.INVALID_INSTANCE_ID), result);
		Assert.Null(await host.StateAsync(TriggerTestHost.DerivedId("m-1")));
	}

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public async Task Dispatch_InstanceIdExpressionThatFails_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.InstanceIdExpression = "abs(body.orderId)");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.EXPRESSION_FAILED), result);
	}

	/// <summary>Verifies that a sender cannot take the id of another source, here the form a webhook delivery has.</summary>
	/// <param name="body">The body.</param>
	/// <param name="instanceId">The id the instance gets.</param>
	[Theory]
	[InlineData("""{"orderId":"webhook-ci-0f-1"}""", "msg:orders:webhook-ci-0f-1")]
	[InlineData("""{"orderId":42}""", "msg:orders:42")]
	public async Task Dispatch_InstanceIdExpression_KeepsThePrefix(string body, string instanceId)
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(static options => options.InstanceIdExpression = "body.orderId");

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(body));

		Assert.Equal(WorkflowTriggerOutcome.Accepted, result.Outcome);
		Assert.NotNull(await host.StateAsync(instanceId));
		Assert.Null(await host.StateAsync("webhook-ci-0f-1"));
	}

	/// <summary>Two keys that differ only in a lone surrogate would have one UTF-8 form, and so one instance.</summary>
	[Fact]
	public async Task Dispatch_KeyThatIsNotText_IsRejected()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync();

		WorkflowTriggerResult result = await host.DispatchAsync(TriggerTestHost.Message(messageId: "m-\ud800"));

		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.INVALID_INSTANCE_ID), result);
	}

	/// <summary>A message is acknowledged once its start is committed, so a later failure does not start it again.</summary>
	[Fact]
	public async Task Dispatch_SameMessageAfterAFailedInstance_IsDuplicate()
	{
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				options.WorkflowName = "Failing";
				options.WorkflowVersion = "V1";
			},
			withWorker: true);
		await host.DispatchAsync(TriggerTestHost.Message());
		WorkflowSnapshot failed = await host.FinishedAsync(TriggerTestHost.DerivedId("m-1"));

		WorkflowTriggerResult again = await host.DispatchAsync(TriggerTestHost.Message());

		Assert.Equal(WorkflowStatus.Failed, failed.Status);
		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate), again);
		WorkflowSnapshot? current = await host.StateAsync(TriggerTestHost.DerivedId("m-1"));
		Assert.Equal(failed.Instance.ExecutionId, current!.Instance.ExecutionId);
		Assert.Equal(WorkflowStatus.Failed, current.Status);
	}

	[Fact]
	public async Task Dispatch_VersionAndProjection_AreWhatTheInstanceGets()
	{
		List<string?> inputs = [];
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				options.WorkflowVersion = "V2";
				options.Input = "{id: body.orderId}";
			},
			clientFault: TriggerTestHost.Record(inputs));

		await host.DispatchAsync(TriggerTestHost.Message());

		WorkflowSnapshot? state = await host.StateAsync(TriggerTestHost.DerivedId("m-1"));
		Assert.Equal("V2", state!.Version);
		Assert.Equal("""{"id":"order-1"}""", Assert.Single(inputs));
	}

	[Fact]
	public async Task Dispatch_ClientServiceKey_UsesThatClient()
	{
		ServiceCollection services = [];
		services.AddInMemoryWorkflowStore(static store => store.HubName = "default", "bus");
		services.AddWorkflowClient("bus");
		services.AddWorkflowTrigger(TriggerTestHost.SUBSCRIPTION, static options =>
		{
			options.WorkflowName = "Orders";
			options.ClientServiceKey = "bus";
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowTriggerResult result = await provider.GetRequiredService<IWorkflowTriggerDispatcher>()
			.DispatchAsync(TriggerTestHost.SUBSCRIPTION, TriggerTestHost.Message(), TestContext.Current.CancellationToken);

		Assert.Equal(WorkflowTriggerOutcome.Accepted, result.Outcome);
		Assert.NotNull(await provider.GetRequiredKeyedService<IWorkflowClient>("bus")
			.GetStateAsync(TriggerTestHost.DerivedId("m-1"), executionId: null, TestContext.Current.CancellationToken));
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
