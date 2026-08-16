// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// An <see cref="IWorkflowApprovalGate"/> that keeps the open approvals in memory, for tests that need to see what a
/// gate was told.
/// </summary>
/// <remarks>Safe for concurrent use. Idempotent for an approval id, as every gate must be.</remarks>
public sealed class InMemoryWorkflowApprovalGate : IWorkflowApprovalGate
{
	private readonly ConcurrentDictionary<string, WorkflowApprovalRequest> _open = new(StringComparer.Ordinal);

	/// <summary>Gets a snapshot of the approvals this gate was told to open and not yet to close.</summary>
	public IReadOnlyCollection<WorkflowApprovalRequest> OpenApprovals => [.. _open.Values];

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="approval"/> is <see langword="null"/>.</exception>
	public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled(cancellationToken);
		}

		_open[approval.ApprovalId] = approval;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="approval"/> is <see langword="null"/>.</exception>
	public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		if (cancellationToken.IsCancellationRequested)
		{
			return Task.FromCanceled(cancellationToken);
		}

		_open.TryRemove(approval.Request.ApprovalId, out _);
		return Task.CompletedTask;
	}
}
