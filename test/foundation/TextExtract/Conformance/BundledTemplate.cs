// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// One template of the converted bundle: the name the catalog uses for it and the text of its file.
/// </summary>
/// <param name="Name">The template name, as a catalog entry lists it, without an extension.</param>
/// <param name="Text">The text of the template file, as the library reads it.</param>
internal sealed record BundledTemplate(string Name, string Text);
