// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Hash</c>.</summary>
/// <param name="Path">The file to hash.</param>
/// <param name="Algorithm">The hash.</param>
public sealed record FileHashRequestV1(
	string Path,
	FileHashAlgorithm Algorithm = FileHashAlgorithm.Sha256) : BaseInput;
