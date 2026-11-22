// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// One importer test vector of Appendix E.6 for a legacy template: the legacy text, the limits of the options when they differ from
/// the defaults, the exact list of diagnostics and, for a conversion that succeeds, the exact converted text.
/// </summary>
/// <param name="Id">The vector id as written in the specification, for example <c>E.TX3051.e</c>.</param>
/// <param name="Legacy">The complete legacy template, every line ended by a line feed.</param>
/// <param name="Diagnostics">The expected diagnostics, in order, each as <c>CODE line:column</c>.</param>
/// <param name="Converted">The exact converted text (no notice), or <see langword="null"/> for a conversion that fails.</param>
/// <param name="Limits">The template limits of the options, or <see langword="null"/> for the defaults.</param>
internal sealed record TemplateImportVector(
	string Id,
	string Legacy,
	IReadOnlyList<string> Diagnostics,
	string? Converted,
	TemplateLimits? Limits);
