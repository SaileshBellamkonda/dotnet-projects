// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>One part of a multipart body, with exactly one of a value, encoded content or a local file.</summary>
/// <param name="Name">The name of the field.</param>
/// <param name="Value">A text value.</param>
/// <param name="FileName">The file name of the part; the name of <paramref name="LocalPath"/> by default.</param>
/// <param name="ContentType">The content type of the part.</param>
/// <param name="ContentBase64">The content as Base64.</param>
/// <param name="LocalPath">A file below <see cref="HttpStepOptions.AllowedRoots"/>.</param>
public sealed record HttpPartV1(
	string Name,
	string? Value = null,
	string? FileName = null,
	string? ContentType = null,
	string? ContentBase64 = null,
	string? LocalPath = null);
