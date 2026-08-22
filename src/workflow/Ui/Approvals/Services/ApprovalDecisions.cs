// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Approvals.Components;

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>Asks the user to confirm a decision, sends it and says what became of it.</summary>
internal static class ApprovalDecisions
{
	/// <summary>Confirms and sends one decision.</summary>
	/// <param name="overlays">Shows the confirmation.</param>
	/// <param name="client">Sends the decision.</param>
	/// <param name="taskHub">The task hub holding the approval.</param>
	/// <param name="approval">The approval to decide.</param>
	/// <param name="deny">Whether to deny it rather than approve it.</param>
	/// <param name="cancellationToken">A token to stop waiting for the API.</param>
	/// <returns>A task completing with what to say, or <see langword="null"/> when the user did not confirm.</returns>
	public static async Task<ApprovalNotice?> ConfirmAndSendAsync(
		IOverlayService overlays,
		IWorkflowApprovalApiClient client,
		string taskHub,
		WorkflowApprovalResponse approval,
		bool deny,
		CancellationToken cancellationToken)
	{
		OverlayParameters parameters = new OverlayParameters()
			.Add(nameof(ApprovalDecisionDialog.Approval), approval)
			.Add(nameof(ApprovalDecisionDialog.IsDenial), deny);

		OverlayResult result = await overlays
			.ShowDialogAsync<ApprovalDecisionDialog>(
				deny ? "Deny approval" : "Approve approval",
				parameters,
				new OverlayOptions { ShowCloseButton = false, ScrollableBody = true })
			.ConfigureAwait(true);

		if (result.Cancelled)
		{
			return null;
		}

		string? reason = result.Data is string typed && !string.IsNullOrWhiteSpace(typed) ? typed.Trim() : null;

		// The dialog does not confirm a denial without a reason; none is ever sent without one either.
		if (deny && reason is null)
		{
			return null;
		}

		DecideApprovalRequest request = new() { Decision = deny ? "Deny" : "Approve", Reason = reason };
		ApiResponse<string>? response = await ApprovalCalls
			.TrySendAsync(() => client.DecideApprovalAsync(taskHub, approval.ApprovalId, request, cancellationToken), cancellationToken)
			.ConfigureAwait(true);

		return response is { IsSuccessStatusCode: true }
			? new ApprovalNotice(UiTone.Success, $"{(deny ? "Denial" : "Approval")} recorded. The workflow takes it up on its next turn.")
			: Refused(response?.StatusCode);
	}

	private static ApprovalNotice Refused(HttpStatusCode? status) => status switch
	{
		HttpStatusCode.Conflict => new ApprovalNotice(UiTone.Warning, "Your decision was not recorded: the approval was already decided or withdrawn."),
		HttpStatusCode.Gone => new ApprovalNotice(UiTone.Warning, "Your decision was not recorded: the approval has expired."),
		HttpStatusCode.NotFound => new ApprovalNotice(UiTone.Warning, "Your decision was not recorded: there is no such approval among those of your groups."),
		HttpStatusCode.Forbidden => new ApprovalNotice(UiTone.Error, "Your decision was not recorded: you may not decide this approval."),
		HttpStatusCode.Unauthorized => new ApprovalNotice(UiTone.Warning, "Your decision was not recorded: your session has ended.", SignInRequired: true),
		HttpStatusCode.BadRequest => new ApprovalNotice(UiTone.Error, "Your decision was not recorded: the workflow API did not accept it (400)."),
		HttpStatusCode.NotImplemented => new ApprovalNotice(UiTone.Error, "Your decision was not recorded: the store of this task hub keeps no approvals."),

		// Without a usable answer the decision may or may not have arrived.
		_ => new ApprovalNotice(UiTone.Error, $"{ApprovalCalls.Describe("confirm your decision", status)} It may or may not have been recorded: check the approval before deciding again."),
	};
}
