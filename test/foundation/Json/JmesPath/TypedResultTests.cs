// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Json.Internal;
using GoldBull.Json.JmesPath;

namespace GoldBull.Json.Tests.JmesPath;

/// <summary>
/// Reading a result as a value. A result is read as the type it has: nothing is converted from another JSON type, a number
/// is an integer by its value and not by its spelling, and <see cref="decimal"/> takes no number it would have to round.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded sequence, so that a failure reproduces.")]
public sealed class TypedResultTests
{
	private static readonly JmesPathExpression Current = JmesPathExpression.Parse("@");

	private static JsonNode? Node(string json)
		=> JsonNode.Parse(json);

	// The call forms an application writes. Overloads that differ by the out type alone would not compile here.
	[Fact]
	public void EveryMethod_ShouldTakeOutVarAndDiscard()
	{
		JsonNode? document = Node("1");

		Assert.False(Current.TryEvaluateString(document, out var text));
		Assert.False(Current.TryEvaluateBoolean(document, out var flag));
		Assert.True(Current.TryEvaluateInt32(document, out var small));
		Assert.True(Current.TryEvaluateInt64(document, out var large));
		Assert.True(Current.TryEvaluateDouble(document, out var number));
		Assert.True(Current.TryEvaluateDecimal(document, out var exact));
		Assert.False(Current.TryEvaluateString(document, out _));
		Assert.False(Current.TryEvaluateBoolean(document, out _));
		Assert.True(Current.TryEvaluateInt32(document, out _));
		Assert.True(Current.TryEvaluateInt64(document, out _));
		Assert.True(Current.TryEvaluateDouble(document, out _));
		Assert.True(Current.TryEvaluateDecimal(document, out _));
		Assert.Equal((null, false, 1, 1L, 1d, 1m), (text, flag, small, large, number, exact));
	}

	[Fact]
	public void AStringAndABoolean_ShouldBeReadAsThemselves()
	{
		Assert.True(JmesPathExpression.Parse("name").TryEvaluateString(Node("""{"name":"ann"}"""), out string? name));
		Assert.Equal("ann", name);
		Assert.True(Current.TryEvaluateBoolean(Node("true"), out bool yes));
		Assert.True(Current.TryEvaluateBoolean(Node("false"), out bool no));
		Assert.Equal((true, false), (yes, no));
	}

	[Theory]
	[InlineData("1", 1)]
	[InlineData("-0", 0)]
	[InlineData("1.0", 1)]
	[InlineData("1e2", 100)]
	[InlineData("100e-2", 1)]
	[InlineData("-2147483648", int.MinValue)]
	[InlineData("2147483647", int.MaxValue)]
	public void Int32_OfAnIntegralNumber_ShouldBeItsValue(string json, int expected)
	{
		Assert.True(Current.TryEvaluateInt32(Node(json), out int value));
		Assert.Equal(expected, value);
	}

	[Theory]
	[InlineData("1.5")]
	[InlineData("2147483648")]
	[InlineData("-2147483649")]
	[InlineData("\"1\"")]
	[InlineData("true")]
	[InlineData("null")]
	[InlineData("[1]")]
	[InlineData("{}")]
	public void Int32_OfAnythingElse_ShouldFail(string json)
	{
		Assert.False(Current.TryEvaluateInt32(Node(json), out int value));
		Assert.Equal(0, value);
	}

	[Theory]
	[InlineData("2147483648", 2147483648L)]
	[InlineData("9007199254740993", 9007199254740993L)]
	[InlineData("9223372036854775807", long.MaxValue)]
	[InlineData("-9223372036854775808", long.MinValue)]
	[InlineData("12.30e1", 123L)]
	public void Int64_OfAnIntegralNumber_ShouldBeExact(string json, long expected)
	{
		Assert.True(Current.TryEvaluateInt64(Node(json), out long value));
		Assert.Equal(expected, value);
	}

	[Theory]
	[InlineData("9223372036854775808")]
	[InlineData("-9223372036854775809")]
	[InlineData("1e30")]
	[InlineData("9007199254740992.5")]
	public void Int64_OfANumberItCannotHold_ShouldFail(string json)
		=> Assert.False(Current.TryEvaluateInt64(Node(json), out _));

