// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// What a Value line of a generated legacy template must become.
/// </summary>
/// <param name="Name">The field name.</param>
/// <param name="Pattern">The field pattern after the translation.</param>
/// <param name="Carry">Whether the field is carried.</param>
/// <param name="Backfill">Whether the field is back-filled.</param>
/// <param name="Collect">Whether the field is a list (which then has the placeholder text <c>None</c>).</param>
/// <param name="Required">Whether the field is required.</param>
/// <param name="Key">Whether the field is a key.</param>
internal sealed record ExpectedField(string Name, string Pattern, bool Carry, bool Backfill, bool Collect, bool Required, bool Key);
