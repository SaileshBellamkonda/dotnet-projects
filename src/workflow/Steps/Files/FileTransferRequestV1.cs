// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Copy</c> and <c>Files/Move</c>.</summary>
/// <param name="Source">The file to copy or move.</param>
/// <param name="Destination">The path of the new file. Its folder has to exist.</param>
/// <param name="Overwrite">Whether an existing file with other content may be replaced.</param>
public sealed record FileTransferRequestV1(
	string Source,
	string Destination,
	bool Overwrite = false) : BaseInput;
