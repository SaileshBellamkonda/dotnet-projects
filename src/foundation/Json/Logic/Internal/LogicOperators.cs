// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The built-in operators and their aliases.
/// </summary>
internal static class LogicOperators
{
	/// <summary>The name of the regular expression match, whose arguments may also be written as one object.</summary>
	public const string REGEX_MATCH = "~=";

	private const int ANY = int.MaxValue;

	// Every operator takes any number of arguments, as the reference does, except multiplication of nothing and the
	// text operators, which keep the counts of the repository.

	/// <summary>Gets the built-in operators by every name they answer to.</summary>
	/// <value>The table, which is never changed.</value>
	public static FrozenDictionary<string, LogicOperator> BuiltIns { get; } = Create();

	private static FrozenDictionary<string, LogicOperator> Create()
	{
		Dictionary<string, LogicOperator> operators = new(StringComparer.Ordinal);

		void Add(string name, LogicEvaluator evaluate, params ReadOnlySpan<string> aliases)
			=> AddCounted(name, 0, ANY, evaluate, aliases);

		void AddCounted(string name, int min, int max, LogicEvaluator evaluate, params ReadOnlySpan<string> aliases)
		{
			LogicOperator definition = new(name, min, max, evaluate);
			operators.Add(name, definition);
			foreach (string alias in aliases)
			{
				operators.Add(alias, definition);
			}
		}

		Add("var", DataOperators.Variable);
		Add("missing", DataOperators.Missing);
		Add("missing_some", DataOperators.MissingSome);

		Add("if", ControlOperators.If, "?:");
		Add("and", ControlOperators.And, "&&");
		Add("or", ControlOperators.Or, "||");
		Add("!", ControlOperators.Not, "not");
		Add("!!", ControlOperators.Truth);

		Add("==", LogicEquality.Equal, "eq");
		Add("===", LogicEquality.StrictEqual);
		Add("!=", LogicEquality.NotEqual, "ne");
		Add("!==", LogicEquality.StrictNotEqual);

		Add(">", LogicOrdering.Greater, "gt", "greaterThan");
		Add(">=", LogicOrdering.GreaterOrEqual, "ge", "greaterThanOrEqual");
		Add("<", LogicOrdering.Less, "lt", "lessThan");
		Add("<=", LogicOrdering.LessOrEqual, "le", "lessThanOrEqual");

		Add("max", ArithmeticOperators.Max);
		Add("min", ArithmeticOperators.Min);
		Add("+", ArithmeticOperators.Add, "add");
		Add("-", ArithmeticOperators.Subtract, "subtract");
		AddCounted("*", 1, ANY, ArithmeticOperators.Multiply, "multiply");
		Add("/", ArithmeticOperators.Divide, "divide");
		Add("%", ArithmeticOperators.Remainder, "mod");
		Add("cat", StringOperators.Cat);
		Add("substr", StringOperators.Substr);

		Add("map", ArrayOperators.Map);
		Add("reduce", ArrayOperators.Reduce);
		Add("filter", ArrayOperators.Filter);
		Add("all", ArrayOperators.All);
		Add("none", ArrayOperators.None);
		Add("some", ArrayOperators.Some);
		Add("merge", ArrayOperators.Merge);
		Add("in", StringOperators.In);
		Add("log", ControlOperators.Log);

		AddCounted(REGEX_MATCH, 2, 3, TextOperators.RegexMatch, "regex");
		AddCounted("toUpperCase", 1, 1, TextOperators.ToUpperCase);
		AddCounted("includeLines", 3, 4, TextOperators.IncludeLines);
		AddCounted("excludeLines", 3, 4, TextOperators.ExcludeLines);
		AddCounted("extract", 2, 4, TextOperators.Extract);
		AddCounted("extractAll", 2, 4, TextOperators.ExtractAll);
		AddCounted("replace", 3, 4, TextOperators.Replace);

		return operators.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
