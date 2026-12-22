// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Computes the value of one use of an operator.
/// </summary>
/// <param name="arguments">The argument rules, whose number the parser has checked.</param>
/// <param name="evaluation">The state of the evaluation.</param>
/// <returns>The value.</returns>
internal delegate LogicValue LogicEvaluator(LogicNode[] arguments, LogicEvaluation evaluation);

/// <summary>
/// An operator of the engine.
/// </summary>
/// <param name="Name">The canonical name.</param>
/// <param name="MinArguments">The fewest arguments the parser accepts.</param>
/// <param name="MaxArguments">The most arguments the parser accepts.</param>
/// <param name="Evaluate">What the operator computes.</param>
/// <param name="ReadsData">Whether the operator is a custom one that reads the current data.</param>
/// <param name="IsExtension">Whether the operator is an extension, which a custom operator of the same name is not.</param>
internal sealed record LogicOperator(string Name, int MinArguments, int MaxArguments, LogicEvaluator Evaluate, bool ReadsData = false, bool IsExtension = false);
