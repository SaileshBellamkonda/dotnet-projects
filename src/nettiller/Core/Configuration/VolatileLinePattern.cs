// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// One built-in pattern that identifies a volatile configuration line.
/// </summary>
/// <param name="Id">The stable identifier of the pattern (used by tests and diagnostics).</param>
/// <param name="Families">The platform families the pattern applies to.</param>
/// <param name="Regex">The line pattern: source-generated, culture invariant, with a match timeout.</param>
/// <param name="Evidence">One sentence saying what the device prints and why it changes between two reads of an unchanged configuration; free text, never parsed.</param>
internal sealed record VolatileLinePattern(string Id, ConfigFamily Families, Regex Regex, string Evidence);
