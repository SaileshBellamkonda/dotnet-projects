// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Says which fairness key the work a caller starts counts against, for example the caller's tenant.
/// </summary>
/// <remarks>
/// The start and schedule routes ask it, so that a caller does not choose its own key. A restart keeps the key of the
/// instance. A webhook takes the key of its hook. There is no default: without a registration, work started over the API
/// has no key. Register the implementation in dependency injection with any lifetime.
/// </remarks>
public interface IWorkflowFairnessKeyResolver
{
	/// <summary>Gets the fairness key of a caller.</summary>
	/// <param name="caller">The caller of the request, as it was authenticated.</param>
	/// <param name="taskHub">The task hub of the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the key, at most 200 characters, or <see langword="null"/> or an empty
	/// string for none.
	/// </returns>
	Task<string?> GetFairnessKeyAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default);
}
