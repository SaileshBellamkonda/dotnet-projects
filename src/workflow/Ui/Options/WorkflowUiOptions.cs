// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Options;

/// <summary>
/// Configures the workflow screens, whichever host renders them.
/// </summary>
/// <remarks>
/// <para>
/// Bound from the <see cref="SECTION_NAME"/> section by <see cref="WorkflowUiServiceCollectionExtensions.AddWorkflowUi"/>. A
/// host with a browser project configures that project too, because the browser renders the screens from its own services.
/// </para>
/// <para>
/// Settable properties, not <c>init</c> — see <c>WorkflowApiOptions</c>'s remarks on why the configuration binder
/// silently leaves an <c>init</c>-only property at its default instead of binding it.
/// </para>
/// </remarks>
public sealed class WorkflowUiOptions
{
	/// <summary>
	/// Gets the section name this type binds from, under a host's own configuration root.
	/// </summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type became public to cross the library/host boundary.")]
	public const string SECTION_NAME = "WorkflowUi";

	/// <summary>
	/// Gets or sets the task hub that the screens show until another one is selected.
	/// </summary>
	/// <value>The name of the hub. Required: the host does not start without it.</value>
	/// <remarks>
	/// The REST API is multi-tenant by route (<c>{taskHub}</c>), so every screen needs a hub to query. See
	/// <see cref="WorkflowHubSelection"/> for the one in use.
	/// </remarks>
	public string DefaultTaskHub { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the path below the application base at which the screens are mounted.
	/// </summary>
	/// <value>A relative path without query or fragment; empty by default, which puts the screens at the application base.</value>
	/// <remarks>
	/// <para>
	/// The routes of the pages and the links of the screens both follow this value, whatever it is: the pages answer at
	/// <c>&lt;base&gt;/hubs/{hub}/...</c> and the entry page at <c>&lt;base&gt;</c> and <c>&lt;base&gt;/hubs</c> (at the
	/// application base only <c>hubs</c>, as the empty address belongs to the shell).
	/// </para>
	/// <para>
	/// The module reads the value once, when <see cref="WorkflowUiServiceCollectionExtensions.AddWorkflowUi"/> registers it, and
	/// builds its routes and navigation from it; set it there, not later. A host whose pages run in the browser needs the same
	/// value in the browser project, as the router there builds the routes from its own registration.
	/// </para>
	/// <para>
	/// At the application base the routes are literal: a page of a host that claims <c>hubs...</c> or <c>admin/hubs</c>, <c>admin/keys</c>
	/// or <c>admin/maintenance</c> there collides with a page of the module, and <c>VerifyUiHost</c> names both pages.
	/// </para>
	/// </remarks>
	public string BasePath { get; set; } = string.Empty;
}
