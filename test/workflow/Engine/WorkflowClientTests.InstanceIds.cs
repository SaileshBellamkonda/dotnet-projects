// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClientTests
{
	[Theory]
	[InlineData("a/b", false)]
	[InlineData("a.b", false)]
	[InlineData("a b", false)]
	[InlineData("a\tb", false)]
	[InlineData("a/b", true)]
	[InlineData("a.b", true)]
	[InlineData("a b", true)]
	[InlineData("a\tb", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdOutsideTheRule_IsRefusedAndCreatesNothing(string instanceId, bool withOptions)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => withOptions
				? client.StartWorkflowAsync(instanceId, "Payroll", null, null, new StartWorkflowOptions(), ct)
				: client.StartWorkflowAsync(instanceId, "Payroll", null, null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Created);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdOf256Characters_IsRefusedAndCreatesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.StartWorkflowAsync(new string('a', 256), "Payroll", null, null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Created);

		await client.StartWorkflowAsync(new string('a', 255), "Payroll", null, null, ct).ConfigureAwait(true);
		Assert.Single(store.Created);
	}

	[Theory]
	[InlineData("order:1_a-b@c")]
	[InlineData("Заказ")]
	[InlineData("@counter@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_AnInstanceIdInsideTheRule_Starts(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		WorkflowInstanceId started = await client.StartWorkflowAsync(instanceId, "Payroll", null, null, ct).ConfigureAwait(true);

		Assert.Equal(instanceId, started.InstanceId);
		Assert.Equal(instanceId, Assert.Single(store.Created).InstanceId);
	}

	[Theory]
	[InlineData("a/b")]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a\tb")]
	[InlineData("@counter@a/b")]
	[InlineData("@counter@a.b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdOutsideTheRule_IsRefusedAndSendsNothing(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.RaiseEventAsync(instanceId, "Approved", null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdOf256Characters_IsRefusedAndSendsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.RaiseEventAsync(new string('a', 256), "Approved", null, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Theory]
	[InlineData("order:1_a-b@c")]
	[InlineData("@counter@order:1_a-b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_AnInstanceIdInsideTheRule_IsSent(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.RaiseEventAsync(instanceId, "Approved", null, ct).ConfigureAwait(true);

		Assert.Equal(instanceId, Assert.Single(Assert.Single(store.Sent)).TargetInstanceId);
	}

	[Theory]
	[InlineData("@counter@a/b")]
	[InlineData("@counter@a.b")]
	[InlineData("@counter@a b")]
	[InlineData("@counter@a\tb")]
	[InlineData("@a.b@k")]
	[InlineData("@counter@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdOutsideTheRule_IsRefusedNamingTheIdAndSendsNothing(string instanceId)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync(instanceId, "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdOf256Characters_IsRefusedAndSendsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync($"@counter@{new string('k', 248)}", "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_AnIdInsideTheRule_IsSent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.SignalEntityAsync("@counter@order:1_a-b@c", "add", 1, cancellationToken: ct).ConfigureAwait(true);

		Assert.Equal("@counter@order:1_a-b@c", Assert.Single(Assert.Single(store.Sent)).TargetInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OperationsOnAnExistingInstance_TakeAnyIdSoOneThatPredatesTheRuleStaysReachable()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.TerminateAsync("a/b", "r", ct).ConfigureAwait(true);
		await client.SuspendAsync("a.b", "r", ct).ConfigureAwait(true);
		await client.ResumeAsync("a b", "r", ct).ConfigureAwait(true);
		_ = await client.GetStateAsync("a/b", cancellationToken: ct).ConfigureAwait(true);

		Assert.Equal(3, store.Sent.Count);
	}
}
