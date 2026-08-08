// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One <c>{{</c> found by the reference scan: a well-formed reference or a malformed one.
/// </summary>
/// <param name="IsMalformed">Whether the double brace does not start a reference of the form <c>{{NAME}}</c> or, in format version 3, <c>{{@NAME}}</c>.</param>
/// <param name="Name">The referenced name; the empty text for a malformed reference.</param>
/// <param name="Start">The position of the opening double brace in the pattern text.</param>
/// <param name="Length">
/// The number of characters of the reference; 2 for a malformed one, which stands for the opening braces only.
/// </param>
/// <param name="IsFragment">Whether the reference is <c>{{@NAME}}</c>, which names a fragment and not a field.</param>
internal readonly record struct ReferenceItem(bool IsMalformed, string Name, int Start, int Length, bool IsFragment = false);
