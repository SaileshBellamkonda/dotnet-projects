// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Write</c>. Exactly one of <paramref name="Text"/> and <paramref name="ContentBase64"/> is set.</summary>
/// <param name="Path">The file to write. Its folder has to exist.</param>
/// <param name="Text">Text to write as UTF-8 without a byte order mark.</param>
/// <param name="ContentBase64">Bytes to write, as Base64.</param>
/// <param name="Overwrite">Whether an existing file may be replaced.</param>
public sealed record FileWriteRequestV1(
	string Path,
	string? Text = null,
	string? ContentBase64 = null,
	bool Overwrite = false) : BaseInput;
