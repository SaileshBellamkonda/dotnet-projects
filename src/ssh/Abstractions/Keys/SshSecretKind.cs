// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What kind of secret is asked for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshSecretKind
{
	/// <summary>The passphrase of an encrypted private key file.</summary>
	Passphrase = 0,

	/// <summary>The PIN of a token or another device.</summary>
	Pin = 1,
}
