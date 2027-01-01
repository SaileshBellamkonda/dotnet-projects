// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.LogMgmt.Security;

/// <summary>Says whose log entries a caller may read. A host has to register one: the log API does not start without it.</summary>
/// <remarks>
/// It is asked once for each request, after the route's authorization policy has passed. It is resolved from the request,
/// so it can be registered with any lifetime. An exception fails the request and nothing is returned.
/// </remarks>
public interface ILogQueryAuthorizer
{
	/// <summary>Gets the applications a caller may read.</summary>
	/// <param name="caller">The caller of the request, as it was authenticated.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the access; <see cref="LogQueryAccess.None"/> for a caller who may read nothing.</returns>
	Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default);
}
