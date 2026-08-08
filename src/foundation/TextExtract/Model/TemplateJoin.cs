// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// How the records of one later template of a set are joined to the rows of the first template.
/// </summary>
/// <param name="KeyIndices">
/// The positions, in the later template, of the key fields in the order of the key fields of the first template.
/// </param>
/// <param name="SourceIndices">The positions, in the later template, of the fields that become new columns of the set.</param>
/// <param name="FirstColumn">The position in the set of the first new column of this template.</param>
internal sealed record TemplateJoin(int[] KeyIndices, int[] SourceIndices, int FirstColumn);
