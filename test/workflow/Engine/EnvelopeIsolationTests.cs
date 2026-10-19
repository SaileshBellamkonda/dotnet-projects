// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the engine's own history events and message envelopes are a fixed wire format that no
/// <see cref="IPayloadSerializer"/> can touch, and that <see cref="WorkflowClient"/> hands a caller's
/// <see cref="PreSerializedPayload"/> to the store byte for byte whatever serializer it was built with.
/// </summary>
/// <remarks>
/// <para>
/// The serializer used throughout is a <see cref="RecordingPayloadSerializer"/> told to throw on a
/// <see cref="WorkflowEvent"/> or a <see cref="WorkflowMessage"/>. A client or binding that still routed an envelope
/// through the injected serializer would fail the call outright, which is the point: a serializer that wrote some
/// other text format for payloads must not be able to make a message undeliverable or a history unreadable.
/// </para>
/// <para>
/// The worker side of the same guarantee — every claim of a real <see cref="WorkflowWorker"/> run checkpointing with the
/// hostile serializer registered — is covered by <see cref="PayloadSerializerInjectionTests"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EnvelopeIsolationTests
{
	[Fact]
	public async Task StartWorkflowAsync_SerializesTheUserInputWithTheInjectedSerializer_AndTheEnvelopeWithoutIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.StartWorkflowAsync("Payroll", null, new PayrollInput(10), ct).ConfigureAwait(true);

		ExecutionStartedRecord started = StartedFrom(store.Created.Single());
		Assert.Equal("""{"amount":10}""", started.Input);
		Assert.Equal(1, serializer.SerializeCount(typeof(PayrollInput)));
		Assert.Single(serializer.Calls);
	}

	[Fact]
	public async Task EventInput_IsSerializedWithTheInjectedSerializer_AndTheEnvelopeWithoutIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.RaiseEventAsync("inst-1", "Approved", new PayrollInput(7), ct).ConfigureAwait(true);

		EventRaisedRecord raised = Assert.IsType<EventRaisedRecord>(EnvelopeFrom(store.Sent.Single()).Event);
		Assert.Equal("Approved", raised.Name);
		Assert.Equal("""{"amount":7}""", raised.Input);
		Assert.Equal(1, serializer.SerializeCount(typeof(PayrollInput)));
		Assert.Single(serializer.Calls);
	}

	[Fact]
	public async Task ControlMessages_NeverReachTheInjectedSerializer_AndTheTerminateReasonStaysRaw()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = RecordingPayloadSerializer.RejectingEnvelopes();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.TerminateAsync("inst-1", "operator request", ct).ConfigureAwait(true);
		await client.SuspendAsync("inst-1", "maintenance", ct).ConfigureAwait(true);
		await client.ResumeAsync("inst-1", "maintenance over", ct).ConfigureAwait(true);

		List<WorkflowMessage> envelopes = [.. store.Sent.Select(EnvelopeFrom)];
		Assert.Equal(3, envelopes.Count);
		Assert.Equal("operator request", Assert.IsType<ExecutionTerminatedRecord>(envelopes[0].Event).Input);
		Assert.Empty(serializer.Calls);
	}

	[Fact]
	public async Task StartWorkflowAsync_APreSerializedPayload_IsStoredAsTheCallersExactText()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Deliberately not what any serializer would write: odd spacing, an escaped character and a nested array.
		const string rawJson = "{ \"n\":1,  \"s\":\"a\\u0041\", \"list\": [1, 2] }";
		RecordingPayloadSerializer serializer = new();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.StartWorkflowAsync("Payroll", null, new PreSerializedPayload(rawJson), ct).ConfigureAwait(true);

		Assert.Equal(rawJson, StartedFrom(store.Created.Single()).Input);
		Assert.Empty(serializer.Calls);
	}

	[Fact]
	public async Task StartWorkflowAsync_AnEmptyPreSerializedPayload_StoresNoInput()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingPayloadSerializer serializer = new();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.StartWorkflowAsync("Payroll", null, new PreSerializedPayload(null), ct).ConfigureAwait(true);

		Assert.Null(StartedFrom(store.Created.Single()).Input);
		Assert.Empty(serializer.Calls);
	}

	[Fact]
	public async Task EventInput_APreSerializedPayload_IsStoredAsTheCallersExactText()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		const string rawJson = "[ 1,2 , 3]";
		RecordingPayloadSerializer serializer = new();
		ScriptedWorkflowStore store = new();
		WorkflowClient client = new(store, serializer);

		await client.RaiseEventAsync("inst-1", "Approved", new PreSerializedPayload(rawJson), ct).ConfigureAwait(true);

		Assert.Equal(rawJson, Assert.IsType<EventRaisedRecord>(EnvelopeFrom(store.Sent.Single()).Event).Input);
		Assert.Empty(serializer.Calls);
	}

	[Fact]
	public void WorkflowStoreBinding_OffersNoSerializerSetting()
	{
		// The binding writes and reads history events and envelopes. If it ever regained an injectable serializer, a
		// host's payload format could leak into storage, so the absence of the setting is itself the contract.
		Assert.Null(typeof(WorkflowStoreBinding).GetProperty("PayloadSerializer"));
		Assert.DoesNotContain(
			typeof(WorkflowStoreBinding).GetProperties(),
			property => typeof(IPayloadSerializer).IsAssignableFrom(property.PropertyType));
	}

	private static ExecutionStartedRecord StartedFrom(CreateWorkflowRequest request)
		=> Assert.IsType<ExecutionStartedRecord>(((WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(request.StartMessagePayload, typeof(WorkflowMessage))!).Event);

	private static WorkflowMessage EnvelopeFrom(WorkflowOutboundMessage message)
		=> (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(message.Payload, typeof(WorkflowMessage))!;

	private sealed record PayrollInput(int Amount);
}
