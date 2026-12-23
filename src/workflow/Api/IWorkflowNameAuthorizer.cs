// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Says which workflow and entity names a caller may see and act on.
/// </summary>
/// <remarks>
/// The answer is a list of name patterns, read as <see cref="WorkflowNamePatterns"/> describes: <c>*</c> alone means no
/// restriction and an empty list means no name.
/// <para>
/// <strong>Every caller sees every name until a host registers one.</strong> Register it in dependency injection with
/// any lifetime: it is resolved from the request, asked once per request, and only after the route's authorization
/// policy has passed. For names carried as claims, see
/// <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowNameClaimAuthorizer"/>.
/// </para>
/// <para>
/// A caller that authenticated with an API key is not passed to the authorizer: the key carries the names it was issued
/// with, and those are the answer. With authorization disabled (development only) every caller is unrestricted.
/// </para>
/// </remarks>
public interface IWorkflowNameAuthorizer
{
	/// <summary>Gets the name patterns a caller may see in one task hub.</summary>
	/// <param name="caller">The caller of the request, as it was authenticated.</param>
	/// <param name="taskHub">The task hub the request addresses, as its route names it.</param>
	/// <param name="cancellationToken">A token to observe while looking the patterns up.</param>
	/// <returns>A task completing with the patterns; empty for a caller who may see no name.</returns>
	/// <remarks>Cancellation abandons the request. An exception fails the request, so nothing is shown or changed.</remarks>
	Task<IReadOnlyList<string>> GetNamePatternsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default);
}
