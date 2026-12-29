// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The input of <c>Crypto/VerifyHmac</c>.</summary>
/// <param name="Key">The name of a configured key, not a key.</param>
/// <param name="Data">The data, written as <paramref name="DataEncoding"/> says. A secret does not belong here: it would be kept in the history of the run.</param>
/// <param name="Mac">The code to check, written as <paramref name="MacEncoding"/> says.</param>
/// <param name="Algorithm">The hash.</param>
/// <param name="DataEncoding">How <paramref name="Data"/> is written.</param>
/// <param name="MacEncoding">How <paramref name="Mac"/> is written.</param>
public sealed record CryptoVerifyHmacRequestV1(
	string Key,
	string Data,
	string Mac,
	CryptoHashAlgorithm Algorithm = CryptoHashAlgorithm.Sha256,
	CryptoDataEncoding DataEncoding = CryptoDataEncoding.Utf8,
	CryptoOutputEncoding MacEncoding = CryptoOutputEncoding.Base64) : BaseInput;
