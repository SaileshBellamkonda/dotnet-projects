// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>One key that the Crypto steps may use.</summary>
public sealed class CryptoKeyOptions
{
	/// <summary>Gets or sets where the key is read from, as <c>secret:{scheme}:{reference}</c>. A literal value is refused when the host starts.</summary>
	/// <value>The secret reference; empty by default.</value>
	/// <remarks>
	/// A <see cref="CryptoKeyUsage.Mac"/> key is the UTF-8 bytes of the text the reference gives. A <see cref="CryptoKeyUsage.Sign"/> key is a private
	/// key and a <see cref="CryptoKeyUsage.Verify"/> key a public key, both in PEM.
	/// </remarks>
	public string Secret { get; set; } = string.Empty;

	/// <summary>Gets or sets what the key may be used for.</summary>
	/// <value>The usage; <see langword="null"/> by default, which is refused when the host starts.</value>
	public CryptoKeyUsage? Usage { get; set; }
}
