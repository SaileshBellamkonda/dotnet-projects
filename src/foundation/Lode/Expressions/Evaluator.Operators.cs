// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Text.RegularExpressions;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Serialization.Converters;

namespace GoldBull.Lode.Expressions;

/// <content>Operators, conditions and patterns.</content>
internal sealed partial class Evaluator
{
	private readonly Dictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

	private IEnumerable<object> EvaluateUnary(UnaryNode unary, Scope scope, int level)
	{
		Enter(scope, unary, 1);
		yield return Evaluate(unary.Operand, scope, level);
		LodeNode operand = _result;
		Charge(scope, _measures.Of(operand).Units);
		Count(scope, 1, unary.At);
		_result = (unary.Symbol, operand) switch
		{
			("!", LodeBoolean boolean) => new LodeBoolean(!boolean.Value),
			("-", LodeInteger integer) => new LodeInteger(-integer.Value),
			("-", LodeNumber number) => Number(scope, Negate(DecimalValue.From(number)), unary.At),
			("-", LodeDuration duration) => Duration(scope, -(BigInteger)duration.Value.Ticks, unary.At),
			_ => throw Error(scope, DiagnosticCodes.GBLD0403, unary.At, unary.Symbol, operand.Kind.ToString()),
		};
		Leave(unary, 1);
	}

	private static DecimalValue Negate(DecimalValue value)
		=> new(-value.Coefficient, value.Exponent);

	private IEnumerable<object> EvaluateConditional(ConditionalNode choice, Scope scope, int level)
	{
		Enter(scope, choice, 1);
		yield return Evaluate(choice.Condition, scope, level);
		bool condition = Boolean(scope, _result, "?", choice.At);
		Charge(scope, 0);
		yield return Evaluate(condition ? choice.WhenTrue : choice.WhenFalse, scope, level);
		Leave(choice, 1);
	}

	private static bool Boolean(Scope scope, LodeNode value, string symbol, TextPosition at)
		=> value is LodeBoolean boolean ? boolean.Value : throw Error(scope, DiagnosticCodes.GBLD0403, at, symbol, value.Kind.ToString());

	private IEnumerable<object> EvaluateBinary(BinaryNode binary, Scope scope, int level)
	{
		Enter(scope, binary, 1);
		yield return Evaluate(binary.Left, scope, level);
		LodeNode left = _result;
		bool decided = binary.Symbol switch
		{
			"&&" => !Boolean(scope, left, binary.Symbol, binary.At),
			"||" => Boolean(scope, left, binary.Symbol, binary.At),
			"??" => left is not LodeNull,
			_ => false,
		};
		if (decided)
		{
			Charge(scope, 0);
		}
		else
		{
			yield return Evaluate(binary.Right, scope, level);
			LodeNode right = _result;
			_result = Apply(scope, binary, left, right);
		}

		Leave(binary, 1);
	}

	private LodeNode Apply(Scope scope, BinaryNode binary, LodeNode left, LodeNode right)
	{
		string symbol = binary.Symbol;
		if (symbol == "??")
		{
			Charge(scope, 0);
			return right;
		}

		long read = _measures.Of(left).Units + _measures.Of(right).Units;
		Charge(scope, read);
		Count(scope, 1, binary.At);
		return symbol switch
		{
			"&&" or "||" => new LodeBoolean(Boolean(scope, right, symbol, binary.At)),
			"==" => new LodeBoolean(left.Equals(right)),
			"!=" => new LodeBoolean(!left.Equals(right)),
			"<" => new LodeBoolean(Order(scope, binary, left, right) < 0),
			"<=" => new LodeBoolean(Order(scope, binary, left, right) <= 0),
			">" => new LodeBoolean(Order(scope, binary, left, right) > 0),
			">=" => new LodeBoolean(Order(scope, binary, left, right) >= 0),
			"=~" => new LodeBoolean(Matches(scope, binary, left, right)),
			_ => Arithmetic(scope, binary, left, right),
		};
	}

