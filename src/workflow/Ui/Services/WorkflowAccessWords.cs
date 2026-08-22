// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>The words the workflow screens use to tell a user that a task hub is not for them.</summary>
/// <remarks>One place, so that the entry page, the scope of every screen and the tests say the same.</remarks>
internal static class WorkflowAccessWords
{
	/// <summary>The title of the view of a user who may use no task hub.</summary>
	public const string NO_HUB_TITLE = "No access to task hubs";

	/// <summary>The title of the view of a hub that is not the user's.</summary>
	public const string HUB_NOT_AVAILABLE_TITLE = "Task hub not available";

	/// <summary>The title of the view of a page that is not for the user.</summary>
	public const string PAGE_NOT_ALLOWED_TITLE = "Access denied";

	/// <summary>The message of the view of a page that is not for the user.</summary>
	public const string PAGE_NOT_ALLOWED_MESSAGE = "You do not have permission to open this page.";

	/// <summary>Tells a user that no task hub is available to them.</summary>
	/// <param name="user">The signed-in user.</param>
	/// <returns>The message, naming the user when the user has a name.</returns>
	public static string NoHubMessage(ClaimsPrincipal user)
	{
		ArgumentNullException.ThrowIfNull(user);

		string? name = user.Identity?.Name ?? user.FindFirst("name")?.Value;
		string who = string.IsNullOrEmpty(name) ? "You are signed in" : $"You are signed in as {name}";

		return $"{who}, but no task hub is available to you. Ask an administrator for access.";
	}

	/// <summary>Tells a user that a hub does not exist or is not theirs, without saying which.</summary>
	/// <param name="hub">The name of the hub.</param>
	/// <returns>The message.</returns>
	public static string HubNotAvailableMessage(string hub) => $"Task hub '{hub}' does not exist, or you do not have access to it.";
}
