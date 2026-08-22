// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Approvals.Pages;

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>Lists the routes of the approval pages for a base path.</summary>
/// <remarks>
/// <para>
/// The pages carry no <c>@page</c> directive: <see cref="UiRouteAssemblies"/> builds the routable classes from this list
/// when the module is registered, so the addresses follow the base path of the workflow screens.
/// </para>
/// </remarks>
internal static class ApprovalPageRoutes
{
	/// <summary>Gets the pages and the templates each answers below a base path.</summary>
	/// <param name="basePath">The path the workflow screens are mounted at; slashes around it are ignored, and an empty value is the application base.</param>
	/// <returns>One entry per page, with templates that start with <c>/</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="basePath"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<UiPageRoute> For(string basePath)
	{
		ArgumentNullException.ThrowIfNull(basePath);

		string root = basePath.Trim('/');
		string prefix = root.Length == 0 ? "/" : $"/{root}/";

		return
		[
			new UiPageRoute(typeof(ApprovalInboxPage), $"{prefix}hubs/{{Hub}}/approvals"),
			new UiPageRoute(typeof(ApprovalDetailPage), $"{prefix}hubs/{{Hub}}/approvals/{{ApprovalId}}"),
		];
	}
}
