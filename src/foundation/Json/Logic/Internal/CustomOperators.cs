// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Joins the extension and custom operators of an engine to the built-in ones.
/// </summary>
internal static class CustomOperators
{
	/// <summary>
	/// Builds the operator table of an engine.
	/// </summary>
	/// <param name="builtIns">The built-in operators.</param>
	/// <param name="extensions">The extension operators, or <see langword="null"/> when the engine does not enable them.</param>
	/// <param name="operators">The custom operators, or <see langword="null"/> for none.</param>
	/// <returns>The built-in operators when there is nothing to add; otherwise a table that holds them all.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when an operator is <see langword="null"/>, a name or alias is empty, or a name is used twice, is built in or
	/// belongs to an enabled extension.
	/// </exception>
	public static FrozenDictionary<string, LogicOperator> Join(
		FrozenDictionary<string, LogicOperator> builtIns,
		FrozenDictionary<string, LogicOperator>? extensions,
		IEnumerable<IJsonLogicOperator>? operators)
	{
		if (extensions is null && operators is null)
		{
			return builtIns;
		}

		Dictionary<string, LogicOperator> table = new(builtIns, StringComparer.Ordinal);
		foreach ((string name, LogicOperator definition) in extensions ?? FrozenDictionary<string, LogicOperator>.Empty)
		{
			table.Add(name, definition);
		}

		void Register(string name, LogicOperator definition)
		{
			ArgumentException.ThrowIfNullOrEmpty(name, nameof(operators));
			if ((extensions is not null && ExtensionOperators.Names.Contains(name)) || !table.TryAdd(name, definition))
			{
				throw new ArgumentException($"The operator name '{name}' is already taken.", nameof(operators));
			}
		}

		foreach (IJsonLogicOperator custom in operators ?? [])
		{
			ArgumentException.ThrowIfNullOrEmpty(custom?.Name, nameof(operators));
			LogicOperator definition = new(custom.Name, custom.MinArguments, custom.MaxArguments, (arguments, evaluation) => Run(custom, arguments, evaluation), custom.ReadsData);
			Register(custom.Name, definition);
			foreach (string alias in custom.Aliases)
			{
				Register(alias, definition);
			}
		}

		return table.Count == builtIns.Count ? builtIns : table.ToFrozenDictionary(StringComparer.Ordinal);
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
