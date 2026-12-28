// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The result of <c>Crypto/Hmac</c>.</summary>
/// <param name="Mac">The message authentication code.</param>
public sealed record CryptoHmacResultV1(
	string Mac) : BaseResult;
