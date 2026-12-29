// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Read</c>.</summary>
/// <param name="Path">The file to read.</param>
/// <param name="AsBase64">Whether the content is returned as Base64. Otherwise the file must hold UTF-8 text.</param>
public sealed record FileReadRequestV1(
	string Path,
	bool AsBase64 = false) : BaseInput;
