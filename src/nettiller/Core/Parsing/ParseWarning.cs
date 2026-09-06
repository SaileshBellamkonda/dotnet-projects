// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// A warning of a parse that ran a template, in codes, numbers and template names only.
/// </summary>
/// <param name="Code">The diagnostic code of the template engine, for example <c>TX1010</c> (no rule matched any line).</param>
/// <param name="Template">The name of the template the warning belongs to, or <see langword="null"/> when no single template does.</param>
/// <param name="InputLine">The 1-based line of the output the warning is about; <c>0</c> when it is about no single line.</param>
/// <remarks>
/// <para>
/// A warning does not change the status of the outcome. It holds no text of the output.
/// </para>
/// </remarks>
/// <seealso cref="ParseOutcome.Warnings"/>
public sealed record ParseWarning(string Code, string? Template, int InputLine);
