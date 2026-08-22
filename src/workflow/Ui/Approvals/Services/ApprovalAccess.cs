// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>What the current user may do with the approvals of the selected task hub.</summary>
/// <param name="Blocked">Why nothing may be shown, or <see langword="null"/> when the approvals may be.</param>
/// <param name="Message">What to say about <paramref name="Blocked"/>.</param>
/// <param name="CanDecide">Whether the user may approve and deny.</param>
internal sealed record ApprovalAccess(ViewStateKind? Blocked, string? Message, bool CanDecide)
{
	/// <summary>Looks up what the user may do.</summary>
	/// <param name="providers">The registered permission providers.</param>
	/// <param name="cancellationToken">A token to stop waiting for the answer.</param>
	/// <returns>A task completing with the answer; a lookup that failed is a state of its own.</returns>
	public static async Task<ApprovalAccess> CheckAsync(IEnumerable<IUiPermissionProvider> providers, CancellationToken cancellationToken)
	{
		IUiPermissionProvider permissions = ApprovalPermissionProvider.FindWorkflowProvider(providers);

		try
		{
			if (!await permissions.IsGrantedAsync(WorkflowApiFeatureNames.APPROVALS, cancellationToken).ConfigureAwait(false))
			{
				return new ApprovalAccess(ViewStateKind.FeatureOff, "The workflow API of this task hub does not offer approvals.", CanDecide: false);
			}

			if (!await permissions.IsGrantedAsync(WorkflowApiPolicyNames.APPROVALS_READ, cancellationToken).ConfigureAwait(false))
			{
				return new ApprovalAccess(ViewStateKind.Forbidden, "You do not have permission to see approvals.", CanDecide: false);
			}

			bool canDecide = await permissions.IsGrantedAsync(WorkflowApiPolicyNames.APPROVALS_DECIDE, cancellationToken).ConfigureAwait(false);

			return new ApprovalAccess(Blocked: null, Message: null, canDecide);
		}
		catch (Exception exception) when (ApprovalCalls.IsTransportFailure(exception, cancellationToken))
		{
			HttpStatusCode? status = ApprovalCalls.StatusOf(exception);

			return new ApprovalAccess(ApprovalCalls.StateOf(status), ApprovalCalls.Describe("check your permissions", status, exception), CanDecide: false);
		}
	}
}
