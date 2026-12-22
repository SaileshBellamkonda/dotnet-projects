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
/// Specification: RFC 4252 section 5.1.
/// </para>
/// </remarks>
public sealed class SshCredentialSet
{
	/// <summary>Gets the methods, with their credentials.</summary>
	/// <value>In the order they are tried. The list does not change once the set is in use.</value>
	public required IReadOnlyList<ISshClientAuthenticationMethod> Methods { get; init; }
}
