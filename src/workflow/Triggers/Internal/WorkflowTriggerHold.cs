// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Counts the held messages of one subscription and lets a receive loop wait until there is none.</summary>
internal sealed class WorkflowTriggerHold
{
	private readonly Lock _gate = new();
	private int _held;
	private TaskCompletionSource? _released;

	/// <summary>Gets a task that completes when the messages held now, and those held until then, are settled or given up.</summary>
	public Task Released
	{
		get
		{
			lock (_gate)
			{
				return _released?.Task ?? Task.CompletedTask;
			}
		}
	}

	/// <summary>Counts one more held message.</summary>
	public void Enter()
	{
		lock (_gate)
		{
			if (_held++ == 0)
			{
				_released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			}
		}
	}

	/// <summary>Counts one held message less.</summary>
	public void Leave()
	{
		lock (_gate)
		{
			if (--_held == 0)
			{
				_released?.SetResult();
				_released = null;
			}
		}
	}
}
