// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// One rule that fired for a traced line.
/// </summary>
/// <param name="RuleLine">The 1-based line of the <c>match</c> directive in the template.</param>
/// <param name="Captures">What the rule captured, one entry for each field it references, in the order of the references.</param>
/// <param name="RecordAction">The record action of the rule, <c>emit</c>, <c>reset</c> or <c>reset-all</c>, or the empty string.</param>
/// <param name="FlowAction">The flow action of the rule, <c>fall-through</c>, <c>goto</c>, <c>stop</c>, <c>finish</c> or <c>abort</c>, or the empty string.</param>
/// <param name="NextState">The name of the state that is current after the rule: the target of a <c>goto</c>, otherwise the state of the line.</param>
/// <remarks>
/// <para>
/// Equality is the equality of the record, which compares <see cref="Captures"/> by reference.
/// </para>
/// </remarks>
/// <seealso cref="ExtractTraceLine"/>
public sealed record ExtractTraceRule(
	int RuleLine,
	IReadOnlyList<ExtractTraceCapture> Captures,
	string RecordAction,
	string FlowAction,
	string NextState);
