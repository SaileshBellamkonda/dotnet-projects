// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Operators: logic, comparisons and arithmetic.
/// </content>
internal sealed partial class Evaluator
{
	private Value EvaluateOr(OrNode or, Value current, Scope? scope)
	{
		Value value = Value.Null;
		foreach (SyntaxNode operand in or.Operands)
		{
			value = Evaluate(operand, current, scope);
			if (IsTruthy(value))
			{
				break;
			}
		}

		return value;
	}

	private Value EvaluateAnd(AndNode and, Value current, Scope? scope)
	{
		Value value = Value.Null;
		foreach (SyntaxNode operand in and.Operands)
		{
			value = Evaluate(operand, current, scope);
			if (!IsTruthy(value))
			{
				break;
			}
		}

		return value;
	}

	private Value Compare(ComparisonNode comparison, Value current, Scope? scope)
	{
		Value left = Evaluate(comparison.First, current, scope);
		foreach (ComparisonStep step in comparison.Steps)
		{
			left = Compare(step.Operator, left, Evaluate(step.Operand, current, scope));
		}

		return left;
	}

	private Value Compare(ComparisonOperator @operator, Value left, Value right)
	{
		if (@operator is ComparisonOperator.Equal or ComparisonOperator.NotEqual)
		{
			return Value.Boolean(AreEqual(left, right) == (@operator is ComparisonOperator.Equal));
		}

		// Only two numbers or two strings have an order.
		int order;
		if (left.Kind is ValueKind.Number && right.Kind is ValueKind.Number)
		{
			order = JsonNumber.Compare(Text(left), Text(right));
		}
		else if (left.Kind is ValueKind.String && right.Kind is ValueKind.String)
		{
			order = CompareCodePoints(Text(left), Text(right));
		}
		else
		{
			return Value.Null;
		}

		return Value.Boolean(@operator switch
		{
			ComparisonOperator.Less => order < 0,
			ComparisonOperator.LessOrEqual => order <= 0,
			ComparisonOperator.Greater => order > 0,
			_ => order >= 0,
		});
	}

	private Value Calculate(ArithmeticNode arithmetic, Value current, Scope? scope)
	{
		Value left = Evaluate(arithmetic.First, current, scope);
		foreach (ArithmeticStep step in arithmetic.Steps)
		{
			left = Calculate(step.Operator, left, Evaluate(step.Operand, current, scope));
		}

		return left;
	}

	private Value Calculate(ArithmeticOperator @operator, Value left, Value right)
	{
		if (left.Kind is not ValueKind.Number || right.Kind is not ValueKind.Number)
		{
			return Value.Null;
		}

		double x = Operand(left);
		double y = Operand(right);
		if (y == 0 && @operator is ArithmeticOperator.Divide or ArithmeticOperator.IntegerDivide or ArithmeticOperator.Modulo)
		{
			throw JmesPathErrors.NotANumber("Division by zero.");
		}

		return Computed(@operator switch
		{
			ArithmeticOperator.Add => x + y,
			ArithmeticOperator.Subtract => x - y,
			ArithmeticOperator.Multiply => x * y,
			ArithmeticOperator.Divide => x / y,
			ArithmeticOperator.IntegerDivide => Math.Truncate(x / y),
			_ => x % y,
		});
	}

	private Value Sign(Value value, bool negate)
		=> value.Kind is not ValueKind.Number ? Value.Null : Computed(negate ? -Operand(value) : Operand(value));

	/// <summary>
	/// Reads a number for arithmetic.
	/// </summary>
	/// <param name="number">A number.</param>
	/// <returns>The number.</returns>
	/// <exception cref="JmesPathException">Thrown when the number is out of the range of a <see cref="double"/>.</exception>
	public double Operand(Value number)
	{
		double value = JsonNumber.ToDouble(Text(number));
		return double.IsFinite(value) ? value : throw JmesPathErrors.NotANumber("A number is out of the range of arithmetic.");
	}

	/// <summary>
	/// Makes the result of arithmetic.
	/// </summary>
	/// <param name="number">The result.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown when the result is not a finite number.</exception>
	public static Value Computed(double number)
		=> double.IsFinite(number)
			? Value.Number(JsonNumber.Format(number))
			: throw JmesPathErrors.NotANumber("The result of arithmetic is out of range.");
}
