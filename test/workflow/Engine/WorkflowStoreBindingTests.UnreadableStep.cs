// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBindingTests
{
	private const string UNKNOWN_EVENT = """{"event":{"eventType":"FromAFutureVersion","name":"Charge","eventId":7},"orchestrationInstance":{"instanceId":"inst-1","executionId":"exec-1"}}""";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchStepAsync_UnreadableBelowTheDeliveryLimit_IsAbandonedAndRethrown()
	{
		FakeStore store = new() { StepClaim = UnreadableStep(UNKNOWN_EVENT, dequeueCount: 9) };
		WorkflowStoreBinding binding = NewBinding(store);

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchStepAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(("m-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(9)), store.LastStepAbandonWithDelay);
		Assert.Empty(store.Completions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchStepAsync_UnreadableAtTheDeliveryLimit_FailsTheStepOfTheClaim()
	{
		using Meter meter = new("WorkflowStoreBindingTests.UnreadableStep", "V1");
		using PoisonedCounter poisoned = new(meter);
		FakeStore store = new() { StepClaim = UnreadableStep(UNKNOWN_EVENT, dequeueCount: 10) };
		WorkflowStoreBinding binding = new(store) { Meter = meter };

		StepWorkItem? item = await binding.FetchStepAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(item);
		StepCompletion completion = Assert.Single(store.Completions);
		Assert.Equal(("m-1", "tok-1", "inst-1"), (completion.MessageId, completion.LockToken, completion.Response.TargetInstanceId));
		WorkflowMessage response = (WorkflowMessage)_serializer.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!;
		Assert.Equal("exec-1", response.Instance.ExecutionId);
		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response.Event);
		Assert.Equal(7, failed.TaskScheduledId);
		Assert.True(failed.FailureDetails!.IsNonRetriable);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, failed.FailureDetails.ErrorType);
		Assert.Equal(1, poisoned.Total);
		Assert.Null(store.LastStepAbandonWithDelay);
	}

	[Theory]
	[InlineData("not valid json")]
	[InlineData("[1]")]
	[InlineData("""{"event":{"eventType":"FromAFutureVersion"}}""")]
	[InlineData("""{"event":{"eventId":"seven"}}""")]
	[InlineData("""{"event":{"eventId":-1}}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchStepAsync_WithNoStepToAnswerAtTheDeliveryLimit_IsHeldBackForTheLongestDelay(string payload)
	{
		using Meter meter = new("WorkflowStoreBindingTests.UnaddressableStep", "V1");
		using PoisonedCounter poisoned = new(meter);
		FakeStore store = new() { StepClaim = UnreadableStep(payload, dequeueCount: 10) };
		WorkflowStoreBinding binding = new(store) { Meter = meter, RetryDelayMax = TimeSpan.FromMinutes(7) };

		StepWorkItem? item = await binding.FetchStepAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(item);
		Assert.Equal(("m-1", "tok-1", TimeSpan.FromMinutes(7)), store.LastStepAbandonWithDelay);
		Assert.Empty(store.Completions);
		Assert.Equal(1, poisoned.Total);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchStepAsync_UnreadableWithoutADeliveryLimit_IsAlwaysAbandoned()
	{
		FakeStore store = new() { StepClaim = UnreadableStep(UNKNOWN_EVENT, dequeueCount: 1000) };
		WorkflowStoreBinding binding = new(store) { MaxDeliveryAttempts = 0 };

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchStepAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.NotNull(store.LastStepAbandonWithDelay);
		Assert.Empty(store.Completions);
	}

	private static StepClaim UnreadableStep(string payload, int dequeueCount) => new()
	{
		MessageId = "m-1",
		InstanceId = "inst-1",
		ExecutionId = "exec-1",
		LockToken = "tok-1",
		LockedUntil = _now.AddMinutes(1),
		DequeueCount = dequeueCount,
		Payload = payload,
	};

	/// <summary>Adds up the poisoned work items of one meter.</summary>
	private sealed class PoisonedCounter : IDisposable
	{
		private readonly MeterListener _listener = new();

		public PoisonedCounter(Meter meter)
		{
			_listener.InstrumentPublished = (instrument, listener) =>
			{
				if (instrument.Meter == meter && instrument.Name.Contains("poisoned", StringComparison.Ordinal))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			};
			_listener.SetMeasurementEventCallback<long>((_, value, _, _) => Total += value);
			_listener.Start();
		}

		public long Total { get; private set; }

		public void Dispose() => _listener.Dispose();
	}
}
