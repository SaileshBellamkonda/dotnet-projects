// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The ways one user can authenticate.
/// </summary>
/// <remarks>
/// <para>
/// A set is told apart from another by reference, not by content: connections are shared only between callers that use
/// the same instance, so keep one and use it again.
/// </para>
/// <para>
/// What its methods return is not looked at either. A method that gets its secret from a provider that answers each
/// caller differently is still part of one identity, so callers that share the set share connections, logged in with
/// whatever the provider gave when a connection was made. Give each caller a set of its own to keep them apart.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.1.
/// </para>
/// </remarks>
public sealed class SshCredentialSet
{
	/// <summary>Gets the methods, with their credentials.</summary>
	/// <value>In the order they are tried. The list does not change once the set is in use.</value>
	public required IReadOnlyList<ISshClientAuthenticationMethod> Methods { get; init; }
}
