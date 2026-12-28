// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>What a configured key may be used for.</summary>
public enum CryptoKeyUsage
{
	/// <summary>Makes and checks message authentication codes.</summary>
	Mac = 0,

	/// <summary>Signs with a private key.</summary>
	Sign = 1,

	/// <summary>Checks signatures with a public key.</summary>
	Verify = 2,
}
