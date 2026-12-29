// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/Delete</c>.</summary>
/// <param name="Path">The file or folder to delete. A link is deleted itself, not its target.</param>
/// <param name="Recursive">Whether a folder is deleted with its content.</param>
/// <param name="IgnoreMissing">Whether a path that does not exist is a success.</param>
public sealed record FileDeleteRequestV1(
	string Path,
	bool Recursive = false,
	bool IgnoreMissing = true) : BaseInput;
