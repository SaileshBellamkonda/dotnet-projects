// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The result of <c>Crypto/VerifyHmac</c> and <c>Crypto/Verify</c>.</summary>
/// <param name="Valid">Whether the code or signature fits the data and the key.</param>
public sealed record CryptoVerifyResultV1(
	bool Valid) : BaseResult;
