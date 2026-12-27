// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The result of <c>Files/Write</c>.</summary>
/// <param name="Path">The full path of the written file.</param>
/// <param name="ByteCount">The size of the file in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the file in lower case hex.</param>
public sealed record FileWriteResultV1(
	string Path,
	long ByteCount,
	string Sha256) : BaseResult;
