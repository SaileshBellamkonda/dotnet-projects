// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>One catalog row of a synthetic vendor: a platform pattern and the templates that the row uses.</summary>
/// <param name="Pattern">The platform pattern.</param>
/// <param name="Templates">The names of the templates.</param>
internal readonly record struct SeedRow(string Pattern, string[] Templates);
