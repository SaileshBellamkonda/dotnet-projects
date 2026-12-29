// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The input of <c>Files/List</c>.</summary>
/// <param name="Path">The folder to list.</param>
/// <param name="Pattern">A pattern for the names, with <c>*</c> and <c>?</c>; every name when <see langword="null"/>.</param>
/// <param name="Recursive">Whether sub folders are listed too. Links to folders are not followed.</param>
/// <param name="MaxEntries">The most entries to return, capped at <see cref="FileStepOptions.MaxListEntries"/>.</param>
public sealed record FileListRequestV1(
	string Path,
	string? Pattern = null,
	bool Recursive = false,
	int? MaxEntries = null) : BaseInput;
