// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// The name under which the approval inbox is known to a host.
/// </summary>
/// <remarks>
/// <see cref="WorkflowApprovalsUiServiceCollectionExtensions.AddWorkflowApprovalsUi"/> registers a
/// <see cref="UiModule"/> with this identifier, whose navigation entry joins the group
/// <see cref="WorkflowUiModule.NAV_GROUP_ID"/> of the workflow screens.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowApprovalsUiModule
{
	/// <summary>The identifier of the module, which <see cref="IUiPermissionProvider.ModuleId"/> of its permissions repeats.</summary>
	public const string ID = "workflow-approvals";
}
