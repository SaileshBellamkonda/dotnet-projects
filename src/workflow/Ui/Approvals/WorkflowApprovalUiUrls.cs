// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// The addresses of the approval screens of one task hub, below the base path of the workflow screens.
/// </summary>
/// <remarks>
/// The pages of this library are routed at <c>&lt;base&gt;/hubs/{hub}/approvals</c>, where the base is the one the
/// workflow screens were registered with. Get the builder of a hub from <see cref="WorkflowUiUrls.ForHub"/>.
/// </remarks>
public static class WorkflowApprovalUiUrls
{
	/// <summary>Gets the address of the approval inbox of the hub.</summary>
	/// <param name="urls">The addresses of the screens of the hub.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="urls"/> is <see langword="null"/>.</exception>
	public static string Approvals(this WorkflowHubUrls urls)
	{
		ArgumentNullException.ThrowIfNull(urls);

		return urls.Dashboard + "/approvals";
	}

	/// <summary>Gets the address of one approval of the hub.</summary>
	/// <param name="urls">The addresses of the screens of the hub.</param>
	/// <param name="approvalId">The id of the approval.</param>
	/// <returns>A reference relative to the application base.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="urls"/> or <paramref name="approvalId"/> is <see langword="null"/>.</exception>
	public static string Approval(this WorkflowHubUrls urls, string approvalId)
	{
		ArgumentNullException.ThrowIfNull(urls);
		ArgumentNullException.ThrowIfNull(approvalId);

		return $"{urls.Approvals()}/{Uri.EscapeDataString(approvalId)}";
	}
}
