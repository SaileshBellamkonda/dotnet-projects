// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// An approval hook that keeps the approval requirement it was shown and answers what the test says: a fixed decision, or, when told to confirm, an allowance that confirms the codes it was shown.
/// </summary>
internal sealed class ApprovalSpy : IApprovalHook
{
	private readonly Lock _gate = new();

	private readonly List<string?> _codes = [];

	/// <summary>Gets or sets the answer of the hook when it does not confirm.</summary>
	/// <value>An allowance that confirms nothing by default.</value>
	public ApprovalDecision Decision { get; set; } = ApprovalDecision.Allow();

	/// <summary>Gets or sets a function that the hook awaits before it answers, so that a test can hold a call while the hook is asked, or <see langword="null"/> for none.</summary>
	/// <value>None by default.</value>
	public Func<DeviceOperationContext, CancellationToken, Task>? Before { get; set; }

	/// <summary>Gets or sets whether the hook answers with an allowance that confirms every code it was shown.</summary>
	/// <value><see langword="false"/> by default, which makes the hook an allow-all hook that confirms nothing.</value>
	public bool Confirm { get; set; }

	/// <summary>Gets the first reason code of the approval requirement that each call of the hook was shown, <see langword="null"/> for a call that no policy asked to have approved.</summary>
	/// <value>The codes, in order.</value>
	public IReadOnlyList<string?> Codes
	{
		get
		{
			lock (_gate)
			{
				return [.. _codes];
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		lock (_gate)
		{
			_codes.Add(context.ApprovalReasonCodes is [string first, ..] ? first : null);
		}

		if (Before is { } before)
		{
			await before(context, cancellationToken).ConfigureAwait(false);
		}

		return Confirm ? ApprovalDecision.Approve(context.ApprovalReasonCodes) : Decision;
	}
}
