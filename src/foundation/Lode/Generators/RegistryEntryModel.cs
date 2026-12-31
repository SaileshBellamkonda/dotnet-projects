// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// One valid entry of a registry.
/// </summary>
internal sealed record RegistryEntryModel(string TypeName, string FullName, string Tag, EquatableArray<string> Aliases, string Payload);
