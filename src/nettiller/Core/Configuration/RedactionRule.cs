// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// One built-in redaction rule: a line pattern whose <c>secret</c> group is masked.
/// </summary>
/// <param name="Id">The stable identifier of the rule (used by tests and the coverage table).</param>
/// <param name="Coverage">A short description of the secret material and platforms the rule covers.</param>
/// <param name="Gates">Case-insensitive substrings; the rule runs only on a line that contains at least one (a cheap pre-filter, never a correctness condition).</param>
/// <param name="Regex">The line pattern: source-generated, culture invariant, with a match timeout; the value to mask is the <c>secret</c> group.</param>
/// <param name="IsGeneric">
/// <see langword="true"/> for a rule that belongs to no platform family; <see langword="false"/> for a rule of one platform family. It classifies the rule only: every rule is always in force.
/// </param>
internal sealed record RedactionRule(string Id, string Coverage, IReadOnlyList<string> Gates, Regex Regex, bool IsGeneric = true);
