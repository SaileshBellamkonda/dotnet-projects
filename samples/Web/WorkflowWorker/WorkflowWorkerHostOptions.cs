// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowWorker;

/// <summary>Configures which remote <c>Workflow.Api</c> deployment and hub this worker dispatches against.</summary>
/// <remarks>
/// Not <c>required</c> on the properties themselves - the configuration binder's source generator cannot satisfy a
/// <c>required</c> member, the same reason <c>TaskHubOptions</c> checks its own required-in-spirit value at
/// startup instead. Bound from the <c>WorkflowWorker</c> configuration section.
/// </remarks>
internal sealed class WorkflowWorkerHostOptions
{
	/// <summary>The configuration section this binds from.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	public const string SECTION_NAME = "WorkflowWorker";

	/// <summary>Gets or sets the remote deployment's base address, e.g. <c>https://workflow-api.internal</c>. Required.</summary>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets the task hub this worker dispatches against. Required.</summary>
	public string HubName { get; set; } = string.Empty;

	/// <summary>Gets or sets the store-plane API key this worker authenticates with. Required.</summary>
	public string ApiKey { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets a bearer token with the <c>workflow.admin</c> scope, which an API that checks authorization needs to
	/// let this worker create its task hub at startup. Optional against one that does not.
	/// </summary>
	/// <remarks>
	/// A secret: give it as an environment variable or another source outside the repository. It travels with every
	/// request of the store, although only the admin routes read it, and it only has to be valid while the worker starts.
	/// How to obtain one: <c>docs/guide/ui/workflow-screens.md</c>, the approval demo.
	/// </remarks>
	public string? AdminToken { get; set; }
}
