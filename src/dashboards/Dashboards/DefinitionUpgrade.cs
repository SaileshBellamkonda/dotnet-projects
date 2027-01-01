// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>A definition as this version reads it.</summary>
/// <param name="Definition">The definition.</param>
/// <param name="IsReadOnly">Whether a later format wrote it, so that it must not be written again.</param>
public sealed record DefinitionUpgrade(DashboardDefinition Definition, bool IsReadOnly);