	private static EvaluationException Mismatch(Scope scope, BinaryNode binary, LodeNode left, LodeNode right)
		=> Error(scope, DiagnosticCodes.GBLD0403, binary.At, binary.Symbol, left.Kind + ", " + right.Kind);

	private static int Order(Scope scope, BinaryNode binary, LodeNode left, LodeNode right)
		=> Compare(left, right) ?? throw Mismatch(scope, binary, left, right);

	/// <summary>Compares two values as the order operators do.</summary>
	/// <param name="left">The first.</param>
	/// <param name="right">The second.</param>
	/// <returns>The sign of the difference, or <see langword="null"/> for two values that have no order.</returns>
	internal static int? Compare(LodeNode left, LodeNode right)
		=> (left, right) switch
		{
			(LodeInteger or LodeNumber, LodeInteger or LodeNumber) => DecimalValue.Compare(DecimalValue.From(left), DecimalValue.From(right)),
			(LodeString first, LodeString second) => CompareByCodePoint(first.Value, second.Value),
			(LodeDuration first, LodeDuration second) => first.Value.CompareTo(second.Value),
			(LodeDate first, LodeDate second) => first.Value.CompareTo(second.Value),
			(LodeTime first, LodeTime second) => first.Value.CompareTo(second.Value),
			(LodeTimestamp first, LodeTimestamp second) => first.Value.UtcTicks.CompareTo(second.Value.UtcTicks),
			_ => null,
		};

	private static int CompareByCodePoint(string first, string second)
	{
		int shared = first.AsSpan().CommonPrefixLength(second);
		if (shared == first.Length || shared == second.Length)
		{
			return first.Length.CompareTo(second.Length);
		}

		// A surrogate stands for a code point above every code unit that is none.
		static int Rank(char unit) => char.IsSurrogate(unit) ? unit + 0x10000 : unit;
		return Rank(first[shared]).CompareTo(Rank(second[shared]));
	}

	private LodeNode Arithmetic(Scope scope, BinaryNode binary, LodeNode left, LodeNode right)
		=> (binary.Symbol, left, right) switch
		{
			(_, LodeInteger first, LodeInteger second) => Integers(scope, binary, first.Value, second.Value),
			(_, LodeInteger or LodeNumber, LodeInteger or LodeNumber) => Numbers(scope, binary, DecimalValue.From(left), DecimalValue.From(right)),
			("+", LodeString first, LodeString second) => Join(scope, binary.At, [first.Value, second.Value], string.Empty),
			("+", LodeList first, LodeList second) => Concatenate(scope, binary.At, first, second),
			("+", LodeDuration first, LodeDuration second) => Duration(scope, (BigInteger)first.Value.Ticks + second.Value.Ticks, binary.At),
			("-", LodeDuration first, LodeDuration second) => Duration(scope, (BigInteger)first.Value.Ticks - second.Value.Ticks, binary.At),
			("*", LodeDuration first, LodeInteger or LodeNumber) => Scale(scope, binary, first.Value.Ticks, DecimalValue.From(right)),
			("*", LodeInteger or LodeNumber, LodeDuration second) => Scale(scope, binary, second.Value.Ticks, DecimalValue.From(left)),
			("/", LodeDuration first, LodeInteger or LodeNumber) => Share(scope, binary, first.Value.Ticks, DecimalValue.From(right)),
			("/", LodeDuration first, LodeDuration second) => Ratio(scope, binary, first.Value.Ticks, second.Value.Ticks),
			("+", LodeTimestamp first, LodeDuration second) => Shift(scope, binary, first.Value, second.Value.Ticks),
			("-", LodeTimestamp first, LodeDuration second) => Shift(scope, binary, first.Value, -(BigInteger)second.Value.Ticks),
			("-", LodeTimestamp first, LodeTimestamp second) => Duration(scope, (BigInteger)first.Value.UtcTicks - second.Value.UtcTicks, binary.At),
			_ => throw Mismatch(scope, binary, left, right),
		};

