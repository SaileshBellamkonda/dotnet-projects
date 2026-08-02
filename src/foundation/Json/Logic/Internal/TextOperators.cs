// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The text operators: <c>~=</c>, <c>toUpperCase</c>, <c>includeLines</c>, <c>excludeLines</c>, <c>extract</c>, <c>extractAll</c>
/// and <c>replace</c>.
/// </summary>
/// <remarks>
/// A text argument is read as JavaScript writes it; null and undefined are no text. A text longer than the limit of
/// <see cref="JsonLogicTextTransforms.MAX_TEXT_LENGTH"/> is refused, and every character of a text argument is charged to the work of
/// the evaluation. The argument counts are checked when the rule is parsed.
/// </remarks>
internal static class TextOperators
{
	public static LogicValue RegexMatch(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string input = Text(arguments, 0, evaluation) ?? throw new JsonLogicException("The '~=' rule input must evaluate to a non-null string.");
		string pattern = Text(arguments, 1, evaluation) ?? throw new JsonLogicException("The '~=' rule pattern must evaluate to a non-null string.");
		string? options = Text(arguments, 2, evaluation);
		return LogicValue.From(LogicRegex.IsMatchBacktracking(input, pattern, LogicRegex.ResolveOptions(options)));
	}

	public static LogicValue ToUpperCase(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string input = Text(arguments, 0, evaluation) ?? throw new JsonLogicException("The 'toUpperCase' rule input must evaluate to a non-null string.");
		return LogicValue.From(input.ToUpperInvariant());
	}

	public static LogicValue IncludeLines(LogicNode[] arguments, LogicEvaluation evaluation)
		=> FilterLines(arguments, evaluation, "includeLines", keepMatches: true);

	public static LogicValue ExcludeLines(LogicNode[] arguments, LogicEvaluation evaluation)
		=> FilterLines(arguments, evaluation, "excludeLines", keepMatches: false);

	public static LogicValue Extract(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string? text = Text(arguments, 0, evaluation);
		string? pattern = Text(arguments, 1, evaluation);
		int? group = Group(arguments, 2, "extract", evaluation);
		string? result = TextTransforms.Extract(text, pattern, group, Text(arguments, 3, evaluation), evaluation.Regexes);
		return result is null ? default : LogicValue.From(result);
	}

	public static LogicValue ExtractAll(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string? text = Text(arguments, 0, evaluation);
		string? pattern = Text(arguments, 1, evaluation);
		int? group = Group(arguments, 2, "extractAll", evaluation);
		List<string> matches = TextTransforms.ExtractAll(text, pattern, group, Text(arguments, 3, evaluation), evaluation.Regexes);
		LogicValue[] items = new LogicValue[matches.Count];
		for (int index = 0; index < items.Length; index++)
		{
			items[index] = LogicValue.From(matches[index]);
		}

		evaluation.Charge(items.Length);
		return LogicValue.From(items);
	}

	public static LogicValue Replace(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string? text = Text(arguments, 0, evaluation);
		string? pattern = Text(arguments, 1, evaluation);
		string? replacement = Text(arguments, 2, evaluation);
		return LogicValue.From(TextTransforms.Replace(text, pattern, replacement, Text(arguments, 3, evaluation), evaluation.Regexes));
	}

	private static LogicValue FilterLines(LogicNode[] arguments, LogicEvaluation evaluation, string name, bool keepMatches)
	{
		string? text = Text(arguments, 0, evaluation);
		TextLineMatchMode mode = Mode(Text(arguments, 1, evaluation), name);
		string? value = Text(arguments, 2, evaluation);
		string? options = Text(arguments, 3, evaluation);
		return LogicValue.From(TextTransforms.FilterLines(text, mode, value, options, keepMatches, evaluation.Regexes));
	}

	private static string? Text(LogicNode[] arguments, int index, LogicEvaluation evaluation)
	{
		LogicValue value = Operands.At(arguments, index, evaluation);
		if (value.IsNullish)
		{
			return null;
		}

		// Every character of a text argument is work, and a text over the limit is refused before any of it is done.
		string text = TextTransforms.EnsureLength(LogicCoercion.ToText(value, evaluation));
		evaluation.Charge(text.Length);
		return text;
	}

	// The group is a non-negative whole number; no group is the first capture, or the whole match when there is none.
	private static int? Group(LogicNode[] arguments, int index, string name, LogicEvaluation evaluation)
	{
		LogicValue value = Operands.At(arguments, index, evaluation);
		if (value.IsNullish)
		{
			return null;
		}

		LogicNumeric number = LogicCoercion.ToNumeric(value, evaluation);
		if (number.IsFinite && number.Value >= 0m && number.Value <= int.MaxValue && decimal.Truncate(number.Value) == number.Value)
		{
			return (int)number.Value;
		}

		throw new JsonLogicException($"The '{name}' rule group must be a non-negative whole number.");
	}

	private static TextLineMatchMode Mode(string? name, string operatorName)
	{
		foreach (TextLineMatchMode mode in Enum.GetValues<TextLineMatchMode>())
		{
			if (string.Equals(Enum.GetName(mode), name, StringComparison.OrdinalIgnoreCase))
			{
				return mode;
			}
		}

		throw new JsonLogicException($"The '{operatorName}' rule mode must be one of {string.Join(", ", Enum.GetNames<TextLineMatchMode>())}.");
	}
}
