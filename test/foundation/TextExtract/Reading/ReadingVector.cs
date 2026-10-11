// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One diagnostic test vector of Appendix E.1 or E.2: a template text, the options that differ from the defaults and the exact
/// list of diagnostics that reading it produces.
/// </summary>
/// <param name="Id">The vector id as written in the specification, for example <c>E.TX0103.b</c>.</param>
/// <param name="Text">The complete template text, every line ended by a line feed.</param>
/// <param name="Diagnostics">The expected diagnostics, in order, each as <c>CODE line:column</c>.</param>
/// <param name="Options">The options of the vector, or <see langword="null"/> for the defaults.</param>
/// <param name="Messages">The exact messages the specification shows, aligned with <paramref name="Diagnostics"/>, or <see langword="null"/>.</param>
internal sealed record ReadingVector(
	string Id,
	string Text,
	IReadOnlyList<string> Diagnostics,
	TemplateOptions? Options,
	IReadOnlyList<string?>? Messages);
