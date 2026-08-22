// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The names under which the workflow screens are known to a host.
/// </summary>
/// <remarks>
/// <see cref="WorkflowUiServiceCollectionExtensions.AddWorkflowUi"/> registers a <see cref="UiModule"/> with these names.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowUiModule
{
	/// <summary>The identifier of the module, which <see cref="IUiPermissionProvider.ModuleId"/> of its permissions repeats.</summary>
	public const string ID = "workflow";

	/// <summary>
	/// The name of the workflow API as a downstream API of the user interface: it names its HTTP client, and a host that
	/// forwards a browser's calls puts it into the path.
	/// </summary>
	public const string API_NAME = "workflow";

	/// <summary>The navigation group of the screens; a host adds entries of its own to it by this identifier.</summary>
	public const string NAV_GROUP_ID = "workflow";

	/// <summary>The navigation group of the administration screens, which only an administrator sees.</summary>
	public const string ADMIN_NAV_GROUP_ID = "workflow-admin";

	/// <summary>
	/// The style sheet of the workflow components. A shell links the style sheets of its modules; a host with a document of
	/// its own links this one besides <c>_content/GoldBull.Ui/ui.css</c>.
	/// </summary>
	public const string STYLE_SHEET = "_content/GoldBull.Workflow.Ui/workflow-ui.css";
}
