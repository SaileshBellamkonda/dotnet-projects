// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The result of <c>Crypto/Hash</c>.</summary>
/// <param name="Digest">The digest.</param>
public sealed record CryptoHashResultV1(
	string Digest) : BaseResult;
