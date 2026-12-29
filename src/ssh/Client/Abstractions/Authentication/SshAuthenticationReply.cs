// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// What a server replied to an authentication request.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 5.1 and 6.
/// </para>
/// </remarks>
public sealed class SshAuthenticationReply
{
	/// <summary>Gets the kind of reply.</summary>
	/// <value>A method message, or the answer that ends the request.</value>
	public required SshAuthenticationStatus Status { get; init; }

	/// <summary>Gets the message of the method.</summary>
	/// <value>
	/// Set with <see cref="SshAuthenticationStatus.MethodMessage"/>. Its body stays valid until the run of the method
	/// completes.
	/// </value>
	public SshMessage Message { get; init; }

	/// <summary>Gets the methods the server can continue with.</summary>
	/// <value>Set with a failure or a partial success; empty otherwise.</value>
	public IReadOnlyList<string> RemainingMethods { get; init; } = [];
}
