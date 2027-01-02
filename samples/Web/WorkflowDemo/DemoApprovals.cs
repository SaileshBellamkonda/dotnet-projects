// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Who may decide an approval in the demo: whoever calls, and whoever the chat table names, is in the group that
/// approves returns in the orders hub, and in the group that approves infrastructure changes in the platform hub.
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

	/// <summary>The group that approves infrastructure changes.</summary>
	public const string INFRASTRUCTURE_GROUP = "infrastructure-approvers";

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
	{
		string[] groups = string.Equals(taskHub, DemoHubs.ORDERS, StringComparison.OrdinalIgnoreCase)
			? [RETURNS_GROUP]
			: string.Equals(taskHub, DemoHubs.PLATFORM, StringComparison.OrdinalIgnoreCase) ? [INFRASTRUCTURE_GROUP] : [];
		return Task.FromResult<IReadOnlyList<string>>(groups);
	}
}

/// <summary>
/// Names who decided: the demo user of a mapped chat user, and the demo's one user for everything else, because the
/// calls of the screens and the REST API carry no identity.
/// </summary>
internal sealed class DemoApprovalUserResolver : IWorkflowApprovalUserResolver
{
	/// <summary>Who the demo records as the approver of a call without identity.</summary>
	public const string USER_ID = "demo-user";

	/// <inheritdoc/>
	public string? GetUserId(ClaimsPrincipal caller)
	{
		ArgumentNullException.ThrowIfNull(caller);

		return caller.Identity?.AuthenticationType == DemoChatUserMapper.AUTHENTICATION_TYPE ? caller.FindFirstValue("sub") : USER_ID;
	}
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
