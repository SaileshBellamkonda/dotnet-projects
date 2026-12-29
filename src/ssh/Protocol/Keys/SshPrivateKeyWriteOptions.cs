// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>How a private key is written. A passphrase or the explicit request for an unencrypted file is needed.</summary>
/// <remarks>Specification: RFC 7468 sections 10 and 11.</remarks>
public sealed class SshPrivateKeyWriteOptions
{
	/// <summary>Gets or sets the passphrase that encrypts the key.</summary>
	/// <value>Empty by default. The caller erases its own buffer.</value>
	public ReadOnlyMemory<char> Passphrase { get; set; }

	/// <summary>Gets or sets a value indicating whether the key may be written without encryption.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Unencrypted { get; set; }

	/// <summary>Gets or sets the PBKDF2 iteration count.</summary>
	/// <value>600000 by default and at least 10000.</value>
	public int Iterations { get; set; } = 600_000;
}
