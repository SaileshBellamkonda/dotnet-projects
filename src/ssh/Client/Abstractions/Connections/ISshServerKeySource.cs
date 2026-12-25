// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connections;

/// <summary>
/// A connection that says which host key its server proved. The connections of the client have this contract.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 4.1; RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
public interface ISshServerKeySource
{
	/// <summary>Gets the key the server signed the first key exchange with.</summary>
	/// <value>
	/// <see langword="null"/> when the key exchange proved no host key, as one with a GSS-API method does.
	/// </value>
	SshPublicKey? HostKey { get; }
}
