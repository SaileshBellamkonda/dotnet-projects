// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves the entity-signalling surface a workflow reaches for: addressing, and durable delay.
/// </summary>
/// <remarks>
/// These compose the engine's plain event-sending primitive rather than adding one, which is why they live on the
/// hosting layer. The composition is the whole content: get the address wrong and the signal lands somewhere
/// else; drop the delivery time and a scheduled reminder fires immediately.
/// </remarks>
public sealed class WorkflowEntityExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SignalEntity_AddressesTheEntityByNameAndKey()
	{
		RecordingContext context = new();

		context.SignalEntity("counter", "abc", "add", 5);

		(string instanceId, string eventName, object? data, DateTime? deliverAt) = Assert.Single(context.Sent);
		Assert.Equal("@counter@abc", instanceId);
		Assert.Equal("add", eventName);
		Assert.Equal(5, data);
		Assert.Null(deliverAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SignalEntity_KeyContainingTheSeparator_IsCarriedVerbatim()
	{
		RecordingContext context = new();

		context.SignalEntity("counter", "tenant@42", "add", null);

		(string instanceId, _, _, _) = Assert.Single(context.Sent);
		Assert.Equal("@counter@tenant@42", instanceId);
		Assert.True(EntityInstanceId.TryParse(instanceId, out string? name, out string? key));
		Assert.Equal("counter", name);
		Assert.Equal("tenant@42", key);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SignalEntity_NameContainingTheSeparator_Throws()
	{
		// It would compose an address that parses back as a different entity — the signal would land on one nobody
		// meant to address, which is worse than a rejected call.
		RecordingContext context = new();

		Assert.Throws<ArgumentException>(() => context.SignalEntity("a@b", "key", "add", null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SignalEntityAt_CarriesTheDeliveryTime()
	{
		RecordingContext context = new();
		DateTime deliverAt = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

		context.SignalEntityAt("reminder", "abc", "fire", deliverAt, null);

		(_, _, _, DateTime? recorded) = Assert.Single(context.Sent);
		Assert.Equal(deliverAt, recorded);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SignalEntity_BlankOperationName_Throws(string operationName)
	{
		RecordingContext context = new();

		Assert.Throws<ArgumentException>(() => context.SignalEntity("counter", "abc", operationName, null));
	}

	/// <summary>A run context that records what was sent and does nothing else.</summary>
	private sealed class RecordingContext : WorkflowRunContext
	{
		public List<(string InstanceId, string EventName, object? Data, DateTime? DeliverAt)> Sent { get; } = [];

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "i-1", ExecutionId = "e-1" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null)
			=> Sent.Add((instanceId, eventName, eventData, deliverAt));

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => throw new NotSupportedException();
	}
}
