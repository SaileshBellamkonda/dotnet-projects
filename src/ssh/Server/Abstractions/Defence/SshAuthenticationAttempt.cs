// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// What an attempt guard is told about an attempt.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
public sealed class SshAuthenticationAttempt
{
	/// <summary>Gets the address of the client.</summary>
	/// <value>
	/// Behind a trusted relay, the address its header gives; an IPv4-mapped IPv6 address as its IPv4 address;
	/// <see langword="null"/> when there is none.
	/// </value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the user that is tried.</summary>
	/// <value><see langword="null"/> at accept. Untrusted.</value>
	public string? UserName { get; init; }

	/// <summary>Gets the method.</summary>
	/// <value><see langword="null"/> at accept.</value>
	public string? Method { get; init; }

	/// <summary>Gets a value that indicates whether the request only asks if a public key would be accepted.</summary>
	/// <value><see langword="true"/> for a query without a signature.</value>
	public bool IsQuery { get; init; }
}
