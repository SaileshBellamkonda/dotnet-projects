// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>Says who may decide approvals from one chat service, and which connection it uses.</summary>
/// <remarks>Both lists are closed: an empty one refuses every decision.</remarks>
public sealed class WorkflowChatProviderOptions
{
	/// <summary>Gets or sets the name of the connection of the chat app, which the host has to configure.</summary>
	/// <value>Empty by default, with which the host fails at start.</value>
	public string Connection { get; set; } = string.Empty;

	/// <summary>Gets the tenants whose users may decide: Slack workspace ids, or Microsoft Entra ID tenant ids.</summary>
	/// <value>Empty by default. Compared without regard to case.</value>
	public IList<string> AllowedTenants { get; } = [];

	/// <summary>Gets the task hubs whose approvals may be decided from this chat service.</summary>
	/// <value>Empty by default. Compared character by character, as the routes of the API compare them.</value>
	public IList<string> AllowedTaskHubs { get; } = [];

	/// <summary>Says whether a tenant is on the list.</summary>
	/// <param name="tenantId">The tenant.</param>
	/// <returns><see langword="true"/> for a listed tenant; otherwise, <see langword="false"/>, also for a missing or blank one.</returns>
	internal bool AllowsTenant(string? tenantId)
		=> !string.IsNullOrWhiteSpace(tenantId) && AllowedTenants.Contains(tenantId, StringComparer.OrdinalIgnoreCase);

	/// <summary>Says whether a task hub is on the list.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <returns><see langword="true"/> for a listed hub; otherwise, <see langword="false"/>, also for a missing or blank one.</returns>
	internal bool AllowsTaskHub(string? taskHub)
		=> !string.IsNullOrWhiteSpace(taskHub) && AllowedTaskHubs.Contains(taskHub, StringComparer.Ordinal);
}
