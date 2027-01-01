// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Describes one problem that a reader or writer found.
/// </summary>
/// <param name="Code">The code of the problem; see <see cref="DiagnosticCodes"/>.</param>
/// <param name="Severity">How serious the problem is; only an error makes the operation fail.</param>
/// <param name="Message">English text made from the message template of the code.</param>
/// <param name="Line">The 1-based line, or <c>0</c> when no position applies.</param>
/// <param name="Column">The 1-based column in UTF-16 code units, or <c>0</c> when no position applies.</param>
/// <param name="ByteOffset">The 0-based offset in the UTF-8 input, or <c>-1</c> when no position applies.</param>
/// <param name="Excerpt">At most 80 UTF-16 code units from the position to the end of its line; possibly empty.</param>
/// <param name="Path">The data path, such as <c>routes[0].path</c>, when known.</param>
/// <param name="Source">The name of the document, when known.</param>
public readonly record struct LodeDiagnostic(
	string Code,
	LodeDiagnosticSeverity Severity,
	string Message,
	int Line,
	int Column,
	int ByteOffset,
	string Excerpt,
	string? Path = null,
	string? Source = null);
