// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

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
	/// <value>The names, including the ones whose operator the table does not hold yet.</value>
	public static FrozenSet<string> Names { get; } = FrozenSet.Create(
		StringComparer.Ordinal,
		"val", "exists", "try", "throw", "length", "sort", "slice", "abs", "round", "ceil", "floor");

	private static FrozenDictionary<string, LogicOperator> Create()
	{
		Dictionary<string, LogicOperator> operators = new(StringComparer.Ordinal);

		void Add(string name, LogicEvaluator evaluate, int min = 0, int max = int.MaxValue)
			=> operators.Add(name, new(name, min, max, evaluate));

		Add("val", ExtensionDataOperators.Val);
		Add("exists", ExtensionDataOperators.Exists);
		Add("try", ExtensionControlOperators.Try, min: 1);
		Add("throw", ExtensionControlOperators.Throw, min: 1, max: 1);

		return operators.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
