// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>SSH_MSG_USERAUTH_REQUEST.</summary>
/// <remarks>Specification: RFC 4252 section 5.</remarks>
public sealed record SshAuthenticationRequest
{
	/// <summary>Gets the user the request is for.</summary>
	/// <value>
	/// <see langword="null"/> in a request that was read when the name is not UTF-8. Such a request is answered with a
	/// failure and the name is used for nothing.
	/// </value>
	public required string? UserName { get; init; }

	/// <summary>Gets the service to start after authentication.</summary>
	/// <value>A service name such as <c>ssh-connection</c>.</value>
	public required string ServiceName { get; init; }

	/// <summary>Gets the authentication method.</summary>
	/// <value>A method name such as <c>publickey</c>.</value>
	public required string MethodName { get; init; }

	/// <summary>Gets the fields of the method, which follow the method name.</summary>
	/// <value>Empty for the <c>none</c> method.</value>
	public ReadOnlyMemory<byte> MethodFields { get; init; }
}
