// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Joins the custom operators of an engine to the built-in ones.
/// </summary>
internal static class CustomOperators
{
	/// <summary>
	/// Builds the operator table of an engine.
	/// </summary>
	/// <param name="operators">The custom operators, or <see langword="null"/> for none.</param>
	/// <returns>The built-in operators when there are no custom ones; otherwise a table that holds both.</returns>
	/// <exception cref="ArgumentException">Thrown when an operator is <see langword="null"/>, a name or alias is empty, or a name is used twice or is built in.</exception>
	public static FrozenDictionary<string, LogicOperator> Join(IEnumerable<IJsonLogicOperator>? operators)
	{
		if (operators is null)
		{
			return LogicOperators.BuiltIns;
		}

		Dictionary<string, LogicOperator> table = new(LogicOperators.BuiltIns, StringComparer.Ordinal);
		void Register(string name, LogicOperator definition)
		{
			ArgumentException.ThrowIfNullOrEmpty(name, nameof(operators));
			if (!table.TryAdd(name, definition))
			{
				throw new ArgumentException($"The operator name '{name}' is already taken.", nameof(operators));
			}
		}

		foreach (IJsonLogicOperator custom in operators)
		{
			ArgumentException.ThrowIfNullOrEmpty(custom?.Name, nameof(operators));
			LogicOperator definition = new(custom.Name, custom.MinArguments, custom.MaxArguments, (arguments, evaluation) => Run(custom, arguments, evaluation), custom.ReadsData);
			Register(custom.Name, definition);
			foreach (string alias in custom.Aliases)
			{
				Register(alias, definition);
			}
		}

		return table.Count == LogicOperators.BuiltIns.Count ? LogicOperators.BuiltIns : table.ToFrozenDictionary(StringComparer.Ordinal);
	}

	// Anything the operator throws, except its own JsonLogicException and a cancellation, becomes a JsonLogicException with the cause.
	private static LogicValue Run(IJsonLogicOperator custom, LogicNode[] arguments, LogicEvaluation evaluation)
	{
		try
		{
			return LogicValue.From(custom.Evaluate(new JsonLogicArguments(arguments, evaluation, custom.ReadsData)));
		}
		catch (Exception exception) when (exception is not (JsonLogicException or OperationCanceledException) && !LogicErrors.IsForeign(exception))
		{
			throw LogicErrors.Wrap(exception);
		}
	}
}
