// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of <see cref="FeatureNames"/> as a package outside NetTiller uses it: a package gives its sources and its items a name that the feature log accepts, refuses a name that it does not accept with fixed text, and derives a key from the type of
/// an implementation.
/// </summary>
public sealed class AcmeNamesTests
{
	/// <summary>
	/// Verifies which texts are usable as a name: one to 64 letters, digits, dots, hyphens and underscores.
	/// </summary>
	/// <param name="name">The text.</param>
	/// <param name="expected">Whether the text is usable.</param>
	[Theory]
	[InlineData("acme", true)]
	[InlineData("GoldBull.NetTiller.Acme.Tests", true)]
	[InlineData("a-b_c.d9", true)]
	[InlineData("", false)]
	[InlineData(null, false)]
	[InlineData("two words", false)]
	[InlineData("pack/segment", false)]
	[InlineData("quote'", false)]
	public void IsValidName_TellsTheNamesTheLogAccepts(string? name, bool expected) => Assert.Equal(expected, FeatureNames.IsValidName(name));

	/// <summary>
	/// Verifies that a name of 64 characters is usable and a name of 65 is not.
	/// </summary>
	[Fact]
	public void IsValidName_AcceptsTheLongestNameAndRefusesTheNextLength()
	{
		// Arrange
		string longest = new('a', 64);
		string tooLong = new('a', 65);

		// Act
		bool atTheLimit = FeatureNames.IsValidName(longest);
		bool pastTheLimit = FeatureNames.IsValidName(tooLong);

		// Assert
		Assert.True(atTheLimit);
		Assert.False(pastTheLimit);
	}

	/// <summary>
	/// Verifies that a name that is not usable is refused with fixed text that names the parameter and does not repeat the name, and that a missing name is refused as a missing argument.
	/// </summary>
	[Fact]
	public void Require_RefusesAnUnusableNameWithFixedText_AndAMissingNameAsNull()
	{
		// Arrange
		const string UNUSABLE = "not a name, a sentence";

		// Act
		ArgumentException unusable = Assert.Throws<ArgumentException>(() => FeatureNames.Require(UNUSABLE, "owner"));
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => FeatureNames.Require(null, "owner"));

		// Assert
		Assert.Equal("owner", unusable.ParamName);
		Assert.DoesNotContain("sentence", unusable.Message, StringComparison.Ordinal);
		Assert.StartsWith("The owner of a feature must be 1 to 64 letters, digits, dots, hyphens or underscores.", unusable.Message, StringComparison.Ordinal);
		Assert.Equal("owner", missing.ParamName);
		FeatureNames.Require("acme", "owner");
	}

	/// <summary>
	/// Verifies that the key of a type is its simple name, and that the key of a generic type or of an array is still usable as a name although the simple name holds a backtick or brackets.
	/// </summary>
	[Fact]
	public void OfType_GivesAUsableKeyForEveryTypeShape()
	{
		// Arrange
		Type plain = typeof(AcmeVerbs.AcmePolicy);
		Type generic = typeof(List<string>);
		Type array = typeof(AcmeVerbs.AcmePolicy[]);

		// Act
		string[] keys = [FeatureNames.OfType(plain), FeatureNames.OfType(generic), FeatureNames.OfType(array)];

		// Assert
		Assert.Equal("AcmePolicy", keys[0]);
		Assert.All(keys, static key => Assert.True(FeatureNames.IsValidName(key)));
		Assert.DoesNotContain('`', keys[1]);
		Assert.DoesNotContain('[', keys[2]);
	}

	/// <summary>
	/// Verifies that a missing type is refused with the name of the parameter.
	/// </summary>
	[Fact]
	public void OfType_WithAMissingType_Throws()
	{
		// Arrange
		Type? type = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => FeatureNames.OfType(type!));

		// Assert
		Assert.Equal("type", failure.ParamName);
	}
}
