// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The signal that work arrived.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <inheritdoc />
	/// <remarks>
	/// Every store on the same data and hub raises and sees the same signal. Steps are signalled on
	/// <see cref="WorkflowWorkItemKind.Workflow"/>.
	/// </remarks>
	public Task WaitForWorkAsync(WorkflowWorkItemKind kind, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		if (timeout <= TimeSpan.Zero)
		{
			return Task.CompletedTask;
		}

		// Read before the method returns, so that work arriving after the call is never missed.
		Task arrival;
		lock (_database.Gate)
		{
			arrival = _database.GetWorkSignal(HubName).Next(kind);
		}

		return WaitForArrivalAsync(arrival, timeout, cancellationToken);
	}

	/// <summary>Waits for a raise of the signal, for the given time at most.</summary>
	private async Task WaitForArrivalAsync(Task arrival, TimeSpan timeout, CancellationToken cancellationToken)
	{
		try
		{
			await arrival.WaitAsync(timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// Nothing arrived in the time, which is a normal end of the wait.
		}
	}

	/// <summary>Wakes whoever waits on the pools of the instances a write made work for. The caller holds the lock of the database.</summary>
	/// <param name="instanceIds">The instances the write made work for.</param>
	private void SignalWork(IEnumerable<string> instanceIds)
	{
		InMemoryWorkSignal signal = _database.GetWorkSignal(HubName);
		foreach (bool isEntity in instanceIds.Select(InMemoryInstance.IsEntityId).Distinct())
		{
			signal.Raise(isEntity ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow);
		}
	}
}
