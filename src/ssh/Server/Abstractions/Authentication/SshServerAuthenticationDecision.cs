// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// What became of an authentication request.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 5.1 and 7.
/// </para>
/// </remarks>
public enum SshServerAuthenticationDecision
{
	/// <summary>The request failed; the libraries send the failure and count the attempt.</summary>
	Rejected = 0,

	/// <summary>The method passed; the libraries send success, or partial success when more is needed.</summary>
	Accepted = 1,

	/// <summary>
	/// The method answered with a message of its own that ends the request, such as the answer to a public key query.
	/// It is not a failed attempt, and a connection gets only a limited number of these.
	/// </summary>
	Answered = 2,
}
