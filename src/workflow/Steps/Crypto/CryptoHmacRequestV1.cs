// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The input of <c>Crypto/Hmac</c>.</summary>
/// <param name="Key">The name of a configured key, not a key.</param>
/// <param name="Data">The data, written as <paramref name="DataEncoding"/> says. A secret does not belong here: it would be kept in the history of the run.</param>
/// <param name="Algorithm">The hash.</param>
/// <param name="DataEncoding">How <paramref name="Data"/> is written.</param>
/// <param name="OutputEncoding">How the result is written.</param>
public sealed record CryptoHmacRequestV1(
	string Key,
	string Data,
	CryptoHashAlgorithm Algorithm = CryptoHashAlgorithm.Sha256,
	CryptoDataEncoding DataEncoding = CryptoDataEncoding.Utf8,
	CryptoOutputEncoding OutputEncoding = CryptoOutputEncoding.Base64) : BaseInput;
