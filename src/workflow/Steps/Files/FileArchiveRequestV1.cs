// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Archive</c>.</summary>
/// <param name="Sources">The files and folders to pack, each stored under its own name. <see cref="FileArchiveFormat.GZip"/> takes one file.</param>
/// <param name="Destination">The archive to write.</param>
/// <param name="Format">The format of the archive.</param>
/// <param name="Overwrite">Whether an existing file may be replaced.</param>
public sealed record FileArchiveRequestV1(
	IReadOnlyList<string> Sources,
	string Destination,
	FileArchiveFormat Format,
	bool Overwrite = false) : BaseInput;
