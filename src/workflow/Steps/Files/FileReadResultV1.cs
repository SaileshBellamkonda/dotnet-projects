// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Read</c>.</summary>
/// <param name="Content">The text of the file, or its bytes as Base64.</param>
/// <param name="ByteCount">The size of the file in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the file in lower case hex.</param>
public sealed record FileReadResultV1(
	string Content,
	long ByteCount,
	string Sha256) : BaseResult;
