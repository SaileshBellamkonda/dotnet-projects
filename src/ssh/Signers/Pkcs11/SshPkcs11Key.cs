// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// A key pair on a token.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPkcs11Key
{
	/// <summary>Gets the public key.</summary>
	/// <value>The key as SSH writes it.</value>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Gets the module's handle of the private key.</summary>
	/// <value>A number that means something to the session that found the key only.</value>
	public required ulong Handle { get; init; }
}
