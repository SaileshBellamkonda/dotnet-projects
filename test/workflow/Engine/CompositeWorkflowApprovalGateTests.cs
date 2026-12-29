// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Holds <see cref="CompositeWorkflowApprovalGate"/> to the gate conformance suite, over two in-memory gates, and tests
/// what it does when one of its gates fails. The dispatcher acknowledges a notice only when the call returns, so a failure
/// that the composite swallowed would lose that gate's delivery for good.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit discovers only public test classes.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CompositeWorkflowApprovalGateTests : WorkflowApprovalGateConformanceTests
{
	private readonly InMemoryWorkflowApprovalGate[] _inner = [new(), new()];

	/// <inheritdoc/>
	protected override Task<IWorkflowApprovalGate> CreateGateAsync(CancellationToken cancellationToken)
		=> Task.FromResult<IWorkflowApprovalGate>(new CompositeWorkflowApprovalGate(_inner));

	/// <inheritdoc/>
	protected override Task<int> CountOpenAsync(IWorkflowApprovalGate gate, string approvalId, CancellationToken cancellationToken)
	{
		int[] counts = [.. _inner.Select(inner => inner.OpenApprovals.Count(approval => string.Equals(approval.ApprovalId, approvalId, StringComparison.Ordinal)))];

		// Gates that disagree give a count that no conformance case accepts.
		return Task.FromResult(counts.Distinct().Count() == 1 ? counts[0] : -1);
	}

	/// <summary>Verifies that a failing opening reaches every other gate and then fails the delivery.</summary>
	/// <param name="failsAt">The position of the failing gate.</param>
	/// <param name="synchronously">Whether the gate throws before it returns a task.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, false)]
	[InlineData(2, false)]
	[InlineData(0, true)]
	[InlineData(2, true)]
	public async Task OpenAsync_OneGateFails_CallsTheOthersAndThrowsItsFailure(int failsAt, bool synchronously)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InvalidOperationException failure = new("gate down");
		InMemoryWorkflowApprovalGate[] healthy = [new(), new()];
		List<IWorkflowApprovalGate> gates = [.. healthy];
		gates.Insert(failsAt, new StubGate(_ => synchronously ? throw failure : Task.FromException(failure)));
		CompositeWorkflowApprovalGate composite = new(gates);
		WorkflowApprovalRequest approval = Request();

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => composite.OpenAsync(approval, ct));

		Assert.Same(failure, thrown);
		Assert.All(healthy, gate => Assert.Single(gate.OpenApprovals));
	}

	/// <summary>Verifies that a failing close reaches every other gate and then fails the delivery.</summary>
	[Fact]
	public async Task CloseAsync_OneGateFails_CallsTheOthersAndThrowsItsFailure()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InvalidOperationException failure = new("gate down");
		InMemoryWorkflowApprovalGate healthy = new();
		WorkflowApprovalRequest approval = Request();
		await healthy.OpenAsync(approval, ct);
		CompositeWorkflowApprovalGate composite = new([new StubGate(_ => Task.FromException(failure)), healthy]);

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => composite.CloseAsync(Closed(approval), ct));

		Assert.Same(failure, thrown);
		Assert.Empty(healthy.OpenApprovals);
	}

	/// <summary>Verifies that no failure is left out when several gates fail.</summary>
	[Fact]
	public async Task OpenAsync_SeveralGatesFail_ThrowsAllFailures()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InvalidOperationException first = new("first down");
		IOException second = new("second down");
		CompositeWorkflowApprovalGate composite = new([new StubGate(_ => Task.FromException(first)), new StubGate(_ => Task.FromException(second))]);

		AggregateException thrown = await Assert.ThrowsAsync<AggregateException>(() => composite.OpenAsync(Request(), ct));

		Assert.Equal([first, second], thrown.InnerExceptions);
	}

	/// <summary>Verifies that the failure is thrown only after the slower gates have finished, so they are not cut off.</summary>
	[Fact]
	public async Task OpenAsync_FailureBesideASlowGate_WaitsForTheSlowGate()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource slow = new();
		CompositeWorkflowApprovalGate composite = new([new StubGate(_ => Task.FromException(new InvalidOperationException("gate down"))), new StubGate(_ => slow.Task)]);

		Task delivery = composite.OpenAsync(Request(), ct);
		Assert.False(delivery.IsCompleted);
		slow.SetResult();

		await Assert.ThrowsAsync<InvalidOperationException>(() => delivery);
	}

	/// <summary>Verifies that the delivery made again after a failure completes and shows nothing twice.</summary>
	[Fact]
	public async Task OpenAsync_DeliveredAgainAfterAFailure_Completes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		int calls = 0;
		InMemoryWorkflowApprovalGate healthy = new();
		StubGate flaky = new(_ => ++calls == 1 ? Task.FromException(new IOException("down once")) : Task.CompletedTask);
		CompositeWorkflowApprovalGate composite = new([healthy, flaky]);
		WorkflowApprovalRequest approval = Request();

		await Assert.ThrowsAsync<IOException>(() => composite.OpenAsync(approval, ct));
		await composite.OpenAsync(approval, ct);

		Assert.Equal(2, calls);
		Assert.Single(healthy.OpenApprovals);
	}

	/// <summary>Verifies that every gate gets the token of the delivery and that its cancellation reaches the caller.</summary>
	[Fact]
	public async Task OpenAsync_Canceled_PassesTheCancellationThrough()
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		List<CancellationToken> seen = [];
		StubGate waiting = new(token =>
		{
			seen.Add(token);
			return Task.Delay(Timeout.InfiniteTimeSpan, token);
		});
		CompositeWorkflowApprovalGate composite = new([waiting, waiting]);

		Task delivery = composite.OpenAsync(Request(), source.Token);
		await source.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => delivery);
		Assert.Equal([source.Token, source.Token], seen);
	}

	/// <summary>Verifies that a canceled delivery is reported as canceled even when a gate also failed.</summary>
	[Fact]
	public async Task CloseAsync_CanceledBesideAFailure_ThrowsTheCancellation()
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		CompositeWorkflowApprovalGate composite = new([
			new StubGate(_ => Task.FromException(new InvalidOperationException("gate down"))),
			new StubGate(token => Task.Delay(Timeout.InfiniteTimeSpan, token)),
		]);

		Task delivery = composite.CloseAsync(Closed(Request()), source.Token);
		await source.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => delivery);
	}

	/// <summary>Verifies that a gate that gave up by itself, for example at a time limit, still fails the delivery.</summary>
	[Fact]
	public async Task OpenAsync_GateCanceledByItself_FailsTheDelivery()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalGate healthy = new();
		CompositeWorkflowApprovalGate composite = new([new StubGate(_ => Task.FromCanceled(new CancellationToken(canceled: true))), healthy]);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => composite.OpenAsync(Request(), ct));

		Assert.Single(healthy.OpenApprovals);
	}

	/// <summary>Verifies that a change to the given list does not change the composite.</summary>
	[Fact]
	public async Task Constructor_ListChangedLater_KeepsItsGates()
	{
		InMemoryWorkflowApprovalGate gate = new();
		List<IWorkflowApprovalGate> gates = [gate];
		CompositeWorkflowApprovalGate composite = new(gates);

		gates.Clear();
		await composite.OpenAsync(Request(), TestContext.Current.CancellationToken);

		Assert.Single(gate.OpenApprovals);
	}

	/// <summary>Verifies that a composite that would acknowledge notices without showing them cannot be made.</summary>
	[Fact]
	public void Constructor_NoGateOrAMissingGate_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => new CompositeWorkflowApprovalGate(null!));
		Assert.Throws<ArgumentException>(() => new CompositeWorkflowApprovalGate([]));
		Assert.Throws<ArgumentException>(() => new CompositeWorkflowApprovalGate([new InMemoryWorkflowApprovalGate(), null!]));
	}

	/// <summary>Verifies that a missing approval is refused.</summary>
	[Fact]
	public async Task Members_MissingApproval_Throw()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CompositeWorkflowApprovalGate composite = new(_inner);

		await Assert.ThrowsAsync<ArgumentNullException>(() => composite.OpenAsync(null!, ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => composite.CloseAsync(null!, ct));
	}

	private static WorkflowApprovalRequest Request()
	{
		DateTime requestedAt = DateTime.UtcNow;
		return new WorkflowApprovalRequest
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = "instance",
			ExecutionId = "execution",
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Composite gate approval",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt.AddHours(1),
		};
	}

	private static WorkflowApproval Closed(WorkflowApprovalRequest approval)
		=> new() { Request = approval, Status = WorkflowApprovalStatus.Closed, CompletedAt = DateTime.UtcNow };

	private sealed class StubGate(Func<CancellationToken, Task> call) : IWorkflowApprovalGate
	{
		public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default) => call(cancellationToken);

		public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default) => call(cancellationToken);
	}
}
