// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>Delivers each approval to several gates, so that one dispatcher serves several channels.</summary>
/// <remarks>
/// <para>
/// Use this instead of one <see cref="WorkflowApprovalGateDispatcher"/> for each gate: dispatchers on one store share the
/// notices, so each gate would see only some of them.
/// </para>
/// <para>
/// The gates are called at the same time, and every gate is called whether or not another one fails. A call ends only
/// after all of them have ended. When one fails, the whole delivery fails and is made again to every gate, so each gate
/// has to be idempotent for an approval id. A gate that keeps failing keeps the notice undelivered.
/// </para>
/// </remarks>
public sealed class CompositeWorkflowApprovalGate : IWorkflowApprovalGate
{
	private readonly IWorkflowApprovalGate[] _gates;

	/// <summary>Initializes a new instance of the <see cref="CompositeWorkflowApprovalGate"/> class.</summary>
	/// <param name="gates">The gates, at least one.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="gates"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="gates"/> is empty or holds <see langword="null"/>.</exception>
	public CompositeWorkflowApprovalGate(IEnumerable<IWorkflowApprovalGate> gates)
	{
		ArgumentNullException.ThrowIfNull(gates);

		_gates = [.. gates];
		if (_gates.Length == 0 || _gates.Contains(null!))
		{
			throw new ArgumentException("At least one gate is needed, and none may be null.", nameof(gates));
		}
	}

	/// <summary>Opens the approval in every gate.</summary>
	/// <param name="approval">The approval now waiting for a decision.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="approval"/> is <see langword="null"/>.</exception>
	/// <exception cref="AggregateException">Thrown when several gates fail. The failure of a single gate is thrown as it is.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the delivery is canceled, or when a gate gives up by itself and no other fails.</exception>
	public async Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		await CallEveryGateAsync(gate => gate.OpenAsync(approval, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Closes the approval in every gate.</summary>
	/// <param name="approval">The approval that no longer needs a decision.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="approval"/> is <see langword="null"/>.</exception>
	/// <exception cref="AggregateException">Thrown when several gates fail. The failure of a single gate is thrown as it is.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the delivery is canceled, or when a gate gives up by itself and no other fails.</exception>
	public async Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		await CallEveryGateAsync(gate => gate.CloseAsync(approval, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	private async Task CallEveryGateAsync(Func<IWorkflowApprovalGate, Task> call, CancellationToken cancellationToken)
	{
		// The async lambda turns a gate that throws before it returns a task into a failed task, so the others still run.
		Task all = Task.WhenAll(_gates.Select(async gate => await call(gate).ConfigureAwait(false)));
		try
		{
			await all.ConfigureAwait(false);
		}
		catch (Exception)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (all.Exception is { InnerExceptions.Count: > 1 } failures)
			{
				throw new AggregateException("Several approval gates failed.", failures.InnerExceptions);
			}

			throw;
		}
	}
}
