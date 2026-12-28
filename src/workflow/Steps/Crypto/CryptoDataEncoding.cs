// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>How the data of a request is written.</summary>
public enum CryptoDataEncoding
{
	/// <summary>Text, taken as its UTF-8 bytes.</summary>
	Utf8 = 0,

	/// <summary>Bytes written as Base64.</summary>
	Base64 = 1,
}
