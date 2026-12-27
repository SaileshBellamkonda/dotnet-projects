// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>A signature algorithm, named as in JSON Web Signature.</summary>
public enum CryptoSignatureAlgorithm
{
	/// <summary>RSA PKCS #1 v1.5 with SHA-256.</summary>
	Rs256 = 0,

	/// <summary>RSA PSS with SHA-256 and a salt of 32 bytes.</summary>
	Ps256 = 1,

	/// <summary>ECDSA on the P-256 curve with SHA-256; the signature is the two numbers side by side, 64 bytes.</summary>
	Es256 = 2,

	/// <summary>ECDSA on the P-384 curve with SHA-384; the signature is the two numbers side by side, 96 bytes.</summary>
	Es384 = 3,
}
