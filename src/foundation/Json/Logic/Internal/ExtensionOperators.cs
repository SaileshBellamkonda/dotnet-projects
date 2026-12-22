// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The extension operators, which an engine adds only when <see cref="JsonLogicEngineOptions.EnableExtensions"/> is set.
/// </summary>
internal static class ExtensionOperators
{
	/// <summary>Gets the extension operators.</summary>
	/// <value>The table, which is never changed.</value>
	public static FrozenDictionary<string, LogicOperator> Table { get; } = Create();

	/// <summary>Gets the names kept for the extensions, which a custom operator cannot use while they are enabled.</summary>
	/// <value>The names of the operators of the table.</value>
	public static FrozenSet<string> Names { get; } = FrozenSet.Create(
		StringComparer.Ordinal,
		"val", "exists", "try", "throw", "length", "sort", "slice", "abs", "round", "ceil", "floor");

	private static FrozenDictionary<string, LogicOperator> Create()
	{
		Dictionary<string, LogicOperator> operators = new(StringComparer.Ordinal);

		void Add(string name, LogicEvaluator evaluate, int min = 0, int max = int.MaxValue)
			=> operators.Add(name, new(name, min, max, evaluate, IsExtension: true));

		Add("val", ExtensionDataOperators.Val);
		Add("exists", ExtensionDataOperators.Exists);
		Add("try", ExtensionControlOperators.Try, min: 1);
		Add("throw", ExtensionControlOperators.Throw, min: 1, max: 1);
		Add("length", ExtensionArrayOperators.Length, min: 1, max: 1);
		Add("sort", ExtensionArrayOperators.Sort, min: 1, max: 3);
		Add("slice", ExtensionArrayOperators.Slice, min: 2, max: 4);
		Add("abs", ExtensionMathOperators.Abs, min: 1, max: 1);
		Add("round", ExtensionMathOperators.Round, min: 1, max: 2);
		Add("ceil", ExtensionMathOperators.Ceil, min: 1, max: 1);
		Add("floor", ExtensionMathOperators.Floor, min: 1, max: 1);

		return operators.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
