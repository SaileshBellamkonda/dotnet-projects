// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// A field that a rule references, with the group of the rule regex that captures it.
/// </summary>
/// <param name="FieldIndex">The zero-based position of the field in declaration order.</param>
/// <param name="GroupNumber">The number of the capture group of the extractor regex that holds the field.</param>
internal readonly record struct RuleFieldReference(int FieldIndex, int GroupNumber);
