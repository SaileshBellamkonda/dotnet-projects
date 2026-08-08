// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// The cached outcome of asking a library's template source for one template name.
/// </summary>
/// <param name="Result">
/// The result of reading the template, with every diagnostic already carrying the template name as its source; for a
/// name that the source lacks, a failed result whose only diagnostic is the unknown-template error at 0:0.
/// </param>
/// <param name="IsMissing">
/// <see langword="true"/> when the source returned <see langword="null"/> for the name, so that a lookup can report the
/// missing template at the line of its entry instead of the cached position.
/// </param>
internal sealed record LoadedTemplate(TemplateParseResult Result, bool IsMissing);