	private static EvaluationException Fault(Scope scope, TextPosition at, string reason)
		=> Error(scope, DiagnosticCodes.GBLD0407, at, reason);

	private EvaluationException TooLong(Scope scope, TextPosition at)
		=> Error(scope, DiagnosticCodes.GBLD0015, at, Text(Limits.MaxNumberChars));

	private LodeInteger Integers(Scope scope, BinaryNode binary, BigInteger left, BigInteger right)
	{
		if (binary.Symbol is "/" or "%" && right.IsZero)
		{
			throw Fault(scope, binary.At, "division by zero");
		}

		// A digit holds less than four bits, so a product this long is refused before it is made.
		if (binary.Symbol == "*" && left.GetBitLength() + right.GetBitLength() - 2 > 4L * Limits.MaxNumberChars)
		{
			throw TooLong(scope, binary.At);
		}

		BigInteger result = binary.Symbol switch
		{
			"+" => left + right,
			"-" => left - right,
			"*" => left * right,
			"/" => BigInteger.Divide(left, right),
			_ => BigInteger.Remainder(left, right),
		};
		return result.GetBitLength() <= 4L * Limits.MaxNumberChars && result.ToString(CultureInfo.InvariantCulture).Length <= Limits.MaxNumberChars
			? new LodeInteger(result)
			: throw TooLong(scope, binary.At);
	}

	private LodeNumber Numbers(Scope scope, BinaryNode binary, DecimalValue left, DecimalValue right)
	{
		if (binary.Symbol is "/" or "%" && right.Coefficient.IsZero)
		{
			throw Fault(scope, binary.At, "division by zero");
		}

		int limit = Limits.MaxNumberChars;
		DecimalValue? result = binary.Symbol switch
		{
			"+" => DecimalValue.Add(left, right, limit),
			"-" => DecimalValue.Add(left, Negate(right), limit),
			"*" => new DecimalValue(left.Coefficient * right.Coefficient, left.Exponent + right.Exponent),
			"/" => DecimalValue.Divide(left, right),
			_ => DecimalValue.Remainder(left, right, limit),
		};
		return result is { } value ? Number(scope, value, binary.At) : throw TooLong(scope, binary.At);
	}

	private LodeNumber Number(Scope scope, DecimalValue value, TextPosition at)
		=> value.Format(Limits.MaxNumberChars) is { } text ? new LodeNumber(text) : throw TooLong(scope, at);

	private static LodeDuration Duration(Scope scope, BigInteger ticks, TextPosition at)
		=> ticks >= long.MinValue && ticks <= long.MaxValue
			? new LodeDuration(TimeSpan.FromTicks((long)ticks))
			: throw Fault(scope, at, "out of range");

	// Ticks times a decimal: the digits of the exponent are bounded before they are used.
	private static LodeDuration Scale(Scope scope, BinaryNode binary, long ticks, DecimalValue factor)
	{
		BigInteger product = factor.Coefficient * ticks;
		if (product.IsZero)
		{
			return Duration(scope, BigInteger.Zero, binary.At);
		}

		if (factor.Exponent.Sign >= 0)
		{
			return factor.Exponent <= 19
				? Duration(scope, product * BigInteger.Pow(10, (int)factor.Exponent), binary.At)
				: throw Fault(scope, binary.At, "out of range");
		}

		return Whole(scope, binary, product, -factor.Exponent);
	}

	private static LodeDuration Share(Scope scope, BinaryNode binary, long ticks, DecimalValue divisor)
	{
		if (divisor.Coefficient.IsZero)
		{
			throw Fault(scope, binary.At, "division by zero");
		}

		if (ticks == 0)
		{
			return Duration(scope, BigInteger.Zero, binary.At);
		}

		if (divisor.Exponent.Sign > 0)
		{
			return divisor.Exponent <= 19
				? Exact(scope, binary, ticks, divisor.Coefficient * BigInteger.Pow(10, (int)divisor.Exponent))
				: throw Fault(scope, binary.At, "not a whole number of ticks");
		}

		return -divisor.Exponent <= 19 + DecimalValue.Digits(divisor.Coefficient)
			? Exact(scope, binary, ticks * BigInteger.Pow(10, (int)-divisor.Exponent), divisor.Coefficient)
			: throw Fault(scope, binary.At, "out of range");
	}

