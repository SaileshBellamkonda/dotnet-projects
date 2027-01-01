// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests weighted order where it depends on the clock, which the conformance kit cannot move.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreFairnessTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreFairnessTests() => _store = new InMemoryWorkflowStore(new() { HubName = "fairness" }, timeProvider: _clock);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	// Steps that were not due yet rejoin at the clock of the ready steps when they come due, one stride apart. Had they
	// kept the tags they got when they were scheduled, both would start ahead of the backlog; had both taken the same tag,
	// their key would have two turns in a row.
	[Fact]
	public async Task TryClaimStepAsync_ADelayedStepComingDue_SavedNoCredit()
	{
		await _store.SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = true }, cancellationToken: TestContext.Current.CancellationToken);
		await ScheduleAsync("a", 2, TimeSpan.FromSeconds(1));
		await ScheduleAsync("b", 10);
		List<string> served = [];
		for (int index = 0; index < 5; index++)
		{
			served.Add(await ServeAsync());
		}

		_clock.Advance(TimeSpan.FromSeconds(1));
		served.Add(await ServeAsync());
		await ScheduleAsync("c", 1);
		for (int index = 0; index < 4; index++)
		{
			served.Add(await ServeAsync());
		}

		// a takes turns with b, and c starts after the step of b that stands at the same tag and was scheduled before it.
		Assert.Equal(["b", "b", "b", "b", "b", "a", "b", "a", "b", "c"], served);
	}

	// One instance and one checkpoint for a key; every payload is the key, and the response goes to an inbox nobody reads.
	private async Task ScheduleAsync(string key, int count, TimeSpan delay = default)
	{
		await _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = key,
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Fairness",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal(key, claim.InstanceId);
		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = key,
			ExecutionId = "first",
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [.. Enumerable.Range(0, count).Select(_ => new WorkflowOutboundMessage
			{
				TargetInstanceId = key,
				Payload = key,
				FairnessKey = key,
				AvailableAt = delay == default ? null : _clock.Now + delay,
			})],
			State = null,
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task<string> ServeAsync()
	{
		StepClaim claim = Assert.IsType<StepClaim>(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await _store.CompleteStepAsync(new StepCompletion
		{
			MessageId = claim.MessageId,
			LockToken = claim.LockToken,
			Response = new WorkflowOutboundMessage { TargetInstanceId = "nobody", Payload = "{}" },
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return claim.Payload;
	}
}
