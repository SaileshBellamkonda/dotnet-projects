// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// The letter that tells the keys derived from one key exchange apart.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "The values are the letters that go into the hash.")]
public enum SshKeyPurpose
{
	/// <summary>Initial IV, client to server.</summary>
	IvClientToServer = 'A',

	/// <summary>Initial IV, server to client.</summary>
	IvServerToClient = 'B',

	/// <summary>Encryption key, client to server.</summary>
	EncryptionKeyClientToServer = 'C',

	/// <summary>Encryption key, server to client.</summary>
	EncryptionKeyServerToClient = 'D',

	/// <summary>Integrity key, client to server.</summary>
	IntegrityKeyClientToServer = 'E',

	/// <summary>Integrity key, server to client.</summary>
	IntegrityKeyServerToClient = 'F',
}
