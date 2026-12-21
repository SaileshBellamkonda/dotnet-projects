// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// A signer whose private key is held in this process and can be written to a key file or given to an agent.
/// </summary>
/// <remarks>
/// <para>
/// Only reading a private key yields one. A signer over a key that cannot leave its holder implements
/// <see cref="ISshSigner"/> alone. Disposing the instance zeroes the key material it holds, after which it can no
/// longer be used.
/// </para>
/// <para>
/// Specification: RFC 7468 sections 10 and 11; RFC 9987 section 5.2.
/// </para>
/// </remarks>
public interface ISshPrivateKey : ISshSigner, IDisposable
{
	/// <summary>Exports the key as an unencrypted PKCS#8 PrivateKeyInfo, DER encoded.</summary>
	/// <returns>
	/// A new buffer that holds the private key. The caller owns it and zeroes it after use. The libraries encrypt it
	/// and put the text armour around it when they write a key file.
	/// </returns>
	Memory<byte> ExportPkcs8PrivateKey();

	/// <summary>Exports the fields of the key as the agent protocol carries them after the key type name.</summary>
	/// <returns>A new buffer that holds the private key. The caller owns it and zeroes it after use.</returns>
	Memory<byte> ExportAgentPrivateKey();
}
