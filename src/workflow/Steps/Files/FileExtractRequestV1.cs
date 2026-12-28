// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Extract</c>.</summary>
/// <param name="Source">The archive to extract.</param>
/// <param name="Destination">The folder to extract into; for <see cref="FileArchiveFormat.GZip"/> the file to write.</param>
/// <param name="Format">The format; taken from the name of <paramref name="Source"/> when <see langword="null"/>.</param>
/// <param name="Overwrite">Whether an existing destination may be used. Files of the same name are replaced and nothing else is deleted.</param>
public sealed record FileExtractRequestV1(
	string Source,
	string Destination,
	FileArchiveFormat? Format = null,
	bool Overwrite = false) : BaseInput;
