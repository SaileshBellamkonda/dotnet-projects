// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// How a request that went through middleware ended.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshMiddlewareOutcome
{
	/// <summary>Every middleware passed the request on.</summary>
	Allowed = 0,

	/// <summary>A middleware did not pass the request on, threw or took too long.</summary>
	Refused = 1,

	/// <summary>The request was not approved; a held session stays.</summary>
	NotApproved = 2,

	/// <summary>No decision could be made now.</summary>
	Unavailable = 3,
}
