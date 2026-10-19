// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="InlineTaskScheduler"/> runs every task synchronously, inline, on the calling thread — the
/// scheduling primitive <see cref="WorkflowReplayExecutor"/>'s custom <see cref="SynchronizationContext"/> depends
/// on for deterministic, single-threaded replay.
/// </summary>
public sealed class InlineTaskSchedulerTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MaximumConcurrencyLevel_IsOne()
	{
		InlineTaskScheduler scheduler = new();

		Assert.Equal(1, scheduler.MaximumConcurrencyLevel);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetScheduledTasks_IsAlwaysEmpty()
	{
		InlineTaskScheduler scheduler = new();

		// InternalGetScheduledTasks is the only way to reach the protected GetScheduledTasks() from a test.
		IEnumerable<Task> scheduledTasks = InternalGetScheduledTasks(scheduler);

		Assert.Empty(scheduledTasks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartNew_RunsSynchronouslyOnTheCallingThread()
	{
		InlineTaskScheduler scheduler = new();
		int callingThreadId = Environment.CurrentManagedThreadId;
		int? observedThreadId = null;

		Task task = Task.Factory.StartNew(
			() => observedThreadId = Environment.CurrentManagedThreadId,
			CancellationToken.None,
			TaskCreationOptions.None,
			scheduler);

		// A task queued on a scheduler whose QueueTask executes inline must already be complete the instant
		// StartNew returns — no thread hop, no pending continuation.
		Assert.True(task.IsCompletedSuccessfully);
		Assert.Equal(callingThreadId, observedThreadId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RunSynchronously_ExecutesTheTaskInlineOnTheCallingThread()
	{
		// Mirrors how the executor's private SynchronizationContext.Send implementation actually drives the
		// scheduler (a task that RunSynchronously against it, rather than one queued via StartNew), which is the
		// code path that exercises TryExecuteTaskInline for real, correctly associated with this scheduler.
		InlineTaskScheduler scheduler = new();
		int callingThreadId = Environment.CurrentManagedThreadId;
		int? observedThreadId = null;
		Task task = new(() => observedThreadId = Environment.CurrentManagedThreadId);

		task.RunSynchronously(scheduler);

		Assert.True(task.IsCompletedSuccessfully);
		Assert.Equal(callingThreadId, observedThreadId);
	}

	private static IEnumerable<Task> InternalGetScheduledTasks(TaskScheduler scheduler)
	{
		System.Reflection.MethodInfo method = typeof(TaskScheduler).GetMethod(
			"GetScheduledTasks",
			System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

		return (IEnumerable<Task>)method.Invoke(scheduler, null)!;
	}
}
