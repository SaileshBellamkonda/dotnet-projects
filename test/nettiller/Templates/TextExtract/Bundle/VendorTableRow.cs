// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>One row of the vendor table of the sync script: the vendor, the lines of the platform file that belong to it, and whether its templates already sit in a folder of their own.</summary>
/// <param name="Name">The name of the vendor, which is also the name of its folder below the vendor root.</param>
/// <param name="Platforms">The platform lines of the vendor, in the order of the row, each a name optionally followed by the marker <c>no-templates</c>.</param>
/// <param name="Moved"><see langword="true"/> when the row says that the templates of the vendor sit in the folder of the vendor.</param>
internal sealed record VendorTableRow(string Name, IReadOnlyList<string> Platforms, bool Moved);
