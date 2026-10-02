// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTillerWorker;

/// <summary>Configures which remote <c>Workflow.Api</c> deployment and hub this worker dispatches against.</summary>
/// <remarks>
/// Not <c>required</c> on the properties themselves - the configuration binder's source generator cannot satisfy a
/// <c>required</c> member. Bound from the <c>WorkflowWorker</c> configuration section, the same shape
/// <c>samples/Web/WorkflowWorker</c> uses.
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
}
