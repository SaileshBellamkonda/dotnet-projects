// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// What the parser knows about a function: its name and how many arguments it accepts.
/// </summary>
/// <param name="Name">The name as expressions write it.</param>
/// <param name="MinArguments">The fewest arguments.</param>
/// <param name="MaxArguments">The most arguments.</param>
internal sealed record FunctionSignature(string Name, int MinArguments, int MaxArguments)
{
	/// <summary>
	/// Gets the signatures of the built-in functions by name.
	/// </summary>
	/// <value>The standard and the community functions.</value>
	public static FrozenDictionary<string, FunctionSignature> BuiltIns { get; } = new FunctionSignature[]
	{
		new("abs", 1, 1),
		new("avg", 1, 1),
		new("ceil", 1, 1),
		new("chunk", 2, 2),
		new("contains", 2, 2),
		new("ends_with", 2, 2),
		new("find_first", 2, 4),
		new("find_last", 2, 4),
		new("flatten_deep", 1, 1),
		new("floor", 1, 1),
		new("from_items", 1, 1),
		new("group_by", 2, 2),
		new("index_of", 2, 2),
		new("items", 1, 1),
		new("join", 2, 2),
		new("keys", 1, 1),
		new("length", 1, 1),
		new("lower", 1, 1),
		new("map", 2, 2),
		new("max", 1, 1),
		new("max_by", 2, 2),
		new("merge", 1, int.MaxValue),
		new("min", 1, 1),
		new("min_by", 2, 2),
		new("not_null", 1, int.MaxValue),
		new("omit", 2, 2),
		new("pad_left", 2, 3),
		new("pad_right", 2, 3),
		new("pick", 2, 2),
		new("pow", 2, 2),
		new("range", 2, 3),
		new("replace", 3, 4),
		new("reverse", 1, 1),
		new("round", 1, 2),
		new("sort", 1, 1),
		new("sort_by", 2, 2),
		new("split", 2, 3),
		new("sqrt", 1, 1),
		new("starts_with", 2, 2),
		new("sum", 1, 1),
		new("to_array", 1, 1),
		new("to_number", 1, 1),
		new("to_string", 1, 1),
		new("trim", 1, 2),
		new("trim_left", 1, 2),
		new("trim_right", 1, 2),
		new("type", 1, 1),
		new("unique", 1, 1),
		new("upper", 1, 1),
		new("values", 1, 1),
		new("zip", 1, int.MaxValue),
	}.ToFrozenDictionary(signature => signature.Name, StringComparer.Ordinal);
}
