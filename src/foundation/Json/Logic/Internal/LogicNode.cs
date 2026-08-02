// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// One node of a parsed rule. Nodes are immutable.
/// </summary>
internal abstract class LogicNode
{
	/// <summary>
	/// Computes the value of the node.
	/// </summary>
	/// <param name="evaluation">The state of the evaluation.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JsonLogicException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public abstract LogicValue Evaluate(LogicEvaluation evaluation);
}

/// <summary>
/// A value that the rule writes and that needs no evaluation.
/// </summary>
/// <param name="value">The value.</param>
internal sealed class LiteralNode(LogicValue value) : LogicNode
{
	/// <summary>Gets the value.</summary>
	/// <value>The value the rule writes.</value>
	public LogicValue Value => value;

	/// <inheritdoc/>
	public override LogicValue Evaluate(LogicEvaluation evaluation)
	{
		evaluation.Charge();
		return value;
	}
}

/// <summary>
/// An array whose items are computed.
/// </summary>
/// <param name="items">The item rules.</param>
internal sealed class ArrayNode(LogicNode[] items) : LogicNode
{
	/// <summary>Gets the item rules.</summary>
	/// <value>The item rules, in order.</value>
	public IReadOnlyList<LogicNode> Items => items;

	/// <inheritdoc/>
	public override LogicValue Evaluate(LogicEvaluation evaluation)
	{
		evaluation.Charge();
		RuntimeHelpers.EnsureSufficientExecutionStack();
		LogicValue[] values = new LogicValue[items.Length];
		for (int index = 0; index < items.Length; index++)
		{
			values[index] = items[index].Evaluate(evaluation);
		}

		return LogicValue.From(values);
	}
}

/// <summary>
/// The use of an operator.
/// </summary>
/// <param name="definition">The operator.</param>
/// <param name="name">The name as the rule writes it.</param>
/// <param name="arguments">The argument rules.</param>
/// <param name="path">The JSON Pointer of the operation in the rule.</param>
internal sealed class OperationNode(LogicOperator definition, string name, LogicNode[] arguments, string path) : LogicNode
{
	/// <summary>Gets the operator.</summary>
	/// <value>The operator, whatever name the rule writes it under.</value>
	public LogicOperator Definition => definition;

	/// <summary>Gets the argument rules.</summary>
	/// <value>The argument rules, in order.</value>
	public IReadOnlyList<LogicNode> Arguments => arguments;

	/// <inheritdoc/>
	public override LogicValue Evaluate(LogicEvaluation evaluation)
	{
		try
		{
			evaluation.Charge();
			RuntimeHelpers.EnsureSufficientExecutionStack();
			return definition.Evaluate(arguments, evaluation);
		}
		catch (JsonLogicException exception) when (exception.Path is null)
		{
			throw LogicErrors.Locate(exception, name, path);
		}
		catch (Exception exception) when (LogicErrors.IsForeign(exception))
		{
			throw LogicErrors.Wrap(exception, name, path);
		}
	}
}
