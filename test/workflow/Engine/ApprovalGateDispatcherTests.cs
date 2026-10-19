// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowApprovalGateDispatcher"/> delivers a store's notices at least once and one claimant at a
/// time, and that <see cref="WorkflowServiceCollectionExtensions.AddWorkflowApprovalGate"/> runs it with the host.
/// </summary>
public sealed class ApprovalGateDispatcherTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	/// <summary>Short enough to be counted as no delay at all, so a retry is immediate.</summary>
	private static readonly TimeSpan _noRetryDelay = TimeSpan.FromMilliseconds(1);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatcher_DeliversTheOpeningBeforeTheCloseAndAcknowledgesBoth()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalStore store = new();
		WorkflowApprovalRequest approval = Open(store);
		await store.ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approval.ApprovalId,
				Result = new ApprovalResult(ApprovalDecision.Approve),
				Message = new WorkflowOutboundMessage { TargetInstanceId = approval.InstanceId, Payload = "decision" },
			},
			ct).ConfigureAwait(true);
		ConcurrentQueue<string> calls = new();
		TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateGate gate = new(
			(opened, _) =>
			{
				calls.Enqueue($"open {opened.ApprovalId}");
				return Task.CompletedTask;
			},
			(done, _) =>
			{
				calls.Enqueue($"close {done.Request.ApprovalId}");
				closed.TrySetResult();
				return Task.CompletedTask;
			});
		using WorkflowApprovalGateDispatcher dispatcher = new(store, gate);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await closed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, ct).ConfigureAwait(true);

		string[] expected = [$"open {approval.ApprovalId}", $"close {approval.ApprovalId}"];
		Assert.Equal(expected, calls);
		Assert.Null(await store.TryClaimApprovalNoticeAsync(TimeSpan.Zero, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatcher_RetriesAFailingOpeningAndNeverDropsTheNotice()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalStore store = new();
		Open(store);
		int attempts = 0;
		TaskCompletionSource delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateGate gate = new((_, _) =>
		{
			if (Interlocked.Increment(ref attempts) <= 3)
			{
				return Task.FromException(new InvalidOperationException("The gate is down."));
			}

			delivered.TrySetResult();
			return Task.CompletedTask;
		});
		using WorkflowApprovalGateDispatcher dispatcher = new(store, gate) { RetryDelayBase = _noRetryDelay };

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await delivered.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, ct).ConfigureAwait(true);

		Assert.Equal(4, attempts);
		Assert.Null(await store.TryClaimApprovalNoticeAsync(TimeSpan.Zero, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TwoDispatchers_NeverDeliverOneNoticeAtOnce()
	{
		const int APPROVAL_COUNT = 20;
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalStore store = new();
		for (int i = 0; i < APPROVAL_COUNT; i++)
		{
			Open(store);
		}

		ConcurrentDictionary<string, int> running = new(StringComparer.Ordinal);
		ConcurrentQueue<string> delivered = new();
		int overlaps = 0;
		TaskCompletionSource all = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateGate gate = new(async (approval, token) =>
		{
			if (running.AddOrUpdate(approval.ApprovalId, 1, static (_, count) => count + 1) > 1)
			{
				Interlocked.Increment(ref overlaps);
			}

			await Task.Delay(TimeSpan.FromMilliseconds(20), token).ConfigureAwait(true);
			running.AddOrUpdate(approval.ApprovalId, 0, static (_, count) => count - 1);
			delivered.Enqueue(approval.ApprovalId);
			if (delivered.Count == APPROVAL_COUNT)
			{
				all.TrySetResult();
			}
		});
		using WorkflowApprovalGateDispatcher first = new(store, gate);
		using WorkflowApprovalGateDispatcher second = new(store, gate);

		await first.StartAsync(ct).ConfigureAwait(true);
		await second.StartAsync(ct).ConfigureAwait(true);
		await all.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await first.StopAsync(forced: false, ct).ConfigureAwait(true);
		await second.StopAsync(forced: false, ct).ConfigureAwait(true);

		Assert.Equal(0, overlaps);
		Assert.Equal(APPROVAL_COUNT, delivered.Count);
		Assert.Equal(APPROVAL_COUNT, delivered.Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatcher_CancelsADeliveryAtTheEndOfItsLeaseAndDeliversAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalStore store = new() { NoticeLeaseDuration = TimeSpan.FromMilliseconds(200) };
		Open(store);
		int attempts = 0;
		TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource redelivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DelegateGate gate = new(async (_, token) =>
		{
			if (Interlocked.Increment(ref attempts) > 1)
			{
				redelivered.TrySetResult();
				return;
			}

			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(true);
			}
			catch (OperationCanceledException)
			{
				canceled.TrySetResult();
				throw;
			}
		});
		using WorkflowApprovalGateDispatcher dispatcher = new(store, gate) { RetryDelayBase = _noRetryDelay };

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await canceled.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await redelivered.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, ct).ConfigureAwait(true);

		Assert.True(attempts >= 2);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowApprovalGate_DeliversWhileTheHostRuns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		WorkflowApprovalRequest approval = Open(store.Approvals);
		InMemoryWorkflowApprovalGate gate = new();
		using IHost host = new HostBuilder()
			.ConfigureServices(services =>
			{
				services.AddSingleton<IWorkflowStore>(store);
				services.AddWorkflowApprovalGate(_ => gate);
			})
			.Build();

		await host.StartAsync(ct).ConfigureAwait(true);
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
		deadline.CancelAfter(_assertionTimeout);
		while (gate.OpenApprovals.Count == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token).ConfigureAwait(true);
		}

		await host.StopAsync(ct).ConfigureAwait(true);

		Assert.Equal(approval.ApprovalId, Assert.Single(gate.OpenApprovals).ApprovalId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowApprovalGate_OverAStoreWithoutTheFacet_FailsHostStartup()
	{
		using IHost host = new HostBuilder()
			.ConfigureServices(services =>
			{
				services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
				services.AddWorkflowApprovalGate(_ => new InMemoryWorkflowApprovalGate());
			})
			.Build();

		await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(0, 1, 2)]
	[InlineData(1, 0, 2)]
	[InlineData(1, 2, 1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowApprovalGate_WithUnusableOptions_Throws(int concurrency, int firstDelaySeconds, int longestDelaySeconds)
	{
		ServiceCollection services = new();

		Assert.Throws<ArgumentOutOfRangeException>(() => services.AddWorkflowApprovalGate(
			_ => new InMemoryWorkflowApprovalGate(),
			options =>
			{
				options.MaxConcurrentNotices = concurrency;
				options.RetryDelayBase = TimeSpan.FromSeconds(firstDelaySeconds);
				options.RetryDelayMax = TimeSpan.FromSeconds(longestDelaySeconds);
			}));
	}

	/// <summary>Opens an approval whose expiry is an hour away, which queues one notice and a timeout that is not yet due.</summary>
	private static WorkflowApprovalRequest Open(InMemoryWorkflowApprovalStore store)
	{
		DateTime requestedAt = DateTime.UtcNow;
		WorkflowApprovalRequest approval = new()
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Restart the core router",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt.AddHours(1),
		};

		store.ApplyCheckpoint(new WorkflowStoreCheckpoint
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = requestedAt,
			LockToken = "token",
			NewHistoryEvents = [],
			ConsumedMessageIds = [],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			Approvals = new WorkflowStoreApprovalChanges { Opened = [new WorkflowStoreApprovalOpening { Approval = approval, TimeoutMessage = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "timeout", AvailableAt = approval.ExpiresAt } }], Closed = [] },
		});

		return approval;
	}

	private sealed class DelegateGate(
		Func<WorkflowApprovalRequest, CancellationToken, Task> open,
		Func<WorkflowApproval, CancellationToken, Task>? close = null) : IWorkflowApprovalGate
	{
		public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default) => open(approval, cancellationToken);

		public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
			=> close?.Invoke(approval, cancellationToken) ?? Task.CompletedTask;
	}
}
