// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// An authentication method that can say which credential it holds without revealing a secret.
/// </summary>
/// <remarks>
/// <para>
/// It lets whoever keeps a connection tell whether the credentials of a later request are those the connection was opened
/// with. The connection broker shares a connection only between requests whose methods all implement this and say the
/// same. A method whose secret cannot be told from another without reading it, such as a password, does not implement it
/// on its own; one that knows which version of a secret it holds can.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshComparableAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>Gets what tells the credential of the method from every other.</summary>
	/// <value>
	/// Equal bytes mean the same credential, so they change whenever the credential does. They hold no secret, and
	/// getting them asks nobody anything and signs nothing.
	/// </value>
	ReadOnlyMemory<byte> CredentialIdentity { get; }
}
