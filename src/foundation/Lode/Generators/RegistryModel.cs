// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// The registry of one polymorphic base type.
/// </summary>
internal sealed record RegistryModel(string FullName, string? DefaultTag, EquatableArray<RegistryEntryModel> Entries, EquatableArray<DiagnosticModel> Diagnostics);
