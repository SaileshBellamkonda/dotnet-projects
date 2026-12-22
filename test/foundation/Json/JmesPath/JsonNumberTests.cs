// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the exact comparison, rounding and writing of numbers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonNumberTests
{
	[Theory]
	[InlineData("1", "1.0", 0)]
	[InlineData("100", "1e2", 0)]
	[InlineData("-0", "0.000", 0)]
	[InlineData("0.5", "5E-1", 0)]
	[InlineData("9007199254740993", "9007199254740992", 1)]
	[InlineData("0.1000000000000000001", "0.1", 1)]
	[InlineData("-1", "1", -1)]
	[InlineData("-2", "-1", -1)]
	[InlineData("10", "9", 1)]
	[InlineData("1e400", "1e399", 1)]
	[InlineData("1e999999999", "1e999999998", 1)]
	[InlineData("1e-999999999", "0", 1)]
	[InlineData("1e999999999999999", "1e999999999999998", 1)]
	[InlineData("1e1000000000000000", "1e999999999999999", 1)]
	[InlineData("1e-1000000000000000", "1e-999999999999999", -1)]
	[InlineData("12", "123", -1)]
	public void Compare_ShouldOrderByValue(string left, string right, int expected)
	{
		Assert.Equal(expected, Math.Sign(JsonNumber.Compare(left, right)));
		Assert.Equal(-expected, Math.Sign(JsonNumber.Compare(right, left)));
	}

	/// <summary>Numbers whose exponent is beyond the limit are refused, never ordered as if they were equal.</summary>
	[Theory]
	[InlineData("1e1000000000000001", "1e1000000000000000")]
	[InlineData("1e99999999999999999999999", "1e99999999999999999999998")]
	[InlineData("1e-1000000000000001", "0")]
	[InlineData("5", "1E+99999999999999999999")]
	public void Compare_OfAnExponentBeyondTheLimit_ShouldBeRefused(string left, string right)
	{
		Assert.Equal(JmesPathErrorType.InvalidValue, Assert.Throws<JmesPathException>(() => JsonNumber.Compare(left, right)).ErrorType);
		Assert.Equal(JmesPathErrorType.InvalidValue, Assert.Throws<JmesPathException>(() => JsonNumber.Compare(right, left)).ErrorType);
	}

	[Theory]
	[InlineData("2.5", "3", "2")]
	[InlineData("-2.5", "-2", "-3")]
	[InlineData("0.5", "1", "0")]
	[InlineData("-0.5", "0", "-1")]
	[InlineData("99.5", "100", "99")]
	[InlineData("1e-5", "1", "0")]
	[InlineData("12345678901234567890.5", "12345678901234567891", "12345678901234567890")]
	[InlineData("7", "7", "7")]
	[InlineData("1.0e1", "1.0e1", "1.0e1")]
	[InlineData("1e400", "1e400", "1e400")]
	public void CeilingAndFloor_ShouldBeExact(string number, string ceiling, string floor)
	{
		Assert.Equal(ceiling, JsonNumber.Ceiling(number));
		Assert.Equal(floor, JsonNumber.Floor(number));
	}

	[Theory]
	[InlineData("5", true, 5)]
	[InlineData("-5.0", true, -5)]
	[InlineData("1e3", true, 1000)]
	[InlineData("0", true, 0)]
	[InlineData("-0", true, 0)]
	[InlineData("1e300", true, int.MaxValue)]
	[InlineData("-1e300", true, -int.MaxValue)]
	[InlineData("99999999999999999999", true, int.MaxValue)]
	[InlineData("1.5", false, 0)]
	[InlineData("1e-3", false, 0)]
	public void TryGetInteger_ShouldReadAnIntegerAndSaturate(string number, bool expected, int value)
	{
		Assert.Equal(expected, JsonNumber.TryGetInteger(number, out int actual));
		Assert.Equal(value, actual);
	}

	[Theory]
	[InlineData(2, "2")]
	[InlineData(-0.0, "0")]
	[InlineData(0.5, "0.5")]
	[InlineData(9007199254740992, "9007199254740992")]
	[InlineData(9007199254740994, "9007199254740994")]
	[InlineData(1e20, "1E+20")]
	[InlineData(0.30000000000000004, "0.30000000000000004")]
	public void Format_ShouldWriteTheShortestText(double number, string expected)
	{
		Assert.Equal(expected, JsonNumber.Format(number));
	}

	/// <summary>Numbers have one key exactly when they compare as equal.</summary>
	[Theory]
	[InlineData("1", "1.0", true)]
	[InlineData("1", "1e0", true)]
	[InlineData("100", "1E+2", true)]
	[InlineData("0", "-0", true)]
	[InlineData("0.0", "0e5", true)]
	[InlineData("-1.50", "-15e-1", true)]
	[InlineData("1", "-1", false)]
	[InlineData("1", "10", false)]
	[InlineData("0.1", "1", false)]
	[InlineData("12345678901234567890", "12345678901234567891", false)]
	public void Key_ShouldBeTheSameExactlyForEqualNumbers(string left, string right, bool equal)
	{
		Assert.Equal(equal, JsonNumber.Compare(left, right) == 0);
		Assert.Equal(equal, JsonNumber.Key(left) == JsonNumber.Key(right));
	}
}
