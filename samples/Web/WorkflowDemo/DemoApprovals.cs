// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Who may decide an approval in the demo: whoever calls is in the one group that approves returns, in the orders hub
/// only.
/// </summary>
/// <remarks>
/// <strong>Do not use it in a real host</strong>, where it would hand the approvals of the group to everybody who gets
/// in. Take the groups from what is known about the caller, for instance from claims with
/// <c>AddWorkflowApprovalClaimAuthorizer</c>. The demo has no sign-in at all, so the caller is nobody here.
/// </remarks>
internal sealed class DemoApprovalAuthorizer : IWorkflowApprovalAuthorizer
{
	/// <summary>The group that approves returns.</summary>
	public const string RETURNS_GROUP = "returns-approvers";

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<string>>(string.Equals(taskHub, DemoHubs.ORDERS, StringComparison.OrdinalIgnoreCase) ? [RETURNS_GROUP] : []);
}

/// <summary>Names the demo's one user on a decision, because its calls carry no identity.</summary>
internal sealed class DemoApprovalUserResolver : IWorkflowApprovalUserResolver
{
	/// <summary>Who the demo records as the approver.</summary>
	public const string USER_ID = "demo-user";

	/// <inheritdoc/>
	public string? GetUserId(ClaimsPrincipal caller) => USER_ID;
}

/// <summary>
/// Tells the approvers that a request waits. A real gate would send a mail or open a ticket; this one writes a log line.
/// </summary>
/// <param name="logger">Where the notice goes.</param>
internal sealed class DemoApprovalGate(ILogger<DemoApprovalGate> logger) : IWorkflowApprovalGate
{
	/// <inheritdoc/>
	public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		DemoLog.ApprovalWaits(logger, approval.GroupName, approval.Description);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);

		DemoLog.ApprovalClosed(logger, approval.Request.ApprovalId);
		return Task.CompletedTask;
	}
}
