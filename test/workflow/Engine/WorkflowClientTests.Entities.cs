// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClientTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_CarriesTheBootstrapThatCreatesTheEntity()
	{
		// Without the bootstrap a store drops a signal to an entity it has no row for, so the first signal from
		// outside a workflow would be accepted and then silently lost.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "tenant@1");

		await client.SignalEntityAsync(entityId, "add", 5, cancellationToken: ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(entityId, sent.TargetInstanceId);
		Assert.Null(sent.AvailableAt);
		Assert.NotNull(sent.TargetInstanceBootstrap);
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.Equal(string.Empty, sent.TargetInstanceBootstrap.Version);
		Assert.False(string.IsNullOrEmpty(sent.TargetInstanceBootstrap.ExecutionId));

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		EventRaisedRecord signal = Assert.IsType<EventRaisedRecord>(message.Event);

		Assert.Equal(entityId, message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("add", signal.Name);
		Assert.Equal("5", signal.Input);
		Assert.Null(signal.DeliverAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_WithADeliveryTime_HoldsTheMessageUntilThen()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		DateTime deliverAt = new(2027, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);

		await client.SignalEntityAsync(EntityInstanceId.Format("counter", "k"), "add", 1, deliverAt, ct).ConfigureAwait(true);

		// Unspecified is read as UTC, because the store's timestamp column accepts nothing else.
		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(DateTime.SpecifyKind(deliverAt, DateTimeKind.Utc), sent.AvailableAt);
		Assert.Equal(DateTimeKind.Utc, sent.AvailableAt!.Value.Kind);

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		Assert.Equal(sent.AvailableAt, Assert.IsType<EventRaisedRecord>(message.Event).DeliverAt);
	}

	[Theory]
	[InlineData("inst-1")]
	[InlineData("@counter")]
	[InlineData("@@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SignalEntityAsync_ToSomethingThatIsNotAnEntity_IsRefusedAndSendsNothing(string instanceId)
	{
		// A message to a workflow id nobody has created would wait in the store for a later instance of that id.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await Assert.ThrowsAsync<ArgumentException>(
			() => client.SignalEntityAsync(instanceId, "add", 1, cancellationToken: ct)).ConfigureAwait(true);

		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAnEntity_CarriesTheBootstrapThatCreatesIt()
	{
		// A signal is how an entity is born: there is no separate create call. A store drops a message addressed to an
		// entity it has no row for unless the message says how to create one, so without this the first event raised
		// at an entity from outside a workflow is accepted and then silently lost.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "k");

		await client.RaiseEventAsync(entityId, "add", 1, ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Sent));
		Assert.Equal(entityId, sent.TargetInstanceId);
		Assert.NotNull(sent.TargetInstanceBootstrap);
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.Equal(string.Empty, sent.TargetInstanceBootstrap.Version);
		Assert.False(string.IsNullOrEmpty(sent.TargetInstanceBootstrap.ExecutionId));

		WorkflowMessage message = (WorkflowMessage)_serializer.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		EventRaisedRecord raised = Assert.IsType<EventRaisedRecord>(message.Event);

		Assert.Equal(entityId, message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
		Assert.Equal("add", raised.Name);
		Assert.Equal("1", raised.Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAWorkflow_CarriesNoBootstrap()
	{
		// Only an entity is created by a message. A workflow is started deliberately, so an event raised at an id nobody
		// started must stay what it is, a message to an instance that does not exist, rather than conjure one.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		await client.RaiseEventAsync("inst-1", "go", null, ct).ConfigureAwait(true);

		Assert.Null(Assert.Single(Assert.Single(store.Sent)).TargetInstanceBootstrap);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEventAsync_ToAnIdWithNoEntityName_IsRefusedAndSendsNothing()
	{
		// "@@k" is an entity id to the schema but names no registration, so nothing could run under it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => client.RaiseEventAsync("@@k", "add", 1, ct)).ConfigureAwait(true);

		Assert.Equal("instanceId", exception.ParamName);
		Assert.Empty(store.Sent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ControlOperations_ToAnEntity_CarryNoBootstrap()
	{
		// Only a signal creates an entity. Terminating, suspending, resuming, rewinding or releasing the lock of one that
		// does not exist must not bring it into being.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowClient client = new(store);
		string entityId = EntityInstanceId.Format("counter", "k");

		await client.TerminateAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.SuspendAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.ResumeAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.RewindAsync(entityId, "reason", ct).ConfigureAwait(true);
		await client.ForceReleaseEntityLockAsync(entityId, "@caller@1", "reason", ct).ConfigureAwait(true);

		Assert.Equal(5, store.Sent.Count);
		Assert.All(store.Sent, batch => Assert.Null(Assert.Single(batch).TargetInstanceBootstrap));
	}
}
