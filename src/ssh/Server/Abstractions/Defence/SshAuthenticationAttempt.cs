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
	/// <value>Behind a trusted relay, the address its header gives; <see langword="null"/> when there is none.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the user that is tried.</summary>
	/// <value><see langword="null"/> at accept. Untrusted.</value>
	public string? UserName { get; init; }

	/// <summary>Gets the method.</summary>
	/// <value><see langword="null"/> at accept.</value>
	public string? Method { get; init; }
}
