// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Hash</c>.</summary>
/// <param name="Digest">The digest in lower case hex.</param>
/// <param name="ByteCount">The size of the file in bytes.</param>
public sealed record FileHashResultV1(
	string Digest,
	long ByteCount) : BaseResult;
