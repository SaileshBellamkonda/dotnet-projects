// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The extension operators that read the data: <c>val</c> and <c>exists</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each argument is one segment of the path and is not split on dots; no argument means the whole data in scope. A first
/// argument that is an array is refused, which keeps that form free for paths that leave the current data.
/// </para>
/// </remarks>
internal static class ExtensionDataOperators
{
	public static LogicValue Val(LogicNode[] arguments, LogicEvaluation evaluation)
		=> TryWalk("val", arguments, evaluation, out LogicValue value) ? value : default;

	public static LogicValue Exists(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(TryWalk("exists", arguments, evaluation, out _));

	// All segments are evaluated before the path is walked, so a later one is not skipped when an earlier one is absent.
	private static bool TryWalk(string name, LogicNode[] arguments, LogicEvaluation evaluation, out LogicValue value)
	{
		LogicValue[] segments = new LogicValue[arguments.Length];
		for (int index = 0; index < segments.Length; index++)
		{
			segments[index] = arguments[index].Evaluate(evaluation);
		}

		if (segments is [{ Kind: LogicKind.Array }, ..])
		{
			throw new JsonLogicException($"The operator \"{name}\" does not take an array as its first path segment.");
		}

		value = evaluation.Data;
		foreach (LogicValue segment in segments)
		{
			// Only a text or a number names a member or a position.
			if (segment.Kind is not (LogicKind.String or LogicKind.Number))
			{
				value = default;
				return false;
			}

			string text = LogicCoercion.ToText(segment, evaluation);
			evaluation.Charge(text.Length);
			if (!DataOperators.TryStep(value, text, out value))
			{
				value = default;
				return false;
			}
		}

		return true;
	}
}