	// The expectations are written as C# literals of the same numbers.
	[Fact]
	public void Decimal_ShouldBeExact()
	{
		(string Json, decimal Value)[] cases =
		[
			("0.1", 0.1m), ("-0", 0m), ("1.5e3", 1500m), ("0e999999999999999999999", 0m),
			("1.0000000000000000000000000000000000", 1m),
			("79228162514264337593543950335", decimal.MaxValue), ("-79228162514264337593543950335", decimal.MinValue),
			("1e-28", 0.0000000000000000000000000001m), ("1.2345678901234567890123456789", 1.2345678901234567890123456789m),
		];

		foreach ((string json, decimal expected) in cases)
		{
			Assert.True(Current.TryEvaluateDecimal(Node(json), out decimal value), json);
			Assert.Equal(expected, value);
		}
	}

	[Theory]
	[InlineData("79228162514264337593543950336")]
	[InlineData("1e400")]
	[InlineData("1e-29")]
	[InlineData("0.10000000000000000000000000000000001")]
	[InlineData("7.9228162514264337593543950336")]
	[InlineData("\"1\"")]
	public void Decimal_OfANumberItWouldHaveToRound_ShouldFail(string json)
		=> Assert.False(Current.TryEvaluateDecimal(Node(json), out _));

	// A double is the nearest one, so digits may be lost; only a number beyond its range fails.
	[Fact]
	public void Double_ShouldBeTheNearestFiniteValue()
	{
		Assert.True(Current.TryEvaluateDouble(Node("9007199254740993"), out double rounded));
		Assert.True(Current.TryEvaluateDouble(Node("1e-999999999999999999999"), out double tiny));
		Assert.Equal((9007199254740992d, 0d), (rounded, tiny));
		Assert.False(Current.TryEvaluateDouble(Node("1e400"), out _));
		Assert.False(Current.TryEvaluateDouble(Node("-1e999999999999999999999"), out _));
	}

	// The sign of zero is kept, as JsonElement.GetDouble keeps it, also for a number too small for a double.
	[Theory]
	[InlineData("-0", true)]
	[InlineData("-0.0", true)]
	[InlineData("-0e5", true)]
	[InlineData("-1e-400", true)]
	[InlineData("0", false)]
	[InlineData("1e-400", false)]
	public void Double_OfAZero_ShouldKeepItsSign(string json, bool negative)
	{
		Assert.True(Current.TryEvaluateDouble(Node(json), out double value));
		Assert.Equal((0d, negative), (value, double.IsNegative(value)));
	}

	// Numbers that would take a huge integer to write out are judged from their digit text.
	[Fact]
	public void ANumberWithAHugeExponentOrMillionsOfDigits_ShouldBeReadWithoutExpandingIt()
	{
		const int MANY = 2_000_000;
		JsonNode huge = Node("1e999999999999999999999")!;
		JsonNode longInteger = Node("1" + new string('0', MANY))!;
		JsonNode longOne = Node("1" + new string('0', MANY) + "e-" + MANY.ToString(CultureInfo.InvariantCulture))!;
		JsonNode longFraction = Node("0." + new string('0', MANY) + "1")!;

		Assert.False(ResultReader.TryReadInt64(huge, out _));
		Assert.False(ResultReader.TryReadDecimal(huge, out _));
		Assert.False(ResultReader.TryReadInt64(longInteger, out _));
		Assert.False(ResultReader.TryReadDecimal(longInteger, out _));
		Assert.False(ResultReader.TryReadDouble(longInteger, out _));
		Assert.True(ResultReader.TryReadInt32(longOne, out int one));
		Assert.Equal(1, one);
		Assert.False(ResultReader.TryReadInt32(longFraction, out _));
		Assert.False(ResultReader.TryReadDecimal(longFraction, out _));
		Assert.True(ResultReader.TryReadDouble(longFraction, out double zero));
		Assert.Equal(0d, zero);
	}

