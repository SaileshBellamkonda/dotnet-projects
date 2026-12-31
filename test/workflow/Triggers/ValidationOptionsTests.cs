// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The options of a subscription are checked when the host starts. The rules are those of the trigger contract: a name
/// that can be part of an instance id, a workflow that is not built into the engine, what an event needs, positive limits
/// and expressions that parse.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ValidationOptionsTests
{
	[Fact]
	public void Validate_MinimalOptions_AreAccepted()
		=> Assert.Empty(Failures(static _ => { }));

	[Fact]
	public void Validate_EventOptions_AreAccepted()
		=> Assert.Empty(Failures(static options =>
		{
			options.Action = WorkflowTriggerAction.RaiseEvent;
			options.EventName = "paid";
			options.InstanceIdExpression = "body.orderId";
			options.MessageKeyExpression = "body.paymentId";
			options.Filter = "body.paid";
			options.Input = "body";
			options.HeaderAllowList.Add("x-tenant");
			options.MissingTargetRetry = TimeSpan.Zero;
		}));

	/// <summary>A name of 100 characters is the longest accepted.</summary>
	[Fact]
	public void Validate_LongestName_IsAccepted()
		=> Assert.Empty(Failures(static _ => { }, new string('a', 100)));

	/// <summary>Verifies that a name that cannot be part of an instance id is refused. <c>:</c> separates the parts of the id.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("orders:eu")]
	[InlineData("orders eu!")]
	[InlineData("orders\n")]
	public void Validate_NameThatCannotBePartOfAnId_IsRefused(string name)
		=> AssertRefused("name", static _ => { }, name);

	[Fact]
	public void Validate_NameThatIsTooLong_IsRefused()
		=> AssertRefused("name", static _ => { }, new string('a', 101));

	/// <summary>The two names are the workflows built into the engine; names are compared ordinally, as for a webhook.</summary>
	/// <param name="workflowName">The workflow name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Workflow/EventRelay")]
	[InlineData("Workflow/EntityCall")]
	public void Validate_WorkflowNameThatIsMissingOrBuiltIn_IsRefused(string workflowName)
		=> AssertRefused(nameof(WorkflowTriggerOptions.WorkflowName), options => options.WorkflowName = workflowName);

	[Fact]
	public void Validate_UnknownAction_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.Action), static options => options.Action = (WorkflowTriggerAction)7);

	/// <summary>An event name without the event action usually means that the action was forgotten, as for a webhook.</summary>
	[Fact]
	public void Validate_EventNameWithoutEventAction_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.EventName), static options => options.EventName = "paid");

	[Fact]
	public void Validate_InstanceIdExpressionWithoutEventAction_IsAccepted()
		=> Assert.Empty(Failures(static options => options.InstanceIdExpression = "body.orderId"));

	[Fact]
	public void Validate_EventActionWithoutEventName_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.EventName), static options =>
		{
			options.Action = WorkflowTriggerAction.RaiseEvent;
			options.InstanceIdExpression = "body.orderId";
		});

	[Fact]
	public void Validate_EventActionWithoutInstanceIdExpression_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.InstanceIdExpression), static options =>
		{
			options.Action = WorkflowTriggerAction.RaiseEvent;
			options.EventName = "paid";
		});

	[Fact]
	public void Validate_LimitsThatAreNotPositive_AreEachReported()
	{
		IReadOnlyList<string> failures = Failures(static options =>
		{
			options.MaxBodyBytes = 0;
			options.MaxConcurrency = 0;
			options.MaxDispatchAttempts = -1;
			options.MissingTargetRetry = TimeSpan.FromSeconds(-1);
			options.Backoff.InitialDelay = TimeSpan.Zero;
		});

		Assert.Equal(5, failures.Count);
	}

	[Fact]
	public void Validate_LongestDelayBelowTheFirst_IsRefused()
		=> AssertRefused("Backoff", static options => options.Backoff.MaxDelay = TimeSpan.FromMilliseconds(1));

	[Fact]
	public void Validate_BlankHeaderName_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.HeaderAllowList), static options => options.HeaderAllowList.Add(" "));

	[Fact]
	public void Validate_FairnessKeyThatIsTooLong_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.FairnessKey), static options => options.FairnessKey = new string('k', 201));

	[Fact]
	public void Validate_FilterThatDoesNotParse_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.Filter), static options => options.Filter = "body.(");

	[Fact]
	public void Validate_KeyExpressionThatDoesNotParse_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.MessageKeyExpression), static options => options.MessageKeyExpression = "");

	[Fact]
	public void Validate_InstanceIdExpressionThatDoesNotParse_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.InstanceIdExpression), static options => options.InstanceIdExpression = "[");

	[Fact]
	public void Validate_ProjectionThatDoesNotParse_IsRefused()
		=> AssertRefused(nameof(WorkflowTriggerOptions.Input), static options => options.Input = "nope(");

	private static void AssertRefused(string setting, Action<WorkflowTriggerOptions> configure, string name = "orders")
		=> Assert.Contains(setting, Assert.Single(Failures(configure, name)), StringComparison.Ordinal);

	/// <summary>Validates one subscription the way the host does when it starts.</summary>
	private static IReadOnlyList<string> Failures(Action<WorkflowTriggerOptions> configure, string name = "orders")
	{
		ServiceCollection services = [];
		services.AddWorkflowTrigger(name, options =>
		{
			options.WorkflowName = "Orders";
			configure(options);
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		Exception? exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

		return exception is null ? [] : [.. Assert.IsType<OptionsValidationException>(exception).Failures];
	}
}
