// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// What a PIN is asked for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPkcs11PinRequest
{
	/// <summary>Gets the module.</summary>
	/// <value>The configured path.</value>
	public required string ModulePath { get; init; }

	/// <summary>Gets the token.</summary>
	/// <value>The configured label, or <see langword="null"/>.</value>
	public string? TokenLabel { get; init; }

	/// <summary>Gets the key.</summary>
	/// <value>The configured label.</value>
	public required string KeyLabel { get; init; }
}