	// A custom operator, or data built in code, can give a node that holds any CLR value. It is read as the JSON it writes.
	[Fact]
	public void AClrNumber_ShouldBeReadFromItsJsonText()
	{
		Assert.True(ResultReader.TryReadDecimal(JsonValue.Create(0.1f), out decimal tenth));
		Assert.True(ResultReader.TryReadDouble(JsonValue.Create(1.5f), out double half));
		Assert.True(ResultReader.TryReadInt32(JsonValue.Create(2.00m), out int two));
		Assert.True(ResultReader.TryReadInt64(JsonValue.Create(ulong.MinValue), out long zero));
		Assert.False(ResultReader.TryReadInt64(JsonValue.Create(ulong.MaxValue), out _));
		Assert.False(ResultReader.TryReadInt32(JsonValue.Create(1.5f), out _));
		Assert.False(ResultReader.TryReadString(JsonValue.Create(1), out _));
		Assert.Equal((0.1m, 1.5d, 2, 0L), (tenth, half, two, zero));
	}

	[Fact]
	public void AClrValueThatIsAStringInJson_ShouldBeReadAsOne()
	{
		JsonNode?[] nodes =
		[
			JsonValue.Create(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)), JsonValue.Create('x'),
			JsonValue.Create(new Guid("11111111-2222-3333-4444-555555555555")), JsonValue.Create("text"),
		];
		string[] expected = ["2026-01-02T03:04:05Z", "x", "11111111-2222-3333-4444-555555555555", "text"];

