// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Function calls: built-in and custom functions, and the values that cross to custom ones as nodes.
/// </content>
internal sealed partial class Evaluator
{
	private Value Call(FunctionNode node, Value current, Scope? scope)
	{
		FunctionArgument[] arguments = new FunctionArgument[node.Arguments.Count];
		for (int index = 0; index < arguments.Length; index++)
		{
			arguments[index] = node.Arguments[index] is ExpressionReferenceNode reference
				? new(Value.Null, reference.Expression)
				: new(Evaluate(node.Arguments[index], current, scope), null);
		}

		FunctionCall call = new(this, node.Function.Name, arguments, scope);
		return _functions.TryGetValue(call.Name, out IJmesPathFunction? function)
			? Call(function, call)
			: BuiltInFunctions.Invoke(call);
	}

	private Value Call(IJmesPathFunction function, FunctionCall call)
	{
		JsonNode? result;
		try
		{
			result = function.Evaluate(new JmesPathArguments(call));
		}
		catch (Exception exception) when (exception is not (JmesPathException or OperationCanceledException))
		{
			throw JmesPathErrors.InvalidValue($"The function '{call.Name}' failed: {exception.Message}", exception);
		}

		return FromNode(result);
	}

	/// <summary>
	/// Gives a value to a custom function.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>A new node without a parent, or <see langword="null"/> for <c>null</c>.</returns>
	/// <exception cref="JmesPathException">Thrown when the value exceeds a limit.</exception>
	public JsonNode? ToNode(Value value)
		=> ValueJson.ToNode(value, this);

	/// <summary>
	/// Takes a node of a custom function as a value. The node is read, never kept.
	/// </summary>
	/// <param name="node">The node.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown when the node holds no JSON value or exceeds a limit.</exception>
	public Value FromNode(JsonNode? node)
	{
		if (node is null)
		{
			return Value.Null;
		}

		JsonElement element = ValueJson.Read(node, MaxValueDepth);
		ChargeProduced(element);
		return Value.From(element);
	}

	/// <summary>
	/// Counts every value and character of an element that a custom function produced.
	/// </summary>
	private void ChargeProduced(JsonElement element)
	{
		// The depth is within the limit of ValueJson.Read, which can be raised past what the stack holds.
		if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			throw JmesPathErrors.Limit("A value is nested too deeply.");
		}

		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				Charge(1);
				foreach (JsonProperty property in element.EnumerateObject())
				{
					Charge(Name(property).Length);
					ChargeProduced(property.Value);
				}

				break;
			case JsonValueKind.Array:
				Charge(1);
				foreach (JsonElement item in element.EnumerateArray())
				{
					ChargeProduced(item);
				}

				break;
			case JsonValueKind.String:
				Charge(1 + Decode(element).Length);
				break;
			default:
				Charge(1);
				break;
		}
	}
}
