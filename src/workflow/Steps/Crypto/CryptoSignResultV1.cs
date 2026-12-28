// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The result of <c>Crypto/Sign</c>.</summary>
/// <param name="Signature">The signature.</param>
public sealed record CryptoSignResultV1(
	string Signature) : BaseResult;
