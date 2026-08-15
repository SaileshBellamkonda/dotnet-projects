// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Delivers a store's approval notices to an <see cref="IWorkflowApprovalGate"/>.
/// </summary>
/// <remarks>
/// Claims a notice, calls <see cref="IWorkflowApprovalGate.OpenAsync"/> or <see cref="IWorkflowApprovalGate.CloseAsync"/>,
/// and acknowledges the notice once the call returns. The closing call carries the approval's final status, so an
/// approval the engine timed out is told to the gate as <see cref="WorkflowApprovalStatus.TimedOut"/>. Delivery is
/// <strong>at least once</strong>, so a gate must be idempotent for an approval id. A delivery that fails is abandoned
/// and made again after a delay that doubles from <see cref="RetryDelayBase"/> up to <see cref="RetryDelayMax"/>; a
/// notice is never given up on. A delivery still running when its lease ends is canceled, so that it does not overlap
/// whoever claims the notice next.
/// <para>
/// Any number of dispatchers, in any number of processes, may serve one store: the store leases each notice to one at
/// a time.
/// </para>
/// <para>
/// The store's lifetime is the host's, not this dispatcher's: it neither provisions, starts nor stops it.
/// </para>
/// </remarks>
public sealed class WorkflowApprovalGateDispatcher : IDisposable
{
	private const string PUMP_NAME = "approval-gate";

	/// <summary>The longest lease still worth a timer: a store that reports a later end is not enforcing one.</summary>
	private static readonly TimeSpan _longestTimedLease = TimeSpan.FromDays(1);

	private readonly IWorkflowApprovalStore _store;
	private readonly IWorkflowApprovalGate _gate;
	private WorkItemPump<WorkflowApprovalNoticeClaim>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="WorkflowApprovalGateDispatcher"/> class.</summary>
	/// <param name="store">The store whose notices are delivered.</param>
	/// <param name="gate">The gate they are delivered to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="gate"/> is <see langword="null"/>.</exception>
	public WorkflowApprovalGateDispatcher(IWorkflowApprovalStore store, IWorkflowApprovalGate gate)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(gate);

		_store = store;
		_gate = gate;
	}

	/// <summary>Gets the maximum number of notices delivered at once. Defaults to twenty.</summary>
	public int MaxConcurrentNotices { get; init; } = 20;

	/// <summary>Gets the delay before a failed delivery is first made again. Defaults to one second.</summary>
	/// <remarks>Counted in whole seconds, like the engine's other retry delays, so less than a second means at once.</remarks>
	public TimeSpan RetryDelayBase { get; init; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets the longest the delay between attempts grows to. Defaults to five minutes.</summary>
	public TimeSpan RetryDelayMax { get; init; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets how long one claim waits for a notice. Defaults to thirty seconds.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for deliveries in flight. Defaults to thirty seconds.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the time provider that backoff delays and leases are measured with.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger failures are reported to. Defaults to a no-op logger.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the meter the delivery loop publishes to. Defaults to the shared core meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Starts claiming and delivering notices.</summary>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task that completes once the delivery loop is running.</returns>
	/// <exception cref="ObjectDisposedException">This dispatcher has been disposed.</exception>
	/// <remarks>Cancellation is honored only while starting; once started, only <see cref="StopAsync"/> stops the loop.</remarks>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		_pump ??= new WorkItemPump<WorkflowApprovalNoticeClaim>(PUMP_NAME, static notice => notice.NoticeId, ClaimAsync, DeliverAsync)
		{
			MaxConcurrentWorkItems = MaxConcurrentNotices,
			AbandonWorkItem = AbandonAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			FetchTimeout = FetchTimeout,
			GracefulStopTimeout = GracefulStopTimeout,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
		};

		await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops claiming notices.</summary>
	/// <param name="forced"><see langword="true"/> to cancel the deliveries in flight; <see langword="false"/> to wait up to <see cref="GracefulStopTimeout"/> for them first.</param>
	/// <param name="cancellationToken">A token that, when canceled, ends the wait and cancels what is still in flight.</param>
	/// <returns>A task that completes once no further notice is claimed.</returns>
	/// <exception cref="ObjectDisposedException">This dispatcher has been disposed.</exception>
	/// <remarks>A canceled delivery is not acknowledged: its notice is delivered again once its lease ends.</remarks>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (_pump is not null)
		{
			await _pump.StopAsync(forced, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_pump?.Dispose();
		GC.SuppressFinalize(this);
	}

	private Task<WorkflowApprovalNoticeClaim?> ClaimAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken)
		=> _store.TryClaimApprovalNoticeAsync(receiveTimeout, cancellationToken);

	private async Task DeliverAsync(WorkflowApprovalNoticeClaim notice, CancellationToken abortToken)
	{
		TimeSpan remaining = notice.LockedUntil - TimeProvider.GetUtcNow().UtcDateTime;
		using CancellationTokenSource leaseEnd = new(remaining > TimeSpan.Zero && remaining <= _longestTimedLease ? remaining : Timeout.InfiniteTimeSpan, TimeProvider);
		using CancellationTokenSource delivery = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseEnd.Token);

		Task handled = notice.Kind == WorkflowApprovalNoticeKind.Opened
			? _gate.OpenAsync(notice.Approval.Request, delivery.Token)
			: _gate.CloseAsync(notice.Approval, delivery.Token);
		await handled.ConfigureAwait(false);

		// The gate has taken the notice over, so a stop requested since must not have it delivered again.
		await _store.AcknowledgeApprovalNoticeAsync(notice.NoticeId, notice.LockToken, CancellationToken.None).ConfigureAwait(false);
	}

	private Task AbandonAsync(WorkflowApprovalNoticeClaim notice)
		=> _store.AbandonApprovalNoticeAsync(
			notice.NoticeId,
			notice.LockToken,
			WorkflowStoreBinding.ComputeRetryDelay(notice.DequeueCount, RetryDelayBase, RetryDelayMax),
			CancellationToken.None);
}
