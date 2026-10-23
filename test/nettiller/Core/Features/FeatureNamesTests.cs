// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureNames"/>: the grammar of the names that the feature model, the state sources and the inventory sources share.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureNamesTests
{
	/// <summary>
	/// Verifies that letters, digits, dots, hyphens and underscores make a valid name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("a")]
	[InlineData("Protocol.Ssh")]
	[InlineData("cisco_ios")]
	[InlineData("session-protocol")]
	[InlineData("A1.b2-c3_d4")]
	[InlineData("GoldBull.NetTiller.Protocol.Ssh")]
	public void IsValidName_WithLettersDigitsDotsHyphensAndUnderscores_ReturnsTrue(string name)
	{
		// Act
		bool valid = FeatureNames.IsValidName(name);

		// Assert
		Assert.True(valid);
	}

	/// <summary>
	/// Verifies that a name outside the grammar is refused: it is part of a configuration path and of the text of a message, so nothing else is allowed.
	/// </summary>
	/// <param name="name">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("a b")]
	[InlineData("a/b")]
	[InlineData("a:b")]
	[InlineData("a'b")]
	[InlineData("a\tb")]
	[InlineData("a\nb")]
	[InlineData("é")]
	[InlineData("a\u0000")]
	public void IsValidName_WithAnythingElse_ReturnsFalse(string? name)
	{
		// Act
		bool valid = FeatureNames.IsValidName(name);

		// Assert
		Assert.False(valid);
	}

	/// <summary>
	/// Verifies the length bound: 64 characters are valid, 65 are not.
	/// </summary>
	[Fact]
	public void IsValidName_AtTheLengthBound_ReturnsTrueAndOneMoreReturnsFalse()
	{
		// Arrange
		string atBound = new('a', 64);
		string overBound = new('a', 65);

		// Act and Assert
		Assert.True(FeatureNames.IsValidName(atBound));
		Assert.False(FeatureNames.IsValidName(overBound));
	}

	/// <summary>
	/// Verifies that a refused name is reported with fixed text that names the parameter and never repeats the value.
	/// </summary>
	[Fact]
	public void Require_WithAnInvalidName_ThrowsFixedTextThatDoesNotQuoteTheValue()
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(static () => FeatureNames.Require("bad name!", "seam"));

		// Assert
		Assert.Equal("seam", failure.ParamName);
		Assert.DoesNotContain("bad name!", failure.Message, StringComparison.Ordinal);
		Assert.Contains("seam", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a missing name is a null argument, and that a valid one passes.
	/// </summary>
	[Fact]
	public void Require_WithNullOrAValidName_ThrowsForNullAndReturnsNothingForValid()
	{
		// Act and Assert
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(static () => FeatureNames.Require(null, "owner"));
		Assert.Equal("owner", missing.ParamName);
		FeatureNames.Require("GoldBull.NetTiller.Core.Tests", "owner");
	}

	/// <summary>
	/// Verifies that the name of a type is used as it is when it follows the grammar.
	/// </summary>
	[Fact]
	public void OfType_WithAPlainTypeName_ReturnsTheSimpleName()
	{
		// Act and Assert
		Assert.Equal("String", FeatureNames.OfType(typeof(string)));
		Assert.Equal("FeatureNamesTests", FeatureNames.OfType(typeof(FeatureNamesTests)));
		Assert.Equal("Sample", FeatureNames.OfType(typeof(Outer.Sample)));
	}

	/// <summary>
	/// Verifies that a character outside the grammar in the name of a type is replaced by an underscore, so that a generic type, an array and a compiler-generated type all give a valid name.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="expected">The name that is expected.</param>
	[Theory]
	[InlineData(typeof(List<int>), "List_1")]
	[InlineData(typeof(Dictionary<string, int>), "Dictionary_2")]
	[InlineData(typeof(string[]), "String__")]
	public void OfType_WithACharacterOutsideTheGrammar_ReplacesItWithAnUnderscore(Type type, string expected)
	{
		// Act
		string name = FeatureNames.OfType(type);

		// Assert
		Assert.Equal(expected, name);
		Assert.True(FeatureNames.IsValidName(name));
	}

	/// <summary>
	/// Verifies that a name of a type that is longer than the bound is cut to it.
	/// </summary>
	[Fact]
	public void OfType_WithATypeNameOverTheBound_CutsItToTheBound()
	{
		// Act
		string name = FeatureNames.OfType(typeof(AVeryLongTypeNameThatGoesOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOn));

		// Assert
		Assert.Equal(64, name.Length);
		Assert.True(FeatureNames.IsValidName(name));
	}

	/// <summary>
	/// Verifies that a type without a name gets the fallback name, so a verb that records the type of its implementation never throws.
	/// </summary>
	[Fact]
	public void OfType_WithATypeThatHasNoName_ReturnsTheFallbackName()
	{
		// Arrange
		Type unnamed = new UnnamedType();

		// Act
		string name = FeatureNames.OfType(unnamed);

		// Assert
		Assert.Equal("implementation", name);
		Assert.True(FeatureNames.IsValidName(name));
	}

	/// <summary>
	/// Verifies that a missing type is a null argument.
	/// </summary>
	[Fact]
	public void OfType_WithNull_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureNames.OfType(null!));
	}

	/// <summary>A type whose name is empty, which no compiler produces but a custom type can report.</summary>
	private sealed class UnnamedType() : System.Reflection.TypeDelegator(typeof(object))
	{
		public override string Name => string.Empty;
	}

	private static class Outer
	{
		[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read.")]
		internal sealed class Sample;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its type is read.")]
	private sealed class AVeryLongTypeNameThatGoesOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOnAndOn;
}
