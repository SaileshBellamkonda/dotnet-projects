// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="ParsedValue"/>: the absent marker that a default value is, the four typed forms, the accessors, and the equality rules.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParsedValueTests
{
	private static ParsedValue[] OneOfEachKind() =>
	[
		ParsedValue.Absent,
		ParsedValue.FromText("1"),
		ParsedValue.FromInteger(1),
		ParsedValue.FromUnsignedInteger(1),
		ParsedValue.FromBoolean(true),
	];

	/// <summary>A default value is the absent marker, so an array of values starts out absent.</summary>
	[Fact]
	public void Default_IsTheAbsentValue()
	{
		// Arrange
		ParsedValue value = default;

		// Act & Assert
		Assert.Equal(ParsedValueKind.None, value.Kind);
		Assert.Equal(ParsedValue.Absent, value);
		Assert.Equal(ParsedValueKind.None, ParsedValue.Absent.Kind);
		Assert.Equal(0, (int)ParsedValueKind.None);
	}

	/// <summary>The absent marker has no typed form: every accessor fails and hands out an empty result.</summary>
	[Fact]
	public void Absent_HasNoTypedForm()
	{
		// Arrange
		ParsedValue value = ParsedValue.Absent;

		// Act
		bool text = value.TryGetText(out string textValue);
		bool integer = value.TryGetInteger(out long integerValue);
		bool unsigned = value.TryGetUnsignedInteger(out ulong unsignedValue);
		bool flag = value.TryGetBoolean(out bool flagValue);

		// Assert
		Assert.False(text);
		Assert.Equal(string.Empty, textValue);
		Assert.False(integer);
		Assert.Equal(0, integerValue);
		Assert.False(unsigned);
		Assert.Equal(0UL, unsignedValue);
		Assert.False(flag);
		Assert.False(flagValue);
	}

	/// <summary>A text value holds its text, including the empty text, and nothing else.</summary>
	[Theory]
	[InlineData("10.0.0.1")]
	[InlineData("")]
	[InlineData("aa:bb:cc:dd:ee:ff")]
	public void FromText_HoldsTheText(string text)
	{
		// Arrange & Act
		ParsedValue value = ParsedValue.FromText(text);

		// Assert
		Assert.Equal(ParsedValueKind.Text, value.Kind);
		Assert.True(value.TryGetText(out string held));
		Assert.Equal(text, held);
		Assert.False(value.TryGetInteger(out _));
		Assert.False(value.TryGetUnsignedInteger(out _));
		Assert.False(value.TryGetBoolean(out _));
	}

	/// <summary>A text value needs a text.</summary>
	[Fact]
	public void FromText_Null_Throws()
	{
		// Arrange, Act & Assert
		_ = Assert.Throws<ArgumentNullException>(static () => ParsedValue.FromText(null!));
	}

	/// <summary>A signed integer value holds the number exactly, over the whole range of a 64-bit integer.</summary>
	[Theory]
	[InlineData(long.MinValue)]
	[InlineData(-1L)]
	[InlineData(0L)]
	[InlineData(7L)]
	[InlineData(long.MaxValue)]
	public void FromInteger_HoldsTheNumber(long number)
	{
		// Arrange & Act
		ParsedValue value = ParsedValue.FromInteger(number);

		// Assert
		Assert.Equal(ParsedValueKind.Integer, value.Kind);
		Assert.True(value.TryGetInteger(out long held));
		Assert.Equal(number, held);
		Assert.False(value.TryGetUnsignedInteger(out _));
		Assert.False(value.TryGetBoolean(out _));
		Assert.False(value.TryGetText(out _));
	}

	/// <summary>An unsigned integer value holds the number exactly, also above the range of a signed 64-bit integer.</summary>
	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(9223372036854775808UL)]
	[InlineData(ulong.MaxValue)]
	public void FromUnsignedInteger_HoldsTheNumber(ulong number)
	{
		// Arrange & Act
		ParsedValue value = ParsedValue.FromUnsignedInteger(number);

		// Assert
		Assert.Equal(ParsedValueKind.UnsignedInteger, value.Kind);
		Assert.True(value.TryGetUnsignedInteger(out ulong held));
		Assert.Equal(number, held);
		Assert.False(value.TryGetInteger(out _));
		Assert.False(value.TryGetBoolean(out _));
		Assert.False(value.TryGetText(out _));
	}

	/// <summary>A Boolean value holds true and false, and false is not the absent marker.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FromBoolean_HoldsTheFlag(bool flag)
	{
		// Arrange & Act
		ParsedValue value = ParsedValue.FromBoolean(flag);

		// Assert
		Assert.Equal(ParsedValueKind.Boolean, value.Kind);
		Assert.True(value.TryGetBoolean(out bool held));
		Assert.Equal(flag, held);
		Assert.False(value.TryGetInteger(out _));
		Assert.False(value.TryGetUnsignedInteger(out _));
		Assert.False(value.TryGetText(out _));
		Assert.NotEqual(ParsedValue.Absent, value);
	}

	/// <summary>The same number written as an integer, an unsigned integer, a Boolean or a text is four different values.</summary>
	[Fact]
	public void Equals_SameNumberInDifferentKinds_IsFalse()
	{
		// Arrange
		ParsedValue[] values = OneOfEachKind();

		// Act & Assert
		for (int first = 0; first < values.Length; first++)
		{
			for (int second = 0; second < values.Length; second++)
			{
				Assert.Equal(first == second, values[first].Equals(values[second]));
				Assert.Equal(first == second, values[first] == values[second]);
				Assert.Equal(first != second, values[first] != values[second]);
			}
		}
	}

	/// <summary>The empty text and the number zero are not the absent marker.</summary>
	[Fact]
	public void Equals_EmptyTextAndZero_AreNotAbsent()
	{
		// Arrange, Act & Assert
		Assert.NotEqual(ParsedValue.Absent, ParsedValue.FromText(string.Empty));
		Assert.NotEqual(ParsedValue.Absent, ParsedValue.FromInteger(0));
		Assert.NotEqual(ParsedValue.Absent, ParsedValue.FromUnsignedInteger(0));
		Assert.NotEqual(ParsedValue.Absent, ParsedValue.FromBoolean(false));
	}

	/// <summary>Two values of one kind are equal when their content is equal, and the text is compared ordinally.</summary>
	[Fact]
	public void Equals_SameKindAndContent_IsTrueAndOtherContentIsFalse()
	{
		// Arrange, Act & Assert
		Assert.Equal(ParsedValue.FromText("aa"), ParsedValue.FromText("aa"));
		Assert.NotEqual(ParsedValue.FromText("aa"), ParsedValue.FromText("AA"));
		Assert.Equal(ParsedValue.FromInteger(-5), ParsedValue.FromInteger(-5));
		Assert.NotEqual(ParsedValue.FromInteger(-5), ParsedValue.FromInteger(5));
		Assert.Equal(ParsedValue.FromUnsignedInteger(ulong.MaxValue), ParsedValue.FromUnsignedInteger(ulong.MaxValue));
		Assert.NotEqual(ParsedValue.FromUnsignedInteger(1), ParsedValue.FromUnsignedInteger(2));
		Assert.Equal(ParsedValue.FromBoolean(true), ParsedValue.FromBoolean(true));
		Assert.NotEqual(ParsedValue.FromBoolean(true), ParsedValue.FromBoolean(false));
		Assert.Equal(ParsedValue.Absent, ParsedValue.Absent);
	}

	/// <summary>The object overload accepts a boxed value of the same kind and content and refuses a null or a foreign object.</summary>
	[Fact]
	public void Equals_Object_AcceptsOnlyAParsedValueWithTheSameContent()
	{
		// Arrange
		ParsedValue value = ParsedValue.FromInteger(3);

		// Act & Assert
		Assert.True(value.Equals((object)ParsedValue.FromInteger(3)));
		Assert.False(value.Equals((object)ParsedValue.FromInteger(4)));
		Assert.False(value.Equals(null));
		Assert.False(value.Equals("3"));
		Assert.False(value.Equals(3L));
	}

	/// <summary>Equal values have equal hash codes, for every kind.</summary>
	[Fact]
	public void GetHashCode_EqualValues_HaveEqualHashCodes()
	{
		// Arrange
		ParsedValue[] first = OneOfEachKind();
		ParsedValue[] second = OneOfEachKind();

		// Act & Assert
		for (int i = 0; i < first.Length; i++)
		{
			Assert.Equal(first[i].GetHashCode(), second[i].GetHashCode());
		}

		Assert.Equal(ParsedValue.FromText("x").GetHashCode(), ParsedValue.FromText(new string('x', 1)).GetHashCode());
	}

	/// <summary>The text form names the kind and never the content, because a parsed value can come from a line of device output.</summary>
	[Fact]
	public void ToString_NamesTheKindAndNotTheContent()
	{
		// Arrange, Act & Assert
		Assert.Equal("Absent", ParsedValue.Absent.ToString());
		Assert.Equal("Text", ParsedValue.FromText("hunter2").ToString());
		Assert.Equal("Integer", ParsedValue.FromInteger(1234).ToString());
		Assert.Equal("UnsignedInteger", ParsedValue.FromUnsignedInteger(1234).ToString());
		Assert.Equal("Boolean", ParsedValue.FromBoolean(true).ToString());
	}
}
