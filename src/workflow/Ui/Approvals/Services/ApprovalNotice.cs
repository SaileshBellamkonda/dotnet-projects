// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>What became of a decision, as a screen says it.</summary>
/// <param name="Tone">How serious it is.</param>
/// <param name="Message">What to say.</param>
/// <param name="SignInRequired">Whether the user has to sign in again before another try.</param>
internal sealed record ApprovalNotice(UiTone Tone, string Message, bool SignInRequired = false)
{
	/// <summary>Gets the kind of alert that says it.</summary>
	public Alert.AlertVariant Variant => Tone switch
	{
		UiTone.Success => Alert.AlertVariant.Success,
		UiTone.Warning => Alert.AlertVariant.Warning,
		_ => Alert.AlertVariant.Destructive,
	};
}
