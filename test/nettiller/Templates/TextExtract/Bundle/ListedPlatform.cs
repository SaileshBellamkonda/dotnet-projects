// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>One line of the platform file: a template platform name, and whether the file says that the bundle has no template for it on purpose.</summary>
/// <param name="Name">The template platform name.</param>
/// <param name="NoTemplates"><see langword="true"/> when the line carries the marker <c>no-templates</c>.</param>
internal sealed record ListedPlatform(string Name, bool NoTemplates);
