// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Represents the result of checking command output against expected and forbidden patterns.
/// </summary>
/// <param name="Passed">Whether every expectation held.</param>
/// <param name="Reason">A short description of the first violated expectation, or <see langword="null"/> when it passed. It never contains the output.</param>
/// <param name="Unverifiable">
/// Whether the output was cut short of the full text and the patterns cannot be judged from what is left: a verdict that is not
/// <paramref name="Passed"/> for this reason is neither a match nor a mismatch, and repeating the check on the same limit cannot change it.
/// </param>
internal readonly record struct PatternVerdict(bool Passed, string? Reason, bool Unverifiable = false);
