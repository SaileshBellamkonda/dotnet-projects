// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>Says which signed-in user a chat user is, so that they can decide approvals from chat.</summary>
/// <remarks>
/// <para>
/// <strong>A mapper grants rights.</strong> The principal it returns is judged exactly as the caller of the decision
/// route is: by the decide policy, its scope and hub claims, its approval groups, its workflow names and
/// <see cref="IWorkflowApprovalUserResolver"/>. Return the claims a REST token of that person would carry, on an
/// authenticated identity, with the same subject as their sign-in: with another subject a requester could approve their
/// own request where the two are compared. Where the host sets
/// <see cref="WorkflowApiAuthenticationOptions.ApproverIdClaimTypes"/> or
/// <see cref="WorkflowApiAuthenticationOptions.RequiredUserClaimTypes"/>, those claims name the person and have to be
/// there.
/// </para>
/// <para>
/// Nothing is allowed until a host registers one. Register it in dependency injection with any lifetime: it is resolved
/// from the request.
/// </para>
/// </remarks>
public interface IWorkflowChatUserMapper
{
	/// <summary>Gets the principal of a chat user.</summary>
	/// <param name="identity">The chat user.</param>
	/// <param name="taskHub">The task hub of the approval they are deciding, which the configuration allows.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the principal, or <see langword="null"/> for a user who is not known.</returns>
	/// <remarks>An exception fails the request, so nothing is decided.</remarks>
	Task<ClaimsPrincipal?> MapAsync(WorkflowChatIdentity identity, string taskHub, CancellationToken cancellationToken = default);
}