	private static LodeDuration Whole(Scope scope, BinaryNode binary, BigInteger product, BigInteger fraction)
		=> fraction <= DecimalValue.Digits(product)
			? Exact(scope, binary, product, BigInteger.Pow(10, (int)fraction))
			: throw Fault(scope, binary.At, "not a whole number of ticks");

	private static LodeDuration Exact(Scope scope, BinaryNode binary, BigInteger dividend, BigInteger divisor)
	{
		BigInteger quotient = BigInteger.DivRem(dividend, divisor, out BigInteger rest);
		return rest.IsZero ? Duration(scope, quotient, binary.At) : throw Fault(scope, binary.At, "not a whole number of ticks");
	}

	private LodeNumber Ratio(Scope scope, BinaryNode binary, long ticks, long divisor)
		=> divisor != 0
			? Number(scope, DecimalValue.Divide(new(ticks, BigInteger.Zero), new(divisor, BigInteger.Zero)), binary.At)
			: throw Fault(scope, binary.At, "division by zero");

	private static LodeTimestamp Shift(Scope scope, BinaryNode binary, DateTimeOffset value, BigInteger ticks)
	{
		BigInteger utc = value.UtcTicks + ticks;
		BigInteger local = utc + value.Offset.Ticks;
		BigInteger last = DateTime.MaxValue.Ticks;
		return utc >= 0 && utc <= last && local >= 0 && local <= last
			? new LodeTimestamp(new DateTimeOffset((long)local, value.Offset))
			: throw Fault(scope, binary.At, "out of range");
	}

	private LodeList Concatenate(Scope scope, TextPosition at, LodeList left, LodeList right)
	{
		Count(scope, (long)left.Items.Count + right.Items.Count, at);
		return new LodeList([.. left.Items, .. right.Items]);
	}

	// The size is checked before the pattern reaches the engine, and the work of matching before it is done.
	private bool Matches(Scope scope, BinaryNode binary, LodeNode left, LodeNode right)
	{
		if (left is not LodeString input || right is not LodeString pattern)
		{
			throw Mismatch(scope, binary, left, right);
		}

		TextPosition at = binary.RightBegin;
		if (Encoding.UTF8.GetByteCount(pattern.Value) > Limits.MaxPatternBytes)
		{
			throw Error(scope, DiagnosticCodes.GBLD0022, at, Text(Limits.MaxPatternBytes));
		}

		long size = PatternSize.Measure(pattern.Value, ignoreWhitespace: false, Limits.MaxPatternSize);
		if (size > Limits.MaxPatternSize)
		{
			throw Error(scope, DiagnosticCodes.GBLD0026, at, Text(Limits.MaxPatternSize));
		}

		if (!_patterns.TryGetValue(pattern.Value, out Regex? expression))
		{
			if (_patterns.Count >= Limits.MaxPatterns)
			{
				throw Error(scope, DiagnosticCodes.GBLD0027, at, Text(Limits.MaxPatterns));
			}

			ChargeSteps(scope, size);
			expression = Compile(scope, pattern.Value, at);
			_patterns.Add(pattern.Value, expression);
		}

		long blocks = (Encoding.UTF8.GetByteCount(input.Value) + 63L) / 64;
		ChargeSteps(scope, 1 + (blocks * ((size + 63) / 64)));
		return expression.IsMatch(input.Value);
	}

	private static Regex Compile(Scope scope, string pattern, TextPosition at)
	{
		try
		{
#pragma warning disable MA0009 // Matching without backtracking is linear, and the steps bound the input and the size.
			return new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
#pragma warning restore MA0009
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			throw Error(scope, DiagnosticCodes.GBLD0412, at, DiagnosticFactory.Clean(pattern, 80));
		}
	}
}
