// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Turns one rule into an immutable node tree and refuses a rule that is not valid. An instance serves one parse.
/// </summary>
/// <remarks>
/// <para>
/// The depth is the number of arrays and objects open at a place, and every value counts as one node. Both are checked on the
/// way down, so the recursion never goes deeper than the limit.
/// </para>
/// </remarks>
/// <param name="operators">The operators of the engine.</param>
/// <param name="options">The limits of the engine.</param>
internal sealed class LogicCompiler(FrozenDictionary<string, LogicOperator> operators, JsonLogicEngineOptions options)
{
	private int _nodes;

	/// <summary>
	/// Reads the JSON text of a rule.
	/// </summary>
	/// <param name="json">The text.</param>
	/// <param name="maxDepth">The depth limit of the engine.</param>
	/// <returns>The rule as a node.</returns>
	/// <exception cref="JsonException">Thrown when the text is not valid JSON.</exception>
	/// <exception cref="JsonLogicException">Thrown when the text is nested more deeply than the limit.</exception>
	public static JsonNode? ReadText(string json, int maxDepth)
	{
		byte[] text = Encoding.UTF8.GetBytes(json);

		// The reader's own depth error cannot be told apart from a syntax error, so the depth is checked first.
		Utf8JsonReader reader = new(text, new JsonReaderOptions { MaxDepth = int.MaxValue });
		while (reader.Read())
		{
			if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject && reader.CurrentDepth >= maxDepth)
			{
				throw TooDeep();
			}
		}

		return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = Math.Max(maxDepth, 1), AllowDuplicateProperties = false });
	}

	/// <summary>
	/// Parses a rule.
	/// </summary>
	/// <param name="rule">The rule; it is not retained.</param>
	/// <returns>The root of the node tree.</returns>
	/// <exception cref="JsonLogicException">Thrown when the rule is not valid.</exception>
	public LogicNode Compile(JsonNode? rule)
	{
		try
		{
			return Compile(rule, 0, string.Empty);
		}
		catch (Exception exception) when (LogicErrors.IsForeign(exception))
		{
			throw LogicErrors.Wrap(exception);
		}
	}

	private static JsonLogicException TooDeep()
		=> new("The rule is nested more deeply than the limit of the engine allows.");

	// A node built in code can hold a CLR object or collection in a value; it is read again from its JSON text.
	private static JsonNode? Reread(JsonNode node)
		=> node is JsonValue value && value.GetValueKind() is JsonValueKind.Object or JsonValueKind.Array
			? JsonNode.Parse(value.ToJsonString())
			: node;

	private static LogicValue Scalar(JsonValue value, string path)
	{
		LogicValue scalar = LogicValue.From(value);
		return scalar.Kind != LogicKind.Number
			? scalar
			: LogicNumber.TryRead(value, out decimal number)
				? LogicValue.From(number)
				: throw new JsonLogicException("The rule holds a number outside the range of the engine.") { Path = path };
	}

	private static string Append(string path, string segment)
		=> $"{path}/{segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)}";

	private static string Append(string path, int index)
		=> string.Create(CultureInfo.InvariantCulture, $"{path}/{index}");

	private void Count()
	{
		if (++_nodes > options.MaxNodes)
		{
			throw new JsonLogicException("The rule has more nodes than the limit of the engine allows.");
		}
	}

	private int Enter(int depth)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		return depth < options.MaxDepth ? depth + 1 : throw TooDeep();
	}

	private LogicNode Compile(JsonNode? node, int depth, string path)
	{
		Count();
		switch (node is null ? null : Reread(node))
		{
			case null:
				return new LiteralNode(default);

			case JsonObject operation when operation.Count == 1:
				return CompileOperation(operation, Enter(depth), path);

			case JsonObject members:
				return new LiteralNode(Literal(members, Enter(depth), path));

			case JsonArray array:
				LogicNode[] items = CompileItems(array, Enter(depth), path);
				return items.All(item => item is LiteralNode)
					? new LiteralNode(LogicValue.From([.. items.Select(item => ((LiteralNode)item).Value)]))
					: new ArrayNode(items);

			case JsonNode value:
				return new LiteralNode(Scalar((JsonValue)value, path));
		}
	}

	private LogicNode[] CompileItems(JsonArray array, int depth, string path)
	{
		// The count is checked before the array for the items is allocated.
		if (array.Count > options.MaxNodes)
		{
			throw new JsonLogicException("The rule has more nodes than the limit of the engine allows.");
		}

		LogicNode[] items = new LogicNode[array.Count];
		for (int index = 0; index < items.Length; index++)
		{
			items[index] = Compile(array[index], depth, Append(path, index));
		}

		return items;
	}

	private OperationNode CompileOperation(JsonObject operation, int depth, string path)
	{
		(string name, JsonNode? value) = operation.GetAt(0);
		if (!operators.TryGetValue(name, out LogicOperator? definition))
		{
			throw new JsonLogicException($"The operator \"{name}\" is not known.") { Operator = name, Path = path };
		}

		// A single argument need not be wrapped in an array, also when it is null.
		int count = value is JsonArray array ? array.Count : 1;
		bool isObjectForm = definition.Name == LogicOperators.REGEX_MATCH && value is JsonObject { Count: not 1 } form
			&& form.ContainsKey("input")
			&& form.ContainsKey("pattern");
		if (!isObjectForm && (count < definition.MinArguments || count > definition.MaxArguments))
		{
			throw new JsonLogicException($"The operator \"{name}\" does not take {count} arguments.") { Operator = name, Path = path };
		}

		string valuePath = Append(path, name);
		LogicNode[] arguments;
		if (isObjectForm)
		{
			arguments = CompileObjectForm((JsonObject)value!, depth, valuePath);
		}
		else if (value is JsonArray list)
		{
			Count();
			arguments = CompileItems(list, Enter(depth), valuePath);
		}
		else
		{
			arguments = [Compile(value, depth, valuePath)];
		}

		return new OperationNode(definition, name, arguments, path);
	}

	// The members become the arguments in the order of the array form; each is a rule.
	private LogicNode[] CompileObjectForm(JsonObject form, int depth, string path)
	{
		Count();
		int inner = Enter(depth);
		string[] names = form.ContainsKey("options") ? ["input", "pattern", "options"] : ["input", "pattern"];
		return [.. names.Select(name => Compile(form[name], inner, Append(path, name)))];
	}

	private LogicValue Literal(JsonNode? node, int depth, string path)
	{
		switch (node is null ? null : Reread(node))
		{
			case null:
				return default;

			case JsonObject members:
				OrderedDictionary<string, LogicValue> values = new(StringComparer.Ordinal);
				foreach ((string name, JsonNode? member) in members)
				{
					Count();
					values.Add(name, Literal(member, member is JsonObject or JsonArray ? Enter(depth) : depth, Append(path, name)));
				}

				return LogicValue.From(values);

			case JsonArray array:
				List<LogicValue> items = [];
				foreach (JsonNode? item in array)
				{
					Count();
					items.Add(Literal(item, item is JsonObject or JsonArray ? Enter(depth) : depth, Append(path, items.Count)));
				}

				return LogicValue.From([.. items]);

			case JsonNode value:
				return Scalar((JsonValue)value, path);
		}
	}
}