		for (int index = 0; index < nodes.Length; index++)
		{
			Assert.True(ResultReader.TryReadString(nodes[index], out string? value));
			Assert.Equal(expected[index], value);
			Assert.False(ResultReader.TryReadDouble(nodes[index], out _));
		}
	}

	// NaN and the infinities are no JSON numbers: they are nothing, and reading them does not throw.
	[Fact]
	public void AClrValueThatIsNoJsonValue_ShouldFailWithoutThrowing()
	{
		foreach (JsonNode? node in (JsonNode?[])[JsonValue.Create(double.NaN), JsonValue.Create(float.PositiveInfinity), JsonValue.Create(double.NegativeInfinity)])
		{
			Assert.False(ResultReader.TryReadString(node, out _));
			Assert.False(ResultReader.TryReadBoolean(node, out _));
			Assert.False(ResultReader.TryReadInt32(node, out _));
			Assert.False(ResultReader.TryReadInt64(node, out _));
			Assert.False(ResultReader.TryReadDouble(node, out _));
			Assert.False(ResultReader.TryReadDecimal(node, out _));
		}
	}

	// False is about the type of the result. An expression that cannot be evaluated still throws.
	[Fact]
	public void AnEvaluationError_ShouldStillBeThrown()
		=> Assert.Throws<JmesPathException>(() => JmesPathExpression.Parse("abs(@)").TryEvaluateInt32(Node("\"a\""), out _));

	// The oracle reads the digit text with BigInteger alone: a number is Mantissa times ten to the power Exponent.
	[Fact]
	public void RandomNumbers_ShouldBeReadAsAnExactOracleReadsThem()
	{
		Random random = new(8259);
		for (int round = 0; round < 500; round++)
		{
			string json = Number(random);
			JsonNode? document = Node(json);
			string written = Current.Evaluate(document)!.ToJsonString();
			(BigInteger mantissa, int exponent) = Exact(written);
			string what = $"round {round}: {json}";

			// The value as a fraction.
			BigInteger numerator = mantissa * BigInteger.Pow(10, Math.Max(exponent, 0));
			BigInteger denominator = BigInteger.Pow(10, Math.Max(-exponent, 0));
			bool integral = (numerator % denominator).IsZero;
			BigInteger whole = numerator / denominator;

			Assert.True(Current.TryEvaluateInt32(document, out int small) == (integral && whole >= int.MinValue && whole <= int.MaxValue), what);
			Assert.True(Current.TryEvaluateInt64(document, out long large) == (integral && whole >= long.MinValue && whole <= long.MaxValue), what);
			if (integral && whole >= long.MinValue && whole <= long.MaxValue)
			{
				Assert.True(large == whole && (whole < int.MinValue || whole > int.MaxValue || small == whole), what);
			}

			// decimal is a whole number below 2^96 with its point moved up to 28 places.
			bool exact = false;
			for (int scale = 0; scale <= 28 && !exact; scale++)
			{
				BigInteger shifted = numerator * BigInteger.Pow(10, scale);
				exact = (shifted % denominator).IsZero && BigInteger.Abs(shifted / denominator) < BigInteger.One << 96;
			}

			Assert.True(Current.TryEvaluateDecimal(document, out decimal value) == exact, what);
			if (exact)
			{
				int[] bits = decimal.GetBits(value);
				BigInteger coefficient = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
				coefficient = bits[3] < 0 ? -coefficient : coefficient;
				Assert.True(coefficient * denominator == numerator * BigInteger.Pow(10, (bits[3] >> 16) & 0xFF), what);
			}

			// Half way between the largest double and the next power of two is where rounding reaches infinity.
			bool finite = BigInteger.Abs(numerator) < ((BigInteger.One << 1024) - (BigInteger.One << 970)) * denominator;
			Assert.True(Current.TryEvaluateDouble(document, out double nearest) == finite, what);
			if (finite)
			{
				Assert.True(double.IsNegative(nearest) == written.StartsWith('-'), what);
				BigInteger distance = Distance(numerator, denominator, nearest);
				Assert.True(double.IsInfinity(Math.BitIncrement(nearest)) || distance <= Distance(numerator, denominator, Math.BitIncrement(nearest)), what);
				Assert.True(double.IsInfinity(Math.BitDecrement(nearest)) || distance <= Distance(numerator, denominator, Math.BitDecrement(nearest)), what);
			}
		}
	}

	// Integers around the limits of int, long and decimal, fractions, and exponents up to ones far beyond every type.
	private static string Number(Random random)
	{
		string[] edges = ["2147483647", "2147483648", "9007199254740993", "9223372036854775807", "9223372036854775808", "79228162514264337593543950335", "17976931348623157"];
		string digits = random.Next(2) == 0
			? edges[random.Next(edges.Length)]
			: string.Concat(Enumerable.Range(0, random.Next(1, 35)).Select(_ => (char)('0' + random.Next(10)))).TrimStart('0');
		digits = digits.Length == 0 ? "0" : digits;
		string sign = random.Next(2) == 0 ? "-" : string.Empty;
		string fraction = random.Next(3) == 0 ? "." + new string('0', random.Next(30)) + random.Next(10).ToString(CultureInfo.InvariantCulture) : string.Empty;
		int exponent = random.Next(6) switch
		{
			0 => random.Next(-40, 40),
			1 => random.Next(290, 320),
			2 => random.Next(-400, 400),
			3 => random.Next(2) == 0 ? 5_000 : -5_000,
			_ => 0,
		};

		return sign + digits + fraction + (exponent == 0 ? string.Empty : "e" + exponent.ToString(CultureInfo.InvariantCulture));
	}

	private static (BigInteger Mantissa, int Exponent) Exact(string number)
	{
		int e = number.IndexOfAny(['e', 'E']);
		string mantissa = e < 0 ? number : number[..e];
		int exponent = e < 0 ? 0 : int.Parse(number.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
		int point = mantissa.IndexOf('.', StringComparison.Ordinal);
		return point < 0
			? (BigInteger.Parse(mantissa, CultureInfo.InvariantCulture), exponent)
			: (BigInteger.Parse(mantissa.Remove(point, 1), CultureInfo.InvariantCulture), exponent - (mantissa.Length - point - 1));
	}

	// |numerator / denominator - value|, times the denominator and 2^1074, which makes every double a whole number.
	private static BigInteger Distance(BigInteger numerator, BigInteger denominator, double value)
	{
		long bits = BitConverter.DoubleToInt64Bits(value);
		int biased = (int)((bits >> 52) & 0x7FF);
		BigInteger magnitude = biased == 0 ? bits & 0xFFFFFFFFFFFFF : (BigInteger)((bits & 0xFFFFFFFFFFFFF) | (1L << 52)) << (biased - 1);
		BigInteger scaled = bits < 0 ? -magnitude : magnitude;
		return BigInteger.Abs((numerator << 1074) - (scaled * denominator));
	}
}
