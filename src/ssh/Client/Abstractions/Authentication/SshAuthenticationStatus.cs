// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The kinds of reply to an authentication request.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 5.1.
/// </para>
/// </remarks>
public enum SshAuthenticationStatus
{
	/// <summary>The request failed.</summary>
	Failure = 0,

	/// <summary>The request succeeded and the server needs more.</summary>
	PartialSuccess = 1,

	/// <summary>Authentication is complete.</summary>
	Success = 2,

	/// <summary>A message of the method; the request is still open.</summary>
	MethodMessage = 3,
}
