// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>How a digest, a code or a signature is written.</summary>
public enum CryptoOutputEncoding
{
	/// <summary>Base64.</summary>
	Base64 = 0,

	/// <summary>Base64 for addresses, without padding.</summary>
	Base64Url = 1,

	/// <summary>Lower case hexadecimal; either case is read.</summary>
	Hex = 2,
}
