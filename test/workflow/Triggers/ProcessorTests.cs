// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Exceptions;

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The processor. The expectations come from the rules of the trigger contract: only a settled outcome is returned; an
/// unavailable store is waited for without limit; a message that keeps failing while the store answers is rejected after
/// its tries; and no new message is to be taken while one is held.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class ProcessorTests
{
	[Fact]
	public async Task Process_ForASettledMessage_ReturnsItAtOnce()
	{
		SkippingTimeProvider time = new();
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(time: time);

		WorkflowTriggerResult first = await host.ProcessAsync(TriggerTestHost.Message());
		WorkflowTriggerResult again = await host.ProcessAsync(TriggerTestHost.Message());
		WorkflowTriggerResult broken = await host.ProcessAsync(TriggerTestHost.Message("no json"));

		Assert.Equal(Accepted, first);
		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate), again);
		Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.INVALID_BODY), broken);
		Assert.Empty(time.Waits);
	}

	/// <summary>More refusals than there are tries, and the delays double from a second up to a minute.</summary>
	[Fact]
	public async Task Process_DuringALongOutage_RejectsNothing()
	{
		SkippingTimeProvider time = new();
		int creates = 0;
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options =>
			{
				options.Backoff.MaxDelay = TimeSpan.FromMinutes(1);
				options.Backoff.InitialDelay = TimeSpan.FromSeconds(1);
			},
			clientFault: (method, _) => IsCreate(method) && ++creates <= 25 ? new TransientWorkflowStoreException("Away.") : null,
			time: time);

		WorkflowTriggerResult result = await host.ProcessAsync(TriggerTestHost.Message());

		Assert.Equal(Accepted, result);
		Assert.Equal(26, creates);
		Assert.Equal(
			[1, 2, 4, 8, 16, 32, .. Enumerable.Repeat(60, 19)],
			time.Waits.Select(static wait => (int)wait.TotalSeconds));
	}

	[Fact]
	public async Task Process_ForAMessageThatAlwaysFails_RejectsItAfterItsTries_AndTakesTheNext()
	{
		SkippingTimeProvider time = new();
		string bad = TriggerTestHost.DerivedId("m-1");
		int tries = 0;
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			clientFault: (method, args) =>
			{
				if (!IsCreate(method) || args?[0] is not string id || id != bad)
				{
					return null;
				}

				tries++;
				return new InvalidOperationException("Broken.");
			},
			time: time);

		WorkflowTriggerResult first = await host.ProcessAsync(TriggerTestHost.Message());
		WorkflowTriggerResult next = await host.ProcessAsync(TriggerTestHost.Message(messageId: "m-2"));

		Assert.Equal(DispatchFailed, first);
		Assert.Equal(10, tries);
		Assert.Equal(9, time.Waits.Count);
		Assert.Equal(Accepted, next);
	}

	/// <summary>Every other dispatch finds the store away, which is no try: three failed ones need six dispatches.</summary>
	[Fact]
	public async Task Process_CountsOnlyAFailedDispatchAsATry()
	{
		SkippingTimeProvider time = new();
		int creates = 0;
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			static options => options.MaxDispatchAttempts = 3,
			clientFault: (method, _) => !IsCreate(method)
				? null
				: ++creates % 2 == 1 ? new TransientWorkflowStoreException("Away.") : new InvalidOperationException("Broken."),
			time: time);

		WorkflowTriggerResult result = await host.ProcessAsync(TriggerTestHost.Message());

		Assert.Equal(DispatchFailed, result);
		Assert.Equal(6, creates);
	}

	[Fact]
	public async Task Wait_WhileAMessageIsHeld_Blocks_UntilEveryOneIsSettled()
	{
		SkippingTimeProvider time = new() { Keeps = true };
		string first = TriggerTestHost.DerivedId("m-1");
		string second = TriggerTestHost.DerivedId("m-2");
		HashSet<string> away = [first, second];
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(
			clientFault: (method, args) => IsCreate(method) && args?[0] is string id && away.Contains(id)
				? new TransientWorkflowStoreException("Away.")
				: null,
			time: time);
		await host.Processor.WaitWhileHoldingAsync(TriggerTestHost.SUBSCRIPTION, host.Token);

		Task<WorkflowTriggerResult> one = host.ProcessAsync(TriggerTestHost.Message());
		Task<WorkflowTriggerResult> two = host.ProcessAsync(TriggerTestHost.Message(messageId: "m-2"));
		await time.WaitedAsync(2, host.Token);
		Task waiting = host.Processor.WaitWhileHoldingAsync(TriggerTestHost.SUBSCRIPTION, host.Token);
		Assert.False(waiting.IsCompleted);

		away.Remove(first);
		time.Fire();
		Assert.Equal(Accepted, await one);
		await time.WaitedAsync(3, host.Token);
		Assert.False(waiting.IsCompleted);

		away.Remove(second);
		time.Fire();
		Assert.Equal(Accepted, await two);
		await waiting.WaitAsync(host.Token);
	}

	[Fact]
	public async Task Wait_ForAnotherSubscription_DoesNotBlock()
	{
		SkippingTimeProvider time = new() { Keeps = true };
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(time: time);
		host.Faults.Create = new TransientWorkflowStoreException("Away.");
		Task<WorkflowTriggerResult> held = host.ProcessAsync(TriggerTestHost.Message());
		await time.WaitedAsync(1, host.Token);

		Task other = host.Processor.WaitWhileHoldingAsync("invoices", host.Token);

		Assert.True(other.IsCompletedSuccessfully);
		host.Faults.Create = null;
		time.Fire();
		Assert.Equal(Accepted, await held);
	}

	[Fact]
	public async Task Process_Cancelled_Throws_AndHoldsNothing()
	{
		SkippingTimeProvider time = new() { Keeps = true };
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(time: time);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(host.Token);
		host.Faults.Create = new TransientWorkflowStoreException("Away.");
		Task<WorkflowTriggerResult> held = host.Processor.ProcessAsync(TriggerTestHost.SUBSCRIPTION, TriggerTestHost.Message(), stop.Token);
		await time.WaitedAsync(1, host.Token);
		Task waiting = host.Processor.WaitWhileHoldingAsync(TriggerTestHost.SUBSCRIPTION, host.Token);

		await stop.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => held);
		await waiting.WaitAsync(host.Token);
		Assert.Empty(host.Metrics.Of("goldbull.workflow.triggers"));

		// The redelivery of the message, which was not acknowledged.
		host.Faults.Create = null;
		Assert.Equal(Accepted, await host.ProcessAsync(TriggerTestHost.Message()));
	}

	[Fact]
	public async Task Wait_Cancelled_Throws_AndTheMessageStaysHeld()
	{
		SkippingTimeProvider time = new() { Keeps = true };
		await using TriggerTestHost host = await TriggerTestHost.CreateAsync(time: time);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(host.Token);
		host.Faults.Create = new TransientWorkflowStoreException("Away.");
		Task<WorkflowTriggerResult> held = host.ProcessAsync(TriggerTestHost.Message());
		await time.WaitedAsync(1, host.Token);
		Task waiting = host.Processor.WaitWhileHoldingAsync(TriggerTestHost.SUBSCRIPTION, stop.Token);

		await stop.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		Assert.False(held.IsCompleted);
		host.Faults.Create = null;
		time.Fire();
		Assert.Equal(Accepted, await held);
	}

	private static WorkflowTriggerResult Accepted => new(WorkflowTriggerOutcome.Accepted);

	private static WorkflowTriggerResult DispatchFailed => new(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.DISPATCH_FAILED);

	private static bool IsCreate(MethodInfo method) => method.Name == nameof(IWorkflowClient.StartWorkflowAsync);
}
