// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The hash of a digest or of a message authentication code.</summary>
public enum CryptoHashAlgorithm
{
	/// <summary>SHA-256.</summary>
	Sha256 = 0,

	/// <summary>SHA-384.</summary>
	Sha384 = 1,

	/// <summary>SHA-512.</summary>
	Sha512 = 2,
}
