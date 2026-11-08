// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// A JsonLogic operator of the host: <c>{"repeat": [text, count]}</c> repeats the text.
/// </summary>
internal sealed class RepeatOperator : IJsonLogicOperator
{
	/// <inheritdoc/>
	public string Name => "repeat";

	/// <inheritdoc/>
	public int MinArguments => 2;

	/// <inheritdoc/>
	public int MaxArguments => 2;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JsonLogicArguments arguments)
	{
		string text = arguments[0]?.GetValue<string>() ?? string.Empty;
		int count = int.Parse(arguments[1]?.ToJsonString() ?? "0", CultureInfo.InvariantCulture);
		return JsonValue.Create(string.Concat(Enumerable.Repeat(text, count)));
	}
}

/// <summary>
/// A JsonLogic operator of the host with an alias: <c>{"shout": [text]}</c> and <c>{"yell": [text]}</c> turn the text to upper case.
/// </summary>
internal sealed class ShoutOperator : IJsonLogicOperator
{
	/// <inheritdoc/>
	public string Name => "shout";

	/// <inheritdoc/>
	public IReadOnlyList<string> Aliases => ["yell"];

	/// <inheritdoc/>
	public int MinArguments => 1;

	/// <inheritdoc/>
	public int MaxArguments => 1;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JsonLogicArguments arguments)
		=> JsonValue.Create((arguments[0]?.GetValue<string>() ?? string.Empty).ToUpperInvariant());
}

/// <summary>
/// A JMESPath function of the host: <c>exclaim(text)</c> appends an exclamation mark.
/// </summary>
internal sealed class ExclaimFunction : IJmesPathFunction
{
	/// <inheritdoc/>
	public string Name => "exclaim";

	/// <inheritdoc/>
	public int MinArguments => 1;

	/// <inheritdoc/>
	public int MaxArguments => 1;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JmesPathArguments arguments)
		=> JsonValue.Create((arguments[0]?.GetValue<string>() ?? string.Empty) + "!");
}

/// <summary>
/// A JMESPath function of the host that takes an expression argument: <c>total_by(array, &amp;expression)</c> adds up the number the expression finds in each item.
/// </summary>
internal sealed class TotalByFunction : IJmesPathFunction
{
	/// <inheritdoc/>
	public string Name => "total_by";

	/// <inheritdoc/>
	public int MinArguments => 2;

	/// <inheritdoc/>
	public int MaxArguments => 2;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JmesPathArguments arguments)
	{
		double total = 0;
		foreach (JsonNode? item in arguments[0]?.AsArray() ?? [])
		{
			total += double.Parse(arguments.Apply(1, item)?.ToJsonString() ?? "0", CultureInfo.InvariantCulture);
		}

		return JsonValue.Create(total);
	}
}
