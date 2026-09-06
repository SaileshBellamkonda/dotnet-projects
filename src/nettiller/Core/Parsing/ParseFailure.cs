// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Where and why a parse failed, in codes, numbers and template names only.
/// </summary>
/// <param name="Code">The diagnostic code of the template engine that failed the parse, for example <c>TX1001</c>.</param>
/// <param name="Template">The name of the template the failure belongs to, or <see langword="null"/> when no single template does.</param>
/// <param name="InputLine">The 1-based line of the output at which the run failed; <c>0</c> when no line applies.</param>
/// <param name="RuleLine">The 1-based line, in the template, of the rule that failed the run; <c>0</c> when no rule did.</param>
/// <remarks>
/// <para>
/// A failure holds no text of the output, so it can be logged and returned to a caller as it is. <see cref="ParseOutcome.Error"/> says the same in words.
/// </para>
/// </remarks>
/// <seealso cref="ParseOutcome.Failure"/>
public sealed record ParseFailure(string Code, string? Template, int InputLine, int RuleLine);
