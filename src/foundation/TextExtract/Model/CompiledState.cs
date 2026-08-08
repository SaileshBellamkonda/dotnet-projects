// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// A state of a template with its rules in declaration order.
/// </summary>
/// <param name="Name">The name of the state.</param>
/// <param name="Rules">The rules of the state; empty for a state without rules.</param>
/// <param name="Line">The 1-based line of the <c>state</c> line that declares the state.</param>
/// <param name="Column">The 1-based column of the name of the state on that line.</param>
internal sealed record CompiledState(string Name, CompiledRule[] Rules, int Line, int Column);
