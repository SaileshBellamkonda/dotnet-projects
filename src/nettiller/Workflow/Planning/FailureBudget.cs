// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Decides whether a fleet run has seen too many failures to continue.
/// </summary>
/// <param name="ContinueOnFailure">
/// <see langword="false"/> to stop at the first failure; <see langword="true"/> to keep going while the failed share of
/// the whole fleet stays within <paramref name="MaxFailurePercent"/>.
/// </param>
/// <param name="MaxFailurePercent">The share of the whole fleet, from 0 to 100, that may fail. The budget is exceeded only when the share is strictly greater.</param>
/// <remarks>
/// The share is relative to the number of devices in the input list, not to the number attempted so far, so a run cannot
/// pass the budget early by attempting few devices. The comparison uses integers only.
/// </remarks>
internal readonly record struct FailureBudget(bool ContinueOnFailure, int MaxFailurePercent)
{
	/// <summary>
	/// Determines whether a percentage is a valid <see cref="MaxFailurePercent"/>.
	/// </summary>
	/// <param name="percent">The value to test.</param>
	/// <returns><see langword="true"/> when it lies in <c>0..100</c>.</returns>
	public static bool IsValidPercent(int percent) => percent is >= 0 and <= 100;

	/// <summary>
	/// Determines whether the failures so far exceed the budget.
	/// </summary>
	/// <param name="total">The number of devices in the whole fleet.</param>
	/// <param name="failed">The number of devices that have failed so far.</param>
	/// <returns><see langword="true"/> when the run must stop.</returns>
	public bool IsExceeded(int total, int failed)
	{
		if (failed <= 0 || total <= 0)
		{
			return false;
		}

		if (!ContinueOnFailure)
		{
			return true;
		}

		return (long)failed * 100 > (long)MaxFailurePercent * total;
	}

	/// <summary>
	/// Describes an exceeded budget in a short, bounded sentence.
	/// </summary>
	/// <param name="total">The number of devices in the whole fleet.</param>
	/// <param name="failed">The number of devices that have failed so far.</param>
	/// <returns>A message suitable for <c>AbortReason</c>.</returns>
	public string Describe(int total, int failed) => ContinueOnFailure
		? string.Create(CultureInfo.InvariantCulture, $"{failed} of {total} devices failed, more than the allowed {MaxFailurePercent}%.")
		: string.Create(CultureInfo.InvariantCulture, $"{failed} of {total} devices failed and the run does not continue after a failure.");
}
