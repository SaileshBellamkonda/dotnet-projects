// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// The permissions of the approval inbox module.
/// </summary>
/// <remarks>
/// <para>
/// Ask through the <see cref="IUiPermissionProvider"/> whose <see cref="IUiPermissionProvider.ModuleId"/> is
/// <see cref="WorkflowApprovalsUiModule.ID"/>. Besides <see cref="INBOX"/> it answers every name the workflow module's
/// provider answers, from the same discovery document of the selected task hub. Nothing here protects data: the API
/// checks every call itself, and limits it to the caller's approval groups.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowApprovalsUiPermissions
{
	/// <summary>
	/// Seeing the inbox: the approval read policy (<see cref="WorkflowApiPolicyNames.APPROVALS_READ"/>), on a deployment
	/// that offers approvals (<see cref="WorkflowApiFeatureNames.APPROVALS"/>).
	/// </summary>
	public const string INBOX = "ui.approvals";
}
