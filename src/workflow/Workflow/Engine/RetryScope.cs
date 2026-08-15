// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// What one retry loop and the replay context tell each other while a call is being retried.
/// </summary>
/// <remarks>
/// The loop says which attempt it is making and which of its timers is the delay before the next one. The context tells
/// the loop when replay reaches the point an operator cut history at (a rewind, or a run again from a step), which gives
/// the loop its whole budget again.
/// </remarks>
internal sealed class RetryScope
{
	private DateTime? _restartedAt;

	/// <summary>Gets or sets the number, from one, of the attempt being made, or last made.</summary>
	public int Attempt { get; set; }

	/// <summary>Gets or sets whether the timer being created is the loop's delay before its next attempt.</summary>
	public bool IsDelaying { get; set; }

	/// <summary>Starts the budget again: the attempt in flight, or else the next one, is the first.</summary>
	/// <param name="at">The instant the new budget is measured from.</param>
	public void Restart(DateTime at)
	{
		Attempt = 1;
		_restartedAt = at;
	}

	/// <summary>Takes the restart the loop has not yet applied, if there is one.</summary>
	/// <param name="at">The instant the new budget is measured from.</param>
	/// <returns><see langword="true"/> if the budget was started again since the last call.</returns>
	public bool TryTakeRestart(out DateTime at)
	{
		at = _restartedAt.GetValueOrDefault();
		bool restarted = _restartedAt.HasValue;
		_restartedAt = null;
		return restarted;
	}
}
