// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// Which module, token and key a PKCS#11 signer uses.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPkcs11SignerOptions
{
	/// <summary>Gets or sets the module.</summary>
	/// <value>The path of the library, from the application's configuration.</value>
	public required string ModulePath { get; set; }

	/// <summary>Gets or sets the key.</summary>
	/// <value>The label of the key pair on the token.</value>
	public required string KeyLabel { get; set; }

	/// <summary>Gets or sets the token.</summary>
	/// <value>The token's label. <see langword="null"/>, the default, when the module has exactly one token.</value>
	public string? TokenLabel { get; set; }

	/// <summary>Gets or sets what gives the PIN.</summary>
	/// <value>The provider, asked before each login.</value>
	public required ISshPkcs11PinProvider PinProvider { get; set; }

	/// <summary>Gets or sets what loads the module.</summary>
	/// <value><see langword="null"/>, the default, for <see cref="SshPkcs11NativeModuleLoader"/>.</value>
	public ISshPkcs11ModuleLoader? ModuleLoader { get; set; }
}
