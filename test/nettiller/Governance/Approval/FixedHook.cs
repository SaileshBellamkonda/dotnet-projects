// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// An approval hook of another package: it answers one decision whatever it is asked, and counts how often it was asked.
/// </summary>
/// <param name="decision">The decision the hook answers.</param>
internal sealed class FixedHook(ApprovalDecision decision) : IApprovalHook
{
	private int _calls;

	/// <summary>Gets how often the hook was asked.</summary>
	/// <value>The number of calls.</value>
	public int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		_ = Interlocked.Increment(ref _calls);
		return ValueTask.FromResult(decision);
	}
}
